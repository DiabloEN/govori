using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Govori
{
    internal sealed class MicrophoneRecording
    {
        private readonly TaskCompletionSource<bool> started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object control = new object();
        private readonly AutoResetEvent controlChanged = new AutoResetEvent(false);
        private volatile TaskCompletionSource<bool> pauseChange;
        private volatile bool stopping;
        private bool finished;

        internal Task<bool> Started { get { return started.Task; } }
        internal Task<RecordingResult> Completion { get; private set; }

        internal MicrophoneRecording(string directory, string stem, RecordingInput device)
        {
            Completion = Task.Run(() => Capture(directory, stem, device));
        }

        internal static List<RecordingInput> GetInputs(out string defaultName) { return WaveInput.GetInputs(out defaultName); }

        internal Task<bool> TogglePause()
        {
            lock (control)
            {
                if (stopping || finished) return Task.FromResult(false);
                if (pauseChange == null)
                {
                    pauseChange = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    controlChanged.Set();
                }
                return pauseChange.Task;
            }
        }

        internal void Stop()
        {
            lock (control)
            {
                if (finished) return;
                stopping = true;
                controlChanged.Set();
            }
        }

        private RecordingResult Capture(string directory, string stem, RecordingInput device)
        {
            string pending = null;
            try
            {
                Directory.CreateDirectory(directory);
                pending = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".wav.pending");
                Diagnostic warning = null;
                using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    WriteHeader(output, 0);
                    using (var input = new WaveInput())
                    {
                        try
                        {
                            input.Start(device);
                            started.TrySetResult(true);
                            input.Record(output, this);
                        }
                        catch (Diagnostic error)
                        {
                            if (output.Length <= HeaderLength) throw;
                            warning = error;
                        }
                    }
                    long samples = output.Length - HeaderLength;
                    if (samples == 0)
                        throw new Diagnostic("MIC-EMPTY", "Микрофон не успел записать звук. Запишите хотя бы секунду и попробуйте снова.");
                    WriteHeader(output, (uint)samples);
                }
                DateTime timestamp = DateTime.Now;
                string basename = stem + " " + timestamp.ToString("ddMMyy HHmmss", CultureInfo.InvariantCulture);
                string file = Path.Combine(directory, basename + ".wav");
                if (File.Exists(file))
                    file = Path.Combine(directory, basename + " " + Guid.NewGuid().ToString("N").Substring(0, 8) + ".wav");
                File.Move(pending, file);
                pending = null;
                return new RecordingResult(file, warning);
            }
            finally
            {
                lock (control)
                {
                    finished = true;
                    if (pauseChange != null) pauseChange.TrySetResult(false);
                    pauseChange = null;
                    controlChanged.Dispose();
                }
                started.TrySetResult(false);
                if (pending != null)
                {
                    try { if (new FileInfo(pending).Length <= HeaderLength) File.Delete(pending); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        private const int HeaderLength = 44, Rate = 16000, BytesPerSample = 2;

        internal static void Recover(string pending, string stem)
        {
            DateTime written = File.GetLastWriteTime(pending);
            long length;
            using (var output = new FileStream(pending, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                length = (output.Length - HeaderLength) / BytesPerSample * BytesPerSample;
                if (length > 0)
                {
                    if (length > uint.MaxValue - 36L) throw new InvalidDataException("WAV exceeds RIFF size limit.");
                    output.SetLength(HeaderLength + length);
                    WriteHeader(output, (uint)length);
                }
            }
            if (length <= 0) { File.Delete(pending); return; }
            string timestamp = written.ToString("yyyy-MM-dd HH-mm-ss-fff", CultureInfo.InvariantCulture);
            string id = Path.GetFileName(pending).Substring(0, 8);
            File.Move(pending, Path.Combine(Path.GetDirectoryName(pending), stem + " " + timestamp + " " + id + ".wav"));
        }

        internal static void WriteHeader(Stream stream, uint length)
        {
            stream.Position = 0;
            using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(length + 36);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((ushort)1);
                writer.Write((ushort)1);
                writer.Write(Rate);
                writer.Write(Rate * BytesPerSample);
                writer.Write((ushort)BytesPerSample);
                writer.Write((ushort)(8 * BytesPerSample));
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(length);
            }
        }

        private sealed class WaveInput : IDisposable
        {
            private const int BufferSize = 6400, BufferCount = 6;
            private const uint CallbackEvent = 0x50000, BufferDone = 1;
            private const uint QueryEndpointId = 0x0811, QueryEndpointIdSize = 0x0812;
            private const uint QueryPreferredInput = 0x2015;
            private static readonly uint DeviceCapsSize = (uint)Marshal.SizeOf(typeof(DeviceCaps));
            private static readonly uint HeaderSize = (uint)Marshal.SizeOf(typeof(Header));
            private static readonly int BytesRecordedOffset = Marshal.OffsetOf(typeof(Header), "BytesRecorded").ToInt32();
            private readonly AutoResetEvent ready = new AutoResetEvent(false);
            private readonly List<Buffer> buffers = new List<Buffer>();
            private readonly Queue<Buffer> queued = new Queue<Buffer>();
            private IntPtr handle;
            private readonly byte[] samples = new byte[BufferSize];

            internal static List<RecordingInput> GetInputs(out string defaultName)
            {
                var inputs = new List<RecordingInput>();
                defaultName = null;
                uint count = waveInGetNumDevs();
                if (count == 0) return inputs;

                uint preferred, flags;
                if (waveInMessagePreferred(new UIntPtr(uint.MaxValue), QueryPreferredInput, out preferred, out flags) != 0)
                    preferred = uint.MaxValue;
                using (var names = new EndpointNames())
                {
                    for (uint number = 0; number < count; number++)
                    {
                        var id = new UIntPtr(number);
                        DeviceCaps caps;
                        if (waveInGetDevCapsW(id, out caps, DeviceCapsSize) != 0) continue;
                        string endpoint = GetEndpointId(id);
                        string name = String.IsNullOrEmpty(endpoint) ? caps.Name : names.Read(endpoint) ?? caps.Name;
                        if (number == preferred) defaultName = name;
                        if (!String.IsNullOrEmpty(endpoint)) inputs.Add(new RecordingInput(endpoint, name));
                    }
                }
                return inputs;
            }

            private static string GetEndpointId(UIntPtr device)
            {
                uint bytes;
                if (waveInMessageSize(device, QueryEndpointIdSize, out bytes, UIntPtr.Zero) != 0 || bytes < 2) return null;
                var id = new StringBuilder((int)bytes / 2);
                return waveInMessageText(device, QueryEndpointId, id, new UIntPtr(bytes)) == 0 ? id.ToString() : null;
            }

            private static uint FindDevice(RecordingInput device)
            {
                if (device == null) return uint.MaxValue;
                uint count = waveInGetNumDevs();
                for (uint number = 0; number < count; number++)
                {
                    if (GetEndpointId(new UIntPtr(number)) == device.Endpoint) return number;
                }
                throw DeviceUnavailable(device, "DRV_QUERYFUNCTIONINSTANCEID");
            }

            private static Diagnostic DeviceUnavailable(RecordingInput device, string detail)
            {
                return new Diagnostic("MIC-INPUT-UNAVAILABLE", "Выбранный микрофон недоступен. Подключите его снова или выберите другой рядом с кнопкой записи.",
                    device.Name + " · " + detail);
            }

            internal void Start(RecordingInput device)
            {
                var format = new WaveFormat { Tag = 1, Channels = 1, SamplesPerSecond = Rate, BytesPerSecond = Rate * BytesPerSample,
                    BlockAlign = BytesPerSample, BitsPerSample = 8 * BytesPerSample };
                uint id = FindDevice(device);
                uint result = waveInOpen(out handle, id, ref format, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CallbackEvent);
                if (device != null && (result == 2 || result == 6)) throw DeviceUnavailable(device, "waveInOpen · " + result);
                Check(result, "waveInOpen");
                for (int index = 0; index < BufferCount; index++)
                {
                    var buffer = new Buffer();
                    buffers.Add(buffer);
                    Check(waveInPrepareHeader(handle, buffer.Header, HeaderSize), "waveInPrepareHeader");
                    buffer.Prepared = true;
                }
                StartCapture();
            }

            private void StartCapture()
            {
                foreach (var buffer in buffers) Enqueue(buffer);
                Check(waveInStart(handle), "waveInStart");
            }

            internal void Record(FileStream output, MicrophoneRecording session)
            {
                var signals = new WaitHandle[] { session.controlChanged, ready };
                var lastData = Stopwatch.StartNew();
                bool paused = false;
                while (!session.stopping)
                {
                    if (session.pauseChange != null)
                    {
                        if (paused)
                        {
                            StartCapture();
                            lastData.Restart();
                        }
                        else
                        {
                            StopCapture(output);
                            output.Flush();
                        }
                        paused = !paused;
                        lock (session.control)
                        {
                            session.pauseChange.SetResult(true);
                            session.pauseChange = null;
                        }
                        continue;
                    }
                    if (paused)
                    {
                        session.controlChanged.WaitOne();
                        continue;
                    }
                    while (!session.stopping && session.pauseChange == null && queued.Count != 0 &&
                        (queued.Peek().Read().Flags & BufferDone) != 0)
                    {
                        Buffer buffer = queued.Dequeue();
                        if (Write(output, buffer)) lastData.Restart();
                        Enqueue(buffer);
                    }
                    if (lastData.Elapsed.TotalSeconds > 8)
                        throw new Diagnostic("MIC-NO-DATA", "Микрофон перестал передавать звук. Проверьте устройство ввода Windows и попробуйте снова.");
                    WaitHandle.WaitAny(signals, 100);
                }
                if (!paused) StopCapture(output);
            }

            private void StopCapture(FileStream output)
            {
                Check(waveInReset(handle), "waveInReset");
                while (queued.Count != 0) Write(output, queued.Dequeue());
            }

            private void Enqueue(Buffer buffer)
            {
                Marshal.WriteInt32(buffer.Header, BytesRecordedOffset, 0);
                Check(waveInAddBuffer(handle, buffer.Header, HeaderSize), "waveInAddBuffer");
                queued.Enqueue(buffer);
            }

            private bool Write(FileStream output, Buffer buffer)
            {
                var header = buffer.Read();
                int length = (int)Math.Min(header.BytesRecorded, (uint)BufferSize) & ~1;
                if (length == 0) return false;
                if (output.Length - HeaderLength + length > uint.MaxValue - 36L)
                    throw new Diagnostic("MIC-WAV-LIMIT", "Достигнут максимальный размер WAV. Записанная часть сохранена. Начните новую запись.");
                Marshal.Copy(buffer.Data, samples, 0, length);
                output.Write(samples, 0, length);
                return true;
            }

            private static void Check(uint result, string action)
            {
                if (result == 0) return;
                var detail = new StringBuilder(256);
                waveInGetErrorText(result, detail, (uint)detail.Capacity);
                string message = result == 2 || result == 6
                    ? "Windows не нашла микрофон по умолчанию. Подключите микрофон и выберите его в настройках звука Windows."
                    : result == 4
                        ? "Микрофон занят другой программой. Закройте её и попробуйте снова."
                        : "Windows не смогла записать звук. Проверьте устройство ввода и доступ к микрофону для классических приложений.";
                throw new Diagnostic("MIC-DEVICE", message, action + " · " + result + " · " + detail);
            }

            public void Dispose()
            {
                if (handle != IntPtr.Zero) waveInReset(handle);
                foreach (var buffer in buffers)
                    if (!buffer.Prepared || waveInUnprepareHeader(handle, buffer.Header, HeaderSize) == 0) buffer.Dispose();
                uint close = handle == IntPtr.Zero ? 0 : waveInClose(handle);
                if (close == 0 || close == 5)
                {
                    foreach (var buffer in buffers) buffer.Dispose();
                    ready.Dispose();
                }
                else ready.SafeWaitHandle.SetHandleAsInvalid();
            }

            private sealed class Buffer : IDisposable
            {
                internal IntPtr Data { get; private set; }
                internal IntPtr Header { get; private set; }
                internal bool Prepared { get; set; }

                internal Buffer()
                {
                    Data = Marshal.AllocHGlobal(BufferSize);
                    try
                    {
                        Header = Marshal.AllocHGlobal((int)HeaderSize);
                        Marshal.StructureToPtr(new Header { Data = Data, BufferLength = BufferSize }, Header, false);
                    }
                    catch { Dispose(); throw; }
                }

                internal Header Read() { return (Header)Marshal.PtrToStructure(Header, typeof(Header)); }

                public void Dispose()
                {
                    Marshal.FreeHGlobal(Header);
                    Marshal.FreeHGlobal(Data);
                    Header = Data = IntPtr.Zero;
                }
            }

            [StructLayout(LayoutKind.Sequential, Pack = 2)]
            private struct WaveFormat
            {
                internal ushort Tag, Channels;
                internal uint SamplesPerSecond, BytesPerSecond;
                internal ushort BlockAlign, BitsPerSample, ExtraSize;
            }

            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            private struct DeviceCaps
            {
                internal ushort Manufacturer, Product;
                internal uint Version;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string Name;
                internal uint Formats;
                internal ushort Channels, Reserved;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct Header
            {
                internal IntPtr Data;
                internal uint BufferLength, BytesRecorded;
                internal IntPtr User;
                internal uint Flags, Loops;
                internal IntPtr Next, Reserved;
            }

            [DllImport("winmm.dll")]
            private static extern uint waveInGetNumDevs();
            [DllImport("winmm.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            private static extern uint waveInGetDevCapsW(UIntPtr device, out DeviceCaps caps, uint size);
            [DllImport("winmm.dll", EntryPoint = "waveInMessage", ExactSpelling = true)]
            private static extern uint waveInMessagePreferred(UIntPtr device, uint message, out uint preferred, out uint flags);
            [DllImport("winmm.dll", EntryPoint = "waveInMessage", ExactSpelling = true)]
            private static extern uint waveInMessageSize(UIntPtr device, uint message, out uint bytes, UIntPtr unused);
            [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "waveInMessage", ExactSpelling = true)]
            private static extern uint waveInMessageText(UIntPtr device, uint message, [Out] StringBuilder text, UIntPtr bytes);
            [DllImport("winmm.dll")]
            private static extern uint waveInOpen(out IntPtr input, uint device, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
            [DllImport("winmm.dll")]
            private static extern uint waveInPrepareHeader(IntPtr input, IntPtr header, uint size);
            [DllImport("winmm.dll")]
            private static extern uint waveInUnprepareHeader(IntPtr input, IntPtr header, uint size);
            [DllImport("winmm.dll")]
            private static extern uint waveInAddBuffer(IntPtr input, IntPtr header, uint size);
            [DllImport("winmm.dll")]
            private static extern uint waveInStart(IntPtr input);
            [DllImport("winmm.dll")]
            private static extern uint waveInReset(IntPtr input);
            [DllImport("winmm.dll")]
            private static extern uint waveInClose(IntPtr input);
            [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
            private static extern uint waveInGetErrorText(uint result, StringBuilder text, uint size);
        }

        private sealed class EndpointNames : IDisposable
        {
            private static readonly PropertyKey FriendlyName = new PropertyKey
            { Format = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 };
            private const ushort WideString = 31;
            private readonly IDeviceEnumerator enumerator;

            internal EndpointNames()
            {
                try { enumerator = (IDeviceEnumerator)new DeviceEnumerator(); }
                catch (COMException) { }
            }

            internal string Read(string endpoint)
            {
                if (enumerator == null) return null;
                IAudioDevice device = null;
                IPropertyStore store = null;
                var value = new PropertyValue();
                try
                {
                    enumerator.GetDevice(endpoint, out device);
                    device.OpenPropertyStore(0, out store);
                    var key = FriendlyName;
                    store.GetValue(ref key, out value);
                    return value.Type == WideString ? Marshal.PtrToStringUni(value.Pointer) : null;
                }
                catch (COMException) { return null; }
                finally
                {
                    PropVariantClear(ref value);
                    if (store != null) Marshal.ReleaseComObject(store);
                    if (device != null) Marshal.ReleaseComObject(device);
                }
            }

            public void Dispose()
            {
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }

            [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
            private class DeviceEnumerator { }

            [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IDeviceEnumerator
            {
                void EnumAudioEndpoints(int flow, uint state, out IntPtr devices);
                void GetDefaultAudioEndpoint(int flow, int role, out IAudioDevice device);
                void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IAudioDevice device);
            }

            [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IAudioDevice
            {
                void Activate(ref Guid iid, uint context, IntPtr parameters, out IntPtr result);
                void OpenPropertyStore(uint access, out IPropertyStore store);
            }

            [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IPropertyStore
            {
                void GetCount(out uint count);
                void GetAt(uint index, out PropertyKey key);
                void GetValue(ref PropertyKey key, out PropertyValue value);
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct PropertyKey
            {
                internal Guid Format;
                internal uint Id;
            }

            [StructLayout(LayoutKind.Explicit, Size = 24)]
            private struct PropertyValue
            {
                [FieldOffset(0)] internal ushort Type;
                [FieldOffset(8)] internal IntPtr Pointer;
            }

            [DllImport("ole32.dll")]
            private static extern int PropVariantClear(ref PropertyValue value);
        }
    }

    internal sealed class RecordingInput
    {
        internal readonly string Endpoint, Name;
        internal RecordingInput(string endpoint, string name) { Endpoint = endpoint; Name = name; }
    }

    internal sealed class RecordingResult
    {
        internal readonly string Path;
        internal readonly Diagnostic Warning;
        internal RecordingResult(string path, Diagnostic warning) { Path = path; Warning = warning; }
    }
}

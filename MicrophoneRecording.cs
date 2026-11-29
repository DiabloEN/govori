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
        private volatile bool stopping;

        internal Task<bool> Started { get { return started.Task; } }
        internal Task<RecordingResult> Completion { get; private set; }

        internal MicrophoneRecording(string directory, string stem)
        {
            Completion = Task.Run(() => Capture(directory, stem));
        }

        internal void Stop() { stopping = true; }

        private RecordingResult Capture(string directory, string stem)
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
                            input.Start();
                            started.TrySetResult(true);
                            input.Record(output, () => stopping);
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
                string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff", CultureInfo.InvariantCulture);
                string file = Path.Combine(directory, stem + " " + timestamp + ".wav");
                File.Move(pending, file);
                pending = null;
                return new RecordingResult(file, warning);
            }
            finally
            {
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
            private static readonly uint HeaderSize = (uint)Marshal.SizeOf(typeof(Header));
            private static readonly int BytesRecordedOffset = Marshal.OffsetOf(typeof(Header), "BytesRecorded").ToInt32();
            private readonly AutoResetEvent ready = new AutoResetEvent(false);
            private readonly List<Buffer> buffers = new List<Buffer>();
            private readonly Queue<Buffer> queued = new Queue<Buffer>();
            private IntPtr handle;
            private readonly byte[] samples = new byte[BufferSize];

            internal void Start()
            {
                var format = new WaveFormat { Tag = 1, Channels = 1, SamplesPerSecond = Rate, BytesPerSecond = Rate * BytesPerSample,
                    BlockAlign = BytesPerSample, BitsPerSample = 8 * BytesPerSample };
                Check(waveInOpen(out handle, uint.MaxValue, ref format, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CallbackEvent), "waveInOpen");
                for (int index = 0; index < BufferCount; index++)
                {
                    var buffer = new Buffer();
                    buffers.Add(buffer);
                    Check(waveInPrepareHeader(handle, buffer.Header, HeaderSize), "waveInPrepareHeader");
                    buffer.Prepared = true;
                    Enqueue(buffer);
                }
                Check(waveInStart(handle), "waveInStart");
            }

            internal void Record(FileStream output, Func<bool> stopping)
            {
                var lastData = Stopwatch.StartNew();
                while (!stopping())
                {
                    ready.WaitOne(100);
                    while (!stopping() && queued.Count != 0 && (queued.Peek().Read().Flags & BufferDone) != 0)
                    {
                        Buffer buffer = queued.Dequeue();
                        if (Write(output, buffer)) lastData.Restart();
                        Enqueue(buffer);
                    }
                    if (lastData.Elapsed.TotalSeconds > 8)
                        throw new Diagnostic("MIC-NO-DATA", "Микрофон перестал передавать звук. Проверьте устройство ввода Windows и попробуйте снова.");
                }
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
                    throw new Diagnostic("MIC-WAV-LIMIT", "Достигнут максимальный размер WAV. Сохраните эту запись и начните следующую.");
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
    }

    internal sealed class RecordingResult
    {
        internal readonly string Path;
        internal readonly Diagnostic Warning;
        internal RecordingResult(string path, Diagnostic warning) { Path = path; Warning = warning; }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Govori
{
    internal sealed class Diagnostic : InvalidOperationException
    {
        private const string Marker = "\n\nГОВОРИ! · ";

        internal Diagnostic(string code, string advice, string detail = null)
            : base(advice + Marker + code + (String.IsNullOrWhiteSpace(detail) ? "" : "\n" + Safe(detail))) { }

        private Diagnostic(string message) : base(message) { }

        internal static Diagnostic FromEngine(string message)
        { return new Diagnostic(Safe(message)); }

        internal static string Summary(string message)
        {
            int start = message.IndexOf(Marker, StringComparison.Ordinal);
            return start < 0 ? message : message.Substring(0, start);
        }

        internal static string Display(string message)
        {
            if (message == null || UiLanguage.Current == "ru") return message;
            string summary = Summary(message);
            string translated = String.Join("\n", summary.Split('\n').Select(UiLanguage.Text));
            return summary.Length == message.Length ? translated : translated + "\n\n" +
                UiLanguage.AppName + " · " + message.Substring(summary.Length + Marker.Length);
        }

        internal static bool HasCodePrefix(string message, string prefix)
        { return message.IndexOf(Marker + prefix, StringComparison.Ordinal) >= 0; }

        internal static string Safe(string detail)
        {
            detail = Regex.Replace(detail, @"(?i)\bsk-[a-z0-9_-]{8,}", "[redacted]");
            detail = Regex.Replace(detail, @"(?i)\bBearer\s+(?!\[)[^\s,;""']+", "Bearer [redacted]");
            return detail.Length > 1600 ? detail.Substring(0, 1600) + "…" : detail;
        }

        internal static string Details(Exception error)
        { return error.GetType().Name + " · 0x" + error.HResult.ToString("X8") + "\n" + error.Message; }

        internal static Diagnostic FileOperation(string code, string action, Exception error, string advice)
        {
            int windowsCode = error.HResult & 0xffff;
            string step;
            if (error is UnauthorizedAccessException || windowsCode == 5)
                step = "Windows отказала в доступе. Проверьте разрешения на файл и папку.\n" + advice;
            else if (windowsCode == 39 || windowsCode == 112)
                step = "На диске закончилось место. Освободите место и повторите действие.";
            else if (windowsCode == 32 || windowsCode == 33)
                step = "Файл занят другой программой. Закройте её и повторите действие.";
            else if (error is FileNotFoundException || error is DirectoryNotFoundException)
                step = "Windows не нашла файл или папку.\n" + advice;
            else
                step = advice;
            return new Diagnostic(code, action + "\n" + step, Details(error));
        }
    }

    internal class Runtime
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false);
        private const string Bootstrap = "import sys,site,base64; site.addsitedir(sys.argv[1]) if len(sys.argv)>1 else None; exec(compile(base64.b64decode(sys.stdin.buffer.readline()),'<govori>','exec'))";
        private readonly string home;
        private readonly string python;
        private readonly string packages;

        internal Runtime()
        {
            string folder = AppDomain.CurrentDomain.BaseDirectory;
            string configured = Environment.GetEnvironmentVariable("GOVORI_HOME");
            string[] candidates = String.IsNullOrWhiteSpace(configured)
                ? new[] { folder, Path.GetFullPath(Path.Combine(folder, "..")) }
                : new[] { configured };

            foreach (string candidate in candidates)
            {
                string bundled = Path.Combine(candidate, "runtime", "python.exe");
                if (File.Exists(bundled))
                {
                    home = candidate;
                    python = bundled;
                    string sitePackages = Path.Combine(candidate, "runtime", "Lib", "site-packages");
                    if (Directory.Exists(sitePackages)) packages = sitePackages;
                    return;
                }

                string config = Path.Combine(candidate, ".venv", "pyvenv.cfg");
                if (!File.Exists(config)) continue;
                string setting = File.ReadLines(config).FirstOrDefault(line => Regex.IsMatch(line, @"^\s*home\s*="));
                if (setting == null) continue;
                string executable = Path.Combine(setting.Substring(setting.IndexOf('=') + 1).Trim(), "python.exe");
                if (!File.Exists(executable)) continue;
                packages = Path.Combine(candidate, ".venv", "Lib", "site-packages");
                home = candidate;
                python = executable;
                return;
            }
            throw new Diagnostic("ENGINE-MISSING", "Среда Python для распознавания не найдена. Переустановите ГОВОРИ! или распакуйте Portable целиком. Для версии из исходников создайте .venv по README.");
        }

        internal async Task<GpuInfo> ProbeGpu(string data)
        {
            GpuInfo result = null;
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(18)))
                await Run(new { action = "probe", home, data }, null, message =>
                {
                    if (Convert.ToString(message["kind"]) == "probe") result = new GpuInfo(message);
                }, timeout.Token);
            if (result == null) throw new Diagnostic("GPU-PROBE", "Движок не вернул сведения о GPU. Нажмите «Проверить снова». Если сбой повторяется, переустановите ГОВОРИ!.");
            return result;
        }

        internal Task<string> Transcribe(string path, string mode, string language, string key, string model,
            string data, Action<Dictionary<string, object>> onMessage, CancellationToken cancellation)
        {
            return Run(new { path, mode, language, key, home, model, data }, key, onMessage, cancellation);
        }

        private async Task<string> Run(object payload, string key,
            Action<Dictionary<string, object>> onMessage, CancellationToken cancellation)
        {
            var start = new ProcessStartInfo(python, "-I -B -u -X utf8 -c \"" + Bootstrap + "\"" +
                (packages == null ? "" : " \"" + packages + "\""));
            start.WorkingDirectory = home;
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.RedirectStandardInput = true;
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            start.StandardOutputEncoding = Utf8;
            start.StandardErrorEncoding = Utf8;
            var json = new JavaScriptSerializer();
            string script;
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("engine.py"))
            using (var bytes = new MemoryStream())
            {
                stream.CopyTo(bytes);
                script = Convert.ToBase64String(bytes.ToArray());
            }
            start.EnvironmentVariables.Remove("OPENAI_API_KEY");
            string request = json.Serialize(payload);

            using (var process = new Process { StartInfo = start })
            {
                cancellation.ThrowIfCancellationRequested();
                try { process.Start(); }
                catch (System.ComponentModel.Win32Exception error)
                {
                    throw new Diagnostic("ENGINE-START", "Windows не смогла запустить движок распознавания. Проверьте, установился ли ГОВОРИ! полностью и не поместил ли антивирус python.exe в карантин.", Diagnostic.Details(error));
                }
                using (cancellation.Register(() => Kill(process)))
                {
                    Task<string> errors = process.StandardError.ReadToEndAsync();
                    var transcript = new StringBuilder();
                    bool complete = false;
                    string error = null;
                    try
                    {
                        byte[] input = Utf8.GetBytes(script + "\n" + request + "\n");
                        await process.StandardInput.BaseStream.WriteAsync(input, 0, input.Length, cancellation);
                        process.StandardInput.Close();

                        string line;
                        while ((line = await process.StandardOutput.ReadLineAsync()) != null)
                        {
                            Dictionary<string, object> message;
                            try { message = json.Deserialize<Dictionary<string, object>>(line); }
                            catch (ArgumentException) { continue; }
                            object kind;
                            if (message == null || !message.TryGetValue("kind", out kind)) continue;
                            switch (Convert.ToString(kind))
                            {
                                case "text": transcript.AppendLine(Convert.ToString(message["value"])); break;
                                case "error": error = Convert.ToString(message["value"]); break;
                                case "done": complete = true; onMessage(message); break;
                                default: onMessage(message); break;
                            }
                        }
                        string diagnostic = (await errors).Trim();
                        await Task.Run(() => process.WaitForExit());
                        cancellation.ThrowIfCancellationRequested();
                        if (!complete || process.ExitCode != 0)
                        {
                            if (!String.IsNullOrWhiteSpace(error))
                                throw Diagnostic.FromEngine(HideKey(error, key));
                            throw Crashed(process.ExitCode, HideKey(diagnostic, key));
                        }
                        return transcript.ToString();
                    }
                    catch (IOException ioError)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (process.HasExited)
                            throw Crashed(process.ExitCode, HideKey(errors.Status == TaskStatus.RanToCompletion ? errors.Result : Diagnostic.Details(ioError), key));
                        throw new Diagnostic("ENGINE-IO", "Связь с движком распознавания прервалась. Повторите задание. Если ошибка повторится, перезапустите приложение.", Diagnostic.Details(ioError));
                    }
                    finally { Kill(process); }
                }
            }
        }

        private static string HideKey(string text, string key)
        { return String.IsNullOrEmpty(key) ? text : text.Replace(key, "[redacted]"); }

        private static Diagnostic Crashed(int exitCode, string detail)
        {
            string action = exitCode == unchecked((int)0xC0000135)
                ? "Windows не нашла DLL движка. Установите Microsoft Visual C++ Redistributable x64 и переустановите приложение."
                : "Движок распознавания завершился без результата. Повторите задание. Если сбой повторится, скопируйте код завершения. Для режима NVIDIA также запустите проверку GPU.";
            return new Diagnostic("ENGINE-EXIT", action, "Exit code 0x" + exitCode.ToString("X8") + "\n" + detail.Trim());
        }

        private static void Kill(Process process)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
    }
}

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
            throw new InvalidOperationException("Среда Python не найдена. Распакуйте переносимый ZIP целиком или создайте .venv по README.");
        }

        internal async Task<GpuInfo> ProbeGpu(string data)
        {
            GpuInfo result = null;
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(18)))
                await Run(new { action = "probe", home, data }, null, message =>
                {
                    if (Convert.ToString(message["kind"]) == "probe") result = new GpuInfo(message);
                }, timeout.Token);
            if (result == null) throw new InvalidOperationException("Движок не вернул сведения о GPU.");
            return result;
        }

        internal Task<string> Transcribe(string path, string mode, string language, string key, string model,
            string data, bool allowModelDownload, Action<Dictionary<string, object>> onMessage, CancellationToken cancellation)
        {
            return Run(new { path, mode, language, key, home, model, data, allowModelDownload }, key, onMessage, cancellation);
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
                process.Start();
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
                            if (String.IsNullOrWhiteSpace(error)) error = diagnostic;
                            if (String.IsNullOrWhiteSpace(error)) error = "Движок завершился с кодом " + process.ExitCode + ".";
                            if (!String.IsNullOrEmpty(key)) error = error.Replace(key, "[ключ скрыт]");
                            throw new InvalidOperationException(error.Length > 1100 ? error.Substring(0, 1100) : error);
                        }
                        return transcript.ToString();
                    }
                    catch (IOException)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        throw;
                    }
                    finally { Kill(process); }
                }
            }
        }

        private static void Kill(Process process)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Govori
{
    internal sealed class CloudModel : INotifyPropertyChanged
    {
        internal readonly string Id;
        internal readonly decimal PerMinute;
        private readonly bool legacy;
        public string Label { get { return Id + (legacy ? UiLanguage.Text(" (устар.)") : ""); } }
        public event PropertyChangedEventHandler PropertyChanged;
        internal void LanguageChanged()
        { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("Label")); }

        internal CloudModel(string id, decimal perMinute, bool legacy = false)
        { Id = id; PerMinute = perMinute; this.legacy = legacy; }
    }

    internal static class Cloud
    {
        static Cloud() { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }

        private static readonly HttpClient Http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(18) };
        private static readonly CloudModel[] Supported = {
            new CloudModel("gpt-transcribe", 0.0045m),
            new CloudModel("gpt-4o-transcribe", 0.006m, true),
            new CloudModel("gpt-4o-mini-transcribe", 0.003m, true)
        };

        internal static bool ValidKey(string key) { return key != null && Regex.IsMatch(key, @"\Ask-[A-Za-z0-9_-]{10,}\z"); }

        internal static string ReadKey(string file)
        {
            byte[] bytes;
            try { bytes = ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (CryptographicException error)
            {
                throw new Diagnostic("OPENAI-KEY-READ", "Windows не смогла расшифровать сохранённый ключ. Откройте «Ключ API» и сохраните ключ заново под текущей учётной записью Windows.", Diagnostic.Details(error));
            }
            catch (IOException error)
            {
                throw Diagnostic.FileOperation("OPENAI-KEY-READ", "Не удалось прочитать сохранённый ключ OpenAI.", error, "Проверьте доступ к папке %LOCALAPPDATA%\\Govori.");
            }
            catch (UnauthorizedAccessException error)
            {
                throw Diagnostic.FileOperation("OPENAI-KEY-READ", "Не удалось прочитать сохранённый ключ OpenAI.", error, "Проверьте доступ к папке %LOCALAPPDATA%\\Govori.");
            }
            try { return Encoding.UTF8.GetString(bytes); }
            finally { Array.Clear(bytes, 0, bytes.Length); }
        }

        internal static void SaveKey(string file, string key)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(key);
            try { Store.Write(file, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser)); }
            finally { Array.Clear(bytes, 0, bytes.Length); }
        }

        internal static async Task<CloudModel[]> Models(string key)
        {
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, "https://api.openai.com/v1/models"))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                    using (HttpResponseMessage response = await Http.SendAsync(request))
                    {
                        int status = (int)response.StatusCode;
                        IEnumerable<string> ids;
                        string requestId = response.Headers.TryGetValues("x-request-id", out ids) ? ids.FirstOrDefault() : null;
                        string detail = "GET /v1/models · HTTP " + status + (requestId == null ? "" : " · Request ID " + requestId);
                        if (!response.IsSuccessStatusCode)
                            throw new Diagnostic("OPENAI-MODELS-" + status, ModelListAdvice(status), detail);
                        string payload = await response.Content.ReadAsStringAsync();
                        try { return SelectModels(payload); }
                        catch (Exception error)
                        {
                            if (!(error is ArgumentException) && !(error is InvalidOperationException)) throw;
                            throw new Diagnostic("OPENAI-MODELS-RESPONSE", "OpenAI ответил, но список моделей не удалось прочитать. Обновите список позже.", detail);
                        }
                    }
                }
            }
            catch (TaskCanceledException error)
            {
                throw new Diagnostic("OPENAI-MODELS-TIMEOUT", "OpenAI слишком долго загружает список моделей. Проверьте подключение и нажмите «Обновить модели».", Diagnostic.Details(error));
            }
            catch (HttpRequestException error)
            {
                throw new Diagnostic("OPENAI-MODELS-NETWORK", "Не удалось запросить список моделей OpenAI. Проверьте интернет, DNS и прокси, если он настроен.", Diagnostic.Details(error));
            }
        }

        private static string ModelListAdvice(int status)
        {
            switch (status)
            {
                case 401: return "OpenAI отклонил ключ. Вставьте действующий ключ проекта в настройках.";
                case 403: return "OpenAI отказал в доступе к списку моделей. Проверьте права ключа и доступность API в вашем регионе.";
                case 429: return "OpenAI ограничил частоту запросов моделей. Подождите немного и нажмите «Обновить модели».";
                default: return status >= 500
                    ? "Сбой на стороне OpenAI. Проверьте status.openai.com и обновите список позже."
                    : "OpenAI отклонил запрос списка моделей. Скопируйте код HTTP и Request ID для поиска причины.";
            }
        }

        internal static CloudModel[] SelectModels(string payload)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            var list = json.Deserialize<ModelList>(payload);
            if (list == null || list.data == null) throw new InvalidOperationException("Missing models data");
            var ids = new HashSet<string>(list.data.Where(item => item != null).Select(item => item.id), StringComparer.Ordinal);
            return Supported.Where(item => ids.Contains(item.Id)).ToArray();
        }

        public sealed class ModelList { public ModelEntry[] data { get; set; } }
        public sealed class ModelEntry { public string id { get; set; } }
    }

    internal static class Store
    {
        internal static void Write(string target, byte[] content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            string stage = target + ".pending";
            try
            {
                File.WriteAllBytes(stage, content);
                if (File.Exists(target)) File.Replace(stage, target, null);
                else File.Move(stage, target);
            }
            catch
            {
                try { File.Delete(stage); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                throw;
            }
        }
    }
}

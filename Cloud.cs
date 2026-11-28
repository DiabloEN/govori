using System;
using System.Collections.Generic;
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
    internal sealed class CloudModel
    {
        internal readonly string Id;
        internal readonly decimal PerMinute;
        private readonly bool legacy;
        public string Label { get { return Id + (legacy ? " (устар.)" : ""); } }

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
            if (!File.Exists(file)) return null;
            byte[] bytes = ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser);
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
            using (var request = new HttpRequestMessage(HttpMethod.Get, "https://api.openai.com/v1/models"))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                using (HttpResponseMessage response = await Http.SendAsync(request))
                {
                    if (response.StatusCode == HttpStatusCode.Unauthorized) throw new InvalidOperationException("OpenAI отклонил ключ.");
                    if (response.StatusCode == HttpStatusCode.Forbidden) throw new InvalidOperationException("OpenAI отказал в доступе к списку моделей. Проверьте права ключа.");
                    if (!response.IsSuccessStatusCode) throw new InvalidOperationException("OpenAI вернул ошибку HTTP " + (int)response.StatusCode + ".");
                    return SelectModels(await response.Content.ReadAsStringAsync());
                }
            }
        }

        internal static CloudModel[] SelectModels(string payload)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            var data = json.Deserialize<ModelList>(payload).data;
            var ids = new HashSet<string>((data ?? new ModelEntry[0]).Select(item => item.id), StringComparer.Ordinal);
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
            finally { if (File.Exists(stage)) File.Delete(stage); }
        }
    }
}

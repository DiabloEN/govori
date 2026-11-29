using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;

namespace Govori
{
    internal static class UiLanguage
    {
        private static readonly Lazy<Dictionary<string, string>> English = new Lazy<Dictionary<string, string>>(() =>
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("locale-en.json"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
                return new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(reader.ReadToEnd());
        });

        private static string current = SystemDefault(CultureInfo.CurrentUICulture);
        internal static string Current { get { return current; } }
        internal static string AppName { get { return Text("ГОВОРИ!"); } }

        internal static string SystemDefault(CultureInfo culture)
        { return culture.TwoLetterISOLanguageName == "ru" ? "ru" : "en"; }

        internal static void Load(string file)
        {
            current = SystemDefault(CultureInfo.CurrentUICulture);
            try
            {
                string saved = File.ReadAllText(file).Trim();
                if (saved == "ru" || saved == "en") current = saved;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static void Select(string language) { current = language; }

        internal static string Text(string russian)
        {
            if (russian == null || Current == "ru") return russian;
            string translation;
            return English.Value.TryGetValue(russian, out translation) ? translation : russian;
        }

        internal static string Format(string russian, params object[] args)
        {
            string text = Text(russian);
            if (args.Length == 0) return text;
            return String.Format(CultureInfo.GetCultureInfo(Current == "ru" ? "ru-RU" : "en-US"), text, args);
        }

        internal static void Apply(Window window)
        {
            foreach (var entry in English.Value)
                window.Resources[entry.Key] = Current == "en" ? entry.Value : entry.Key;
            window.Language = System.Windows.Markup.XmlLanguage.GetLanguage(Current);
        }

    }

    internal sealed class UiMessage
    {
        private readonly string format;
        private readonly object[] args;

        internal UiMessage(string format, params object[] args)
        { this.format = format; this.args = args; }

        public override string ToString() { return UiLanguage.Format(format, args); }
    }
}

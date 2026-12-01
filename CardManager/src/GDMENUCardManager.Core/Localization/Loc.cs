using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GDMENUCardManager.Core
{
    /// <summary>
    /// Interface language. The English text in the code is the lookup key, so
    /// nothing has to be renamed: the windows translate their own labels when
    /// they load (see LocalizationHooks in each UI) and message boxes go
    /// through T(). Text built at runtime ("Copying {0}...") is matched by
    /// templates where {0}, {1}... stand for the variable parts.
    /// </summary>
    public static class Loc
    {
        public const string English = "en";
        public const string PortugueseBrazil = "pt-BR";

        /// <summary>Choices for the language selector: code and name in its own language</summary>
        public static IReadOnlyList<KeyValuePair<string, string>> Languages { get; } = new[]
        {
            new KeyValuePair<string, string>(English, "English"),
            new KeyValuePair<string, string>(PortugueseBrazil, "Português (Brasil)"),
        };

        private static Dictionary<string, string> exact = new Dictionary<string, string>(StringComparer.Ordinal);
        private static List<(Regex pattern, string translation)> templates = new List<(Regex, string)>();

        public static string Language { get; private set; } = English;

        public static bool IsTranslating => Language != English && exact.Count > 0;

        /// <summary>
        /// Language for a saved setting; with nothing saved, Portuguese when
        /// Windows/macOS/Linux is set to Portuguese, English otherwise.
        /// </summary>
        public static string Resolve(string saved)
        {
            if (Languages.Any(l => l.Key == saved))
                return saved;
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt" ? PortugueseBrazil : English;
        }

        public static void SetLanguage(string language)
        {
            Language = Languages.Any(l => l.Key == language) ? language : English;
            exact = new Dictionary<string, string>(StringComparer.Ordinal);
            templates = new List<(Regex, string)>();
            if (Language == English)
                return;

            using var stream = typeof(Loc).Assembly.GetManifestResourceStream($"GDMENUCardManager.Core.Localization.{Language}.json");
            if (stream == null)
                return;
            var table = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? new Dictionary<string, string>();
            foreach (var pair in table)
            {
                if (string.IsNullOrEmpty(pair.Value))
                    continue;
                var key = Normalize(pair.Key);
                if (Regex.IsMatch(key, @"\{\d+\}"))
                {
                    var pattern = "^" + Regex.Replace(Regex.Escape(key), @"\\\{(\d+)}", m => $"(?<p{m.Groups[1].Value}>.*?)") + "$";
                    templates.Add((new Regex(pattern, RegexOptions.Singleline | RegexOptions.Compiled), pair.Value));
                }
                else
                {
                    exact[key] = pair.Value;
                }
            }
            // Longer templates first, so "Copying {0} of {1}" wins over "Copying {0}"
            templates = templates.OrderByDescending(t => t.pattern.ToString().Length).ToList();
        }

        /// <summary>Translated text, or the text itself when there is no translation</summary>
        public static string T(string text)
        {
            if (string.IsNullOrEmpty(text) || !IsTranslating)
                return text;

            var key = Normalize(text);
            if (exact.TryGetValue(key, out var hit))
                return hit;

            // Keep leading/trailing spaces and line breaks of labels like " in the main window."
            var trimmed = key.Trim();
            if (trimmed.Length != key.Length && exact.TryGetValue(trimmed, out hit))
            {
                int start = key.IndexOf(trimmed, StringComparison.Ordinal);
                return key.Substring(0, start) + hit + key.Substring(start + trimmed.Length);
            }

            foreach (var (pattern, translation) in templates)
            {
                var m = pattern.Match(key);
                if (!m.Success)
                    continue;
                return Regex.Replace(translation, @"\{(\d+)\}", p =>
                {
                    var g = m.Groups["p" + p.Groups[1].Value];
                    // The variable parts are names, paths and numbers: left as they are
                    return g.Success ? g.Value : p.Value;
                });
            }
            return text;
        }

        public static string T(string format, params object[] args) => string.Format(T(format), args);

        private static string Normalize(string s) => s.Replace("\r\n", "\n");
    }
}

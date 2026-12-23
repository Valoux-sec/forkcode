using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Markup;

namespace ForkCode.Services
{
    /// <summary>
    /// Interface texts. The source texts are Turkish; every other language is one file in Languages/ (see en.txt).
    /// A text without a translation is shown as written in the source.
    /// </summary>
    public static class L
    {
        private static Dictionary<string, string> _map = new();

        public static string Language { get; private set; } = "tr";

        /// <summary>Languages with a file, plus Turkish.</summary>
        public static IReadOnlyList<string> Available { get; } =
        [
            "tr",
            .. typeof(L).Assembly.GetManifestResourceNames()
                .Where(n => n.StartsWith("Languages.") && n.EndsWith(".txt"))
                .Select(n => n["Languages.".Length..^".txt".Length]).Order(),
        ];

        /// <param name="setting">"auto" or a language code.</param>
        public static void Init(string? setting)
        {
            var want = string.IsNullOrEmpty(setting) || setting == "auto" ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : setting;
            Language = Available.Contains(want) ? want : "en";
            _map = Language == "tr" ? new() : Load(Language);
        }

        public static Dictionary<string, string> Load(string language)
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Languages.{language}.txt")
                          ?? throw new FileNotFoundException("No such language: " + language);
            using var r = new StreamReader(s);
            return Parse(r.ReadToEnd());
        }

        public static Dictionary<string, string> Parse(string file)
        {
            var map = new Dictionary<string, string>();
            foreach (var raw in file.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                int i = line.IndexOf(" => ", StringComparison.Ordinal);
                if (i <= 0 || line[0] == '#') continue;
                map[line[..i].Replace("\\n", "\n")] = line[(i + 4)..].Replace("\\n", "\n");
            }
            return map;
        }

        public static string T(string text) => _map.TryGetValue(text, out var t) ? t : text;

        public static string F(string text, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(text), args);
    }
}

namespace ForkCode.Controls
{
    /// <summary>In XAML: Text="{c:T 'Kaydet'}"</summary>
    [MarkupExtensionReturnType(typeof(string))]
    public sealed class TExtension(string text) : MarkupExtension
    {
        [ConstructorArgument("text")]
        public string Text { get; } = text;

        public override object ProvideValue(IServiceProvider serviceProvider) => Services.L.T(Text);
    }
}

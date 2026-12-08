using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;

internal static class Strings
{
    private static readonly Dictionary<string, string[]> Messages = Read();

    internal static string Get(string key, params object[] arguments)
    {
        CultureInfo culture = Thread.CurrentThread.CurrentUICulture;
        string template = Messages[key][Column(culture)];
        return arguments.Length == 0 ? template : string.Format(culture, template, arguments);
    }

    private static int Column(CultureInfo culture)
    {
        string name = culture.Name;
        switch (culture.TwoLetterISOLanguageName)
        {
            case "zh":
                if (name.StartsWith("zh-Hans", StringComparison.OrdinalIgnoreCase)) return 1;
                return name.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("zh-CHT", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("zh-TW", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("zh-HK", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("zh-MO", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
            case "fr": return 4;
            case "ru": return 5;
            case "es": return 6;
            case "ko": return 7;
            default: return 3;
        }
    }

    private static Dictionary<string, string[]> Read()
    {
        var messages = new Dictionary<string, string[]>(StringComparer.Ordinal);
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("strings.tsv"))
        using (var reader = new StreamReader(stream, Archive.Utf8))
        {
            reader.ReadLine();
            for (string line; (line = reader.ReadLine()) != null;)
            {
                string[] fields = line.Split('\t');
                if (fields.Length != 8) throw new InvalidDataException("Invalid translation: " + fields[0]);
                messages.Add(fields[0], fields);
            }
        }
        return messages;
    }
}

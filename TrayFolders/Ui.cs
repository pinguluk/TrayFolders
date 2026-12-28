using System.Globalization;
using System.Windows;

namespace TrayFolders;

// Resources are replaced in place, so open windows and data templates update without a restart.
// Only UI text goes through this table. App names, user labels and category keys are never translated.
internal static class Ui
{
    internal sealed record Language(string Code, string Name);
    internal static readonly Language[] Languages =
    {
        new("system", "Windows"), new("en", "English"), new("es", "Español"), new("fr", "Français"),
        new("de", "Deutsch"), new("pt", "Português (Brasil)"), new("zh", "简体中文"), new("ja", "日本語")
    };

    private static readonly Dictionary<string, string[]> Table = Read();
    private static int _column = 1;
    internal static bool Translated => _column != 1;
    private static Dictionary<string, string[]> Read()
    {
        using var stream = typeof(Ui).Assembly.GetManifestResourceStream("Languages.tsv")!;
        using var reader = new StreamReader(stream);
        var table = new Dictionary<string, string[]>();
        reader.ReadLine();
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split('\t');
            if (fields.Length != Languages.Length) throw new InvalidDataException("Invalid translation: " + fields[0]);
            table.Add(fields[1], fields);
        }
        return table;
    }

    internal static string Text(string english) => Table.TryGetValue(english, out var fields) ? fields[_column] : english;

    internal static void Apply(string code)
    {
        if (code == "system") code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        _column = Math.Max(1, Array.FindIndex(Languages, l => l.Code == code));
        var resources = Application.Current.Resources;
        foreach (var fields in Table.Values) resources["Ui." + fields[0]] = fields[_column];
    }
}

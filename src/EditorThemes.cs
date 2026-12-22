// Coat — Epicteta Lupercal
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace Coat;

internal sealed record ThemeFile(string Name, bool DarkDialogs, Dictionary<string, string>? Colors, Dictionary<string, string>? Palette);

internal sealed class EditorThemes
{
    private static readonly Regex HexColor = new(@"\A#(?:[0-9a-f]{6}|[0-9a-f]{8})\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };
    private readonly Dictionary<string, ThemeFile> themes = new(StringComparer.OrdinalIgnoreCase);
    internal IReadOnlyDictionary<string, ThemeFile> Files => themes;
    internal EditorThemes(string folder)
    {
        foreach (string id in new[] { "classic", "bordeaux", "light", "synthwave" })
        {
            using var resource = typeof(EditorThemes).Assembly.GetManifestResourceStream($"Coat.Themes.{id}.json")
                ?? throw new InvalidDataException($"Coat theme resource missing: {id}");
            themes.Add(id, Read(resource));
        }
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (string file in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    using var stream = File.OpenRead(file);
                    string id = Path.GetFileNameWithoutExtension(file);
                    var theme = Read(stream);
                    if (themes.TryGetValue(id, out var builtIn))
                        theme = theme with { Colors = Merge(builtIn.Colors!, theme.Colors!), Palette = Merge(builtIn.Palette!, theme.Palette!) };
                    themes[id] = theme;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    System.Diagnostics.Trace.TraceWarning("Coat theme {0}: {1}", file, ex.Message);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Coat themes: {0}", ex.Message);
        }
    }

    internal ThemeFile this[string? id] => id != null && themes.TryGetValue(id, out var theme) ? theme : themes["classic"];

    private static ThemeFile Read(Stream stream)
    {
        var file = JsonSerializer.Deserialize<ThemeFile>(stream, Options);
        if (file == null || string.IsNullOrWhiteSpace(file.Name)) throw new JsonException("A theme needs a name.");
        return file with { Colors = ReadColors(file.Colors), Palette = ReadColors(file.Palette) };
    }

    private static Dictionary<string, string> ReadColors(Dictionary<string, string>? source)
    {
        var colors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in source ?? [])
            if (value != null && HexColor.IsMatch(value)) colors[key] = value;
        return colors;
    }

    private static Dictionary<string, string> Merge(Dictionary<string, string> baseColors, Dictionary<string, string> overrides)
    {
        var colors = new Dictionary<string, string>(baseColors, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in overrides) colors[key] = value;
        return colors;
    }
}

public partial class MainWindow
{
    private EditorThemes editorThemes = new(Path.Combine(AppContext.BaseDirectory, "Thèmes"));
    internal ThemeFile ActiveTheme => editorThemes[Shortcuts.Theme];
    private string ThemeColor(string key) => ActiveTheme.Colors!.GetValueOrDefault(key) ?? editorThemes["classic"].Colors![key];
    internal Brush ThemeBrush(string key) => EditorCanvas.Brush(key switch
    {
        "PlanBackground" or "PerspectiveBackground" => "#282828",
        "PlanGridMinor" => "#333333",
        "PlanGridMajor" => "#494949",
        "PlanText" when !ActiveTheme.DarkDialogs => "#B8C5D0",
        _ => ThemeColor(key)
    });
    private string ChromeColor(string color) => ActiveTheme.Palette!.GetValueOrDefault(color, color);
}

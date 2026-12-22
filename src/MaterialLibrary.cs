// Coat — Epicteta Lupercal
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;

namespace Coat;

internal static class MaterialLibrary
{
    private static readonly ConditionalWeakTable<string, BitmapImage> embedded = new();
    private sealed class Entry(FileInfo file)
    {
        internal readonly string Path = file.FullName;
        internal readonly long Length = file.Length;
        internal readonly DateTime Modified = file.LastWriteTimeUtc;
        internal BitmapImage? Thumbnail, Full;
        internal UnrealImage? SyncImage;
        internal bool Unreadable;
    }

    private static Dictionary<string, Entry> files = new(StringComparer.OrdinalIgnoreCase);
    internal static IEnumerable<string> Names => files.Keys;
    private static Entry? FindFile(string name)
    {
        if (files.TryGetValue(name, out var file)) return file;
        // A .map may keep the extension or the game-relative textures/ prefix.
        // Library entries omit the extension and normalize spaces to underscores.
        string key = name.Replace(' ', '_');
        if (SupportedImage(Path.GetExtension(key))) key = key[..^Path.GetExtension(key).Length];
        if (files.TryGetValue(key, out file)) return file;
        return key.StartsWith("textures/", StringComparison.OrdinalIgnoreCase)
            ? files.GetValueOrDefault(key["textures/".Length..]) : null;
    }

    private static bool SupportedImage(string extension) => extension.ToLowerInvariant() is
        ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".tif" or ".tiff";

    internal static string? Extension(string name) =>
        FindFile(name) is { } file ? Path.GetExtension(file.Path).ToLowerInvariant() : null;

    internal static UnrealImage? ForUnreal(string name)
    {
        if (FindFile(name) is not { } entry) return null;
        if (entry.Length > 32*1024*1024) throw new InvalidDataException("texture_too_large");
        return entry.SyncImage ??= UnrealImage.Read(File.ReadAllBytes(entry.Path), Path.GetExtension(entry.Path).ToLowerInvariant());
    }
    internal static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Assets", "Textures");
    internal static void Refresh()
    {
        try
        {
            var root = Directory.CreateDirectory(Folder);
            var next = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden };
            foreach (var file in root.EnumerateFiles("*", options).OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase))
            {
                if (!SupportedImage(file.Extension)) continue;
                string relative = Path.GetRelativePath(Folder, file.FullName).Replace(Path.DirectorySeparatorChar, '/');
                string stem = new string(relative[..^file.Extension.Length].Select(c =>
                    char.IsWhiteSpace(c) || "{}[]()\"".Contains(c) ? '_' : c).ToArray());
                string name = stem;
                for (int i = 2; next.ContainsKey(name); i++) name = stem + "_" + i;
                if (!FaceUV.SafeName(name)) continue;
                next[name] = files.TryGetValue(name, out var old) && old.Path == file.FullName &&
                    old.Length == file.Length && old.Modified == file.LastWriteTimeUtc ? old : new Entry(file);
            }
            files = next;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { System.Diagnostics.Trace.TraceWarning("Texture library: {0}", ex.Message); }
    }

    internal static BitmapImage? Image(Plan plan, string name, bool thumbnail = false)
    {
        var file = FindFile(name);
        try
        {
            if (plan.MaterialImages.TryGetValue(name, out var data)) return embedded.GetValue(data, EditorCanvas.DecodeImage);
            if (file == null || file.Unreadable) return null;
            if (thumbnail && file.Thumbnail != null) return file.Thumbnail;
            if (!thumbnail && file.Full != null) return file.Full;
            using var stream = File.OpenRead(file.Path);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            if (thumbnail) bmp.DecodePixelWidth = 100;
            bmp.StreamSource = stream;
            bmp.EndInit(); bmp.Freeze();
            if (thumbnail) file.Thumbnail = bmp; else file.Full = bmp;
            return bmp;
        }
        catch (Exception ex) when (ex is FormatException or IOException or NotSupportedException or ArgumentException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        { if (file != null && !plan.MaterialImages.ContainsKey(name)) file.Unreadable = true; return null; }
    }

    internal static string? ReadForProject(Plan plan, string name)
    {
        if (plan.MaterialImages.ContainsKey(name) || FindFile(name) is not { } file) return null;
        string data = Convert.ToBase64String(File.ReadAllBytes(file.Path));
        embedded.GetValue(data, EditorCanvas.DecodeImage);
        return data;
    }

    internal static V2 Size(Plan plan, string name) =>
        Image(plan, name) is { } image ? new(image.PixelWidth, image.PixelHeight) : new(64, 64);
}

public partial class MainWindow
{
    private void WatchMaterialLibrary()
    {
        if (!Directory.Exists(MaterialLibrary.Folder)) return;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            MaterialLibrary.Refresh();
            mainInspector?.RefreshMaterials?.Invoke();
            detachedInspector?.RefreshMaterials?.Invoke();
        };
        bool closed = false;
        void QueueRefresh(object sender, EventArgs args) => Dispatcher.BeginInvoke(() =>
        {
            if (closed) return;
            timer.Stop(); timer.Start();
        });
        try
        {
            var watcher = new FileSystemWatcher(MaterialLibrary.Folder) { IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
            watcher.Created += QueueRefresh; watcher.Changed += QueueRefresh; watcher.Deleted += QueueRefresh;
            watcher.Renamed += QueueRefresh; watcher.Error += QueueRefresh;
            Closed += (_, _) => { closed = true; timer.Stop(); watcher.Dispose(); };
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { System.Diagnostics.Trace.TraceWarning("Texture library watcher: {0}", ex.Message); }
    }
}

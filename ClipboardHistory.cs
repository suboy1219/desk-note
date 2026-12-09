using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace DeskNote;

internal enum ClipboardEntryKind
{
    Text,
    Image,
    Files,
}

internal sealed class ClipboardHistoryEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public DateTime CopiedAt { get; set; }

    public ClipboardEntryKind Kind { get; set; }

    public string? Text { get; set; }

    public string? ImageFile { get; set; }

    public int ImageWidth { get; set; }

    public int ImageHeight { get; set; }

    public List<string> Files { get; set; } = [];
}

internal sealed class ClipboardHistoryStore
{
    private const string HistoryFileName = "clipboard-history.json";
    private const string ImageDirectoryName = "clipboard-images";
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _historyPath;
    private readonly string _imageDirectory;
    private readonly List<ClipboardHistoryEntry> _entries = [];
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    public ClipboardHistoryStore(string appDirectory)
    {
        _historyPath = Path.Combine(appDirectory, HistoryFileName);
        _imageDirectory = Path.Combine(appDirectory, ImageDirectoryName);

        Load();
        if (RemoveExpired(DateTime.Now) > 0)
        {
            Save();
        }
    }

    public IReadOnlyList<ClipboardHistoryEntry> Entries => _entries;

    public string? LastError { get; private set; }

    public ClipboardHistoryEntry? AddText(string text, DateTime? copiedAt = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        LastError = null;
        var entry = new ClipboardHistoryEntry
        {
            CopiedAt = copiedAt ?? DateTime.Now,
            Kind = ClipboardEntryKind.Text,
            Text = text,
        };
        Insert(entry);
        return entry;
    }

    public ClipboardHistoryEntry? AddFiles(IEnumerable<string> paths, DateTime? copiedAt = null)
    {
        LastError = null;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !seen.Add(path))
            {
                continue;
            }

            files.Add(path);
        }

        if (files.Count == 0)
        {
            return null;
        }

        var entry = new ClipboardHistoryEntry
        {
            CopiedAt = copiedAt ?? DateTime.Now,
            Kind = ClipboardEntryKind.Files,
            Files = files,
        };
        Insert(entry);
        return entry;
    }

    public ClipboardHistoryEntry? AddImage(Image image, DateTime? copiedAt = null)
    {
        LastError = null;
        if (image.Width <= 0 || image.Height <= 0)
        {
            return null;
        }

        var id = Guid.NewGuid().ToString("N");
        var fileName = id + ".png";
        var path = Path.Combine(_imageDirectory, fileName);
        try
        {
            Directory.CreateDirectory(_imageDirectory);
            image.Save(path, ImageFormat.Png);
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or ExternalException
            or ArgumentException)
        {
            LastError = "保存剪贴板图片失败：" + ex.Message;
            return null;
        }

        var entry = new ClipboardHistoryEntry
        {
            Id = id,
            CopiedAt = copiedAt ?? DateTime.Now,
            Kind = ClipboardEntryKind.Image,
            ImageFile = fileName,
            ImageWidth = image.Width,
            ImageHeight = image.Height,
        };
        Insert(entry);
        return entry;
    }

    public bool Remove(string id)
    {
        LastError = null;
        var index = _entries.FindIndex(entry =>
            string.Equals(entry.Id, id, StringComparison.Ordinal));
        if (index < 0)
        {
            return false;
        }

        DeleteImageFile(_entries[index]);
        _entries.RemoveAt(index);
        Save();
        return true;
    }

    public int ClearAll()
    {
        LastError = null;
        var count = _entries.Count;
        foreach (var entry in _entries)
        {
            DeleteImageFile(entry);
        }

        _entries.Clear();
        if (count > 0)
        {
            Save();
        }

        return count;
    }

    public int ClearDue(DateTime now)
    {
        var removed = RemoveExpired(now);
        if (removed > 0)
        {
            Save();
        }

        return removed;
    }

    public string? GetImagePath(ClipboardHistoryEntry entry)
    {
        if (entry.Kind != ClipboardEntryKind.Image
            || string.IsNullOrWhiteSpace(entry.ImageFile))
        {
            return null;
        }

        var path = Path.Combine(_imageDirectory, Path.GetFileName(entry.ImageFile));
        return File.Exists(path) ? path : null;
    }

    public static DateTime GetLatestResetBoundary(DateTime now)
    {
        var todayReset = now.Date.AddHours(23);
        return now >= todayReset ? todayReset : todayReset.AddDays(-1);
    }

    private void Insert(ClipboardHistoryEntry entry)
    {
        _entries.Insert(0, entry);
        Save();
    }

    private int RemoveExpired(DateTime now)
    {
        var boundary = GetLatestResetBoundary(now);
        var expired = _entries.Where(entry => entry.CopiedAt < boundary).ToList();
        foreach (var entry in expired)
        {
            DeleteImageFile(entry);
            _entries.Remove(entry);
        }

        return expired.Count;
    }

    private void Load()
    {
        if (!File.Exists(_historyPath))
        {
            return;
        }

        try
        {
            var json = File.ReadAllText(_historyPath, Encoding.UTF8);
            var loaded = JsonSerializer.Deserialize<List<ClipboardHistoryEntry>>(json, _jsonOptions);
            if (loaded is null)
            {
                return;
            }

            var dropped = 0;
            foreach (var entry in loaded)
            {
                if (!Normalize(entry))
                {
                    dropped++;
                    continue;
                }

                _entries.Add(entry);
            }

            _entries.Sort((left, right) => right.CopiedAt.CompareTo(left.CopiedAt));
            if (dropped > 0)
            {
                Save();
            }
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or JsonException)
        {
            LastError = "读取剪贴板历史失败：" + ex.Message;
        }
    }

    private bool Normalize(ClipboardHistoryEntry entry)
    {
        entry.Id = string.IsNullOrWhiteSpace(entry.Id)
            ? Guid.NewGuid().ToString("N")
            : entry.Id;
        entry.Files ??= [];

        switch (entry.Kind)
        {
            case ClipboardEntryKind.Text:
                return entry.Text is not null;

            case ClipboardEntryKind.Image:
                if (string.IsNullOrWhiteSpace(entry.ImageFile))
                {
                    return false;
                }

                entry.ImageFile = Path.GetFileName(entry.ImageFile);
                var imagePath = Path.Combine(_imageDirectory, entry.ImageFile);
                return entry.ImageFile.Length > 0 && File.Exists(imagePath);

            case ClipboardEntryKind.Files:
                entry.Files = entry.Files
                    .Where(path => !string.IsNullOrWhiteSpace(path))
                    .ToList();
                return entry.Files.Count > 0;

            default:
                return false;
        }
    }

    private void Save()
    {
        try
        {
            var directory = Path.GetDirectoryName(_historyPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(_entries, _jsonOptions);
            var temporaryPath = _historyPath + ".tmp";
            File.WriteAllText(temporaryPath, json, Utf8NoBom);
            File.Move(temporaryPath, _historyPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastError = "保存剪贴板历史失败：" + ex.Message;
        }
    }

    private void DeleteImageFile(ClipboardHistoryEntry entry)
    {
        if (entry.Kind != ClipboardEntryKind.Image
            || string.IsNullOrWhiteSpace(entry.ImageFile))
        {
            return;
        }

        try
        {
            var path = Path.Combine(_imageDirectory, Path.GetFileName(entry.ImageFile));
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastError = "清理剪贴板图片失败：" + ex.Message;
        }
    }
}

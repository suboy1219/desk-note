using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace DeskNote;

internal sealed record AttachmentRef
{
    public const long MaxFileBytes = 100L * 1024 * 1024;
    private const string MarkerPrefix = "[[desknote-attachment-v1|";
    private const string MarkerSuffix = "]]";
    private const int MaxNameLength = 80;

    private static readonly Regex MarkerPattern = new(
        @"\[\[desknote-attachment-v1\|[0-9a-f]{64}\|[0-9]+\|[A-Za-z0-9_-]*\]\]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private AttachmentRef(string id, long size, string fileName)
    {
        Id = id;
        Size = size;
        FileName = fileName;
    }

    public string Id { get; }

    public long Size { get; }

    public string FileName { get; }

    public string LocalFileName => "a_" + FileName;

    public string RelativePath => "attachments/" + Id + "/" + LocalFileName;

    public AttachmentRef WithFileName(string fileName) => Create(Id, Size, fileName);

    public static AttachmentRef Create(string id, long size, string fileName)
    {
        if (!IsValidId(id))
        {
            throw new ArgumentException("附件标识无效。", nameof(id));
        }

        if (size < 0 || size > MaxFileBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(size));
        }

        return new AttachmentRef(id.ToLowerInvariant(), size, NormalizeFileName(fileName));
    }

    public static bool TryParseLine(string line, out AttachmentRef? attachment)
    {
        attachment = null;
        var value = line.Trim();
        if (!value.StartsWith(MarkerPrefix, StringComparison.Ordinal)
            || !value.EndsWith(MarkerSuffix, StringComparison.Ordinal))
        {
            return false;
        }

        var body = value[MarkerPrefix.Length..^MarkerSuffix.Length];
        var parts = body.Split('|');
        if (parts.Length != 3
            || !IsValidId(parts[0])
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var size)
            || size > MaxFileBytes
            || !TryDecodeName(parts[2], out var fileName))
        {
            return false;
        }

        try
        {
            attachment = new AttachmentRef(
                parts[0].ToLowerInvariant(),
                size,
                NormalizeFileName(fileName));
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public string ToMarker()
    {
        return MarkerPrefix
            + Id
            + "|"
            + Size.ToString(CultureInfo.InvariantCulture)
            + "|"
            + EncodeName(FileName)
            + MarkerSuffix;
    }

    public static string HumanizeMarkers(string text)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains(MarkerPrefix, StringComparison.Ordinal))
        {
            return text;
        }

        return MarkerPattern.Replace(
            text,
            match => TryParseLine(match.Value, out var attachment)
                ? "[附件] " + attachment!.FileName
                : match.Value);
    }

    public static IReadOnlyList<AttachmentRef> FindAll(string text)
    {
        var result = new List<AttachmentRef>();
        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        foreach (var line in normalized.Split('\n'))
        {
            if (TryParseLine(line, out var attachment))
            {
                result.Add(attachment!);
            }
        }

        return result;
    }

    internal static bool IsValidId(string value)
    {
        if (value.Length != 64)
        {
            return false;
        }

        foreach (var character in value)
        {
            if (!((character >= '0' && character <= '9')
                || (character >= 'a' && character <= 'f')
                || (character >= 'A' && character <= 'F')))
            {
                return false;
            }
        }

        return true;
    }

    private static string NormalizeFileName(string fileName)
    {
        var source = Path.GetFileName(fileName.Trim());
        if (string.IsNullOrWhiteSpace(source) || source is "." or "..")
        {
            source = "附件";
        }

        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(source.Length);
        foreach (var character in source)
        {
            builder.Append(
                character == '\uFFFC'
                    || character == '\uFFFD'
                    || char.IsControl(character)
                    || invalid.Contains(character)
                    ? '_'
                    : character);
        }

        var value = builder.ToString().Trim().TrimEnd('.');
        if (value.Length == 0)
        {
            value = "附件";
        }

        if (value.Length > MaxNameLength)
        {
            var extension = Path.GetExtension(value);
            if (extension.Length > 24)
            {
                extension = extension[..24];
            }

            var stem = Path.GetFileNameWithoutExtension(value);
            var stemLength = Math.Max(1, MaxNameLength - extension.Length);
            if (stem.Length > stemLength)
            {
                stem = stem[..stemLength];
            }

            value = stem + extension;
        }

        return value;
    }

    private static string EncodeName(string value) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(value))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static bool TryDecodeName(string value, out string decoded)
    {
        decoded = string.Empty;
        try
        {
            var base64 = value.Replace('-', '+').Replace('_', '/');
            base64 += new string('=', (4 - base64.Length % 4) % 4);
            decoded = Encoding.UTF8.GetString(Convert.FromBase64String(base64));
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeskNote;

internal static class SnipService
{
    private const int ClipboardAttempts = 4;
    private const int ClipboardRetryDelayMs = 50;

    public static Bitmap CaptureVirtualScreen(out Rectangle bounds)
    {
        bounds = SystemInformation.VirtualScreen;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            throw new InvalidOperationException("当前没有可截图的显示器。");
        }

        var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb);
        try
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.CopyFromScreen(
                bounds.Left,
                bounds.Top,
                0,
                0,
                bounds.Size,
                CopyPixelOperation.SourceCopy);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public static Bitmap Crop(Image source, Rectangle sourceBounds)
    {
        var crop = Rectangle.Intersect(new Rectangle(Point.Empty, source.Size), sourceBounds);
        if (crop.Width <= 0 || crop.Height <= 0)
        {
            throw new ArgumentException("截图区域为空。", nameof(sourceBounds));
        }

        var bitmap = new Bitmap(crop.Width, crop.Height, PixelFormat.Format32bppPArgb);
        try
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.DrawImage(
                source,
                new Rectangle(0, 0, crop.Width, crop.Height),
                crop,
                GraphicsUnit.Pixel);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public static Bitmap Clone(Image source)
    {
        var bitmap = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppPArgb);
        try
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.DrawImageUnscaled(source, 0, 0);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public static bool TryCopyToClipboard(Image image, out string? error)
    {
        error = null;
        for (var attempt = 0; attempt < ClipboardAttempts; attempt++)
        {
            try
            {
                Clipboard.SetImage(image);
                return true;
            }
            catch (ExternalException ex)
            {
                error = ex.Message;
                if (attempt + 1 < ClipboardAttempts)
                {
                    Thread.Sleep(ClipboardRetryDelayMs);
                }
            }
        }

        return false;
    }

    public static Bitmap? TryReadClipboardImage(out string? error)
    {
        error = null;
        for (var attempt = 0; attempt < ClipboardAttempts; attempt++)
        {
            try
            {
                if (!Clipboard.ContainsImage())
                {
                    return null;
                }

                using var image = Clipboard.GetImage();
                return image is null ? null : Clone(image);
            }
            catch (ExternalException ex)
            {
                error = ex.Message;
                if (attempt + 1 < ClipboardAttempts)
                {
                    Thread.Sleep(ClipboardRetryDelayMs);
                }
            }
        }

        return null;
    }

    public static string GetSaveDirectory(string? preferredDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(preferredDirectory)
            && Directory.Exists(preferredDirectory))
        {
            return preferredDirectory;
        }

        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        return Directory.Exists(pictures)
            ? pictures
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    public static string GetDefaultFileName(string prefix) =>
        prefix + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png";

    public static string? PickPngPath(
        IWin32Window owner,
        string title,
        string prefix,
        string? initialDirectory = null)
    {
        using var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = "PNG 图片 (*.png)|*.png",
            FilterIndex = 1,
            DefaultExt = "png",
            AddExtension = true,
            OverwritePrompt = true,
            CheckPathExists = true,
            FileName = GetDefaultFileName(prefix),
            InitialDirectory = GetSaveDirectory(initialDirectory),
            RestoreDirectory = true,
        };

        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
    }

    public static bool TrySavePng(Image image, string path, out string? error)
    {
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            image.Save(path, ImageFormat.Png);
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or ExternalException
            or ArgumentException)
        {
            error = ex.Message;
            return false;
        }
    }
}

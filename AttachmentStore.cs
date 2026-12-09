using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace DeskNote;

internal sealed class AttachmentException : Exception
{
    public AttachmentException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

internal sealed class AttachmentStore
{
    private const int CopyBufferSize = 81920;
    private readonly string _rootDirectory;

    public AttachmentStore(string appDirectory)
    {
        _rootDirectory = Path.Combine(appDirectory, "attachments");
    }

    public string GetLocalPath(AttachmentRef attachment) =>
        Path.Combine(_rootDirectory, attachment.Id, attachment.LocalFileName);

    public bool LocalPathsEqual(AttachmentRef first, AttachmentRef second) =>
        string.Equals(
            Path.GetFullPath(GetLocalPath(first)),
            Path.GetFullPath(GetLocalPath(second)),
            StringComparison.OrdinalIgnoreCase);

    public void CopyLocal(AttachmentRef source, AttachmentRef target)
    {
        if (LocalPathsEqual(source, target))
        {
            return;
        }

        var sourcePath = GetLocalPath(source);
        if (!File.Exists(sourcePath))
        {
            throw new AttachmentException("附件文件不在本机，暂时无法修改名称。");
        }

        var targetPath = GetLocalPath(target);
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
        File.Copy(sourcePath, targetPath, overwrite: true);
    }

    public bool DeleteLocal(AttachmentRef attachment)
    {
        var path = GetLocalPath(attachment);
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)
                && Directory.Exists(directory)
                && !Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            return false;
        }
    }

    public int CleanupUnreferenced(
        IReadOnlyCollection<AttachmentRef> referenced,
        TimeSpan minimumAge)
    {
        if (!Directory.Exists(_rootDirectory))
        {
            return 0;
        }

        var referencedPaths = referenced
            .Select(attachment => Path.GetFullPath(GetLocalPath(attachment)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var cutoff = DateTime.UtcNow - minimumAge;
        var removed = 0;

        foreach (var directory in Directory.EnumerateDirectories(_rootDirectory))
        {
            var id = Path.GetFileName(directory);
            if (!AttachmentRef.IsValidId(id))
            {
                continue;
            }

            foreach (var path in Directory.EnumerateFiles(directory))
            {
                var fileName = Path.GetFileName(path);
                if (fileName.Length <= 2
                    || !fileName.StartsWith("a_", StringComparison.Ordinal))
                {
                    continue;
                }

                AttachmentRef candidate;
                try
                {
                    candidate = AttachmentRef.Create(id, 0, fileName[2..]);
                }
                catch (ArgumentException)
                {
                    continue;
                }

                if (!string.Equals(candidate.LocalFileName, fileName, StringComparison.Ordinal)
                    || referencedPaths.Contains(Path.GetFullPath(path)))
                {
                    continue;
                }

                try
                {
                    if (File.GetLastWriteTimeUtc(path) > cutoff)
                    {
                        continue;
                    }

                    File.Delete(path);
                    removed++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }

            try
            {
                if (!Directory.EnumerateFileSystemEntries(directory).Any())
                {
                    Directory.Delete(directory);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        return removed;
    }

    public async Task<bool> HasValidCopyAsync(
        AttachmentRef attachment,
        bool verifyHash,
        CancellationToken cancellationToken)
    {
        var path = GetLocalPath(attachment);
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != attachment.Size)
        {
            return false;
        }

        return !verifyHash
            || string.Equals(
                await ComputeHashAsync(path, cancellationToken).ConfigureAwait(false),
                attachment.Id,
                StringComparison.Ordinal);
    }

    public async Task<AttachmentRef> ImportAsync(string sourcePath, CancellationToken cancellationToken)
    {
        return await ImportAsync(
            sourcePath,
            Path.GetFileName(sourcePath),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<AttachmentRef> ImportAsync(
        string sourcePath,
        string fileName,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_rootDirectory);

        var sourceInfo = new FileInfo(sourcePath);
        if (!sourceInfo.Exists)
        {
            throw new AttachmentException("所选文件不存在。");
        }

        if (sourceInfo.Length > AttachmentRef.MaxFileBytes)
        {
            throw new AttachmentException(
                "附件超过 100 MB，无法添加。");
        }

        var tempPath = CreateTempPath();
        try
        {
            var (id, size) = await CopyAndHashAsync(
                sourcePath,
                tempPath,
                cancellationToken).ConfigureAwait(false);
            var attachment = AttachmentRef.Create(id, size, fileName);
            var targetPath = GetLocalPath(attachment);
            var targetDirectory = Path.GetDirectoryName(targetPath)!;
            Directory.CreateDirectory(targetDirectory);

            var targetInfo = new FileInfo(targetPath);
            if (targetInfo.Exists && targetInfo.Length == size)
            {
                TryDelete(tempPath);
            }
            else
            {
                File.Move(tempPath, targetPath, overwrite: true);
            }

            return attachment;
        }
        finally
        {
            TryDelete(tempPath);
        }
    }

    public async Task<AttachmentRef> ImportImageAsync(
        Bitmap image,
        string fileName,
        CancellationToken cancellationToken)
    {
        var tempPath = CreateTempPath();
        try
        {
            image.Save(tempPath, ImageFormat.Png);
            return await ImportAsync(tempPath, fileName, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or ExternalException
            or ArgumentException)
        {
            throw new AttachmentException("无法保存截图：" + ex.Message, ex);
        }
        finally
        {
            TryDelete(tempPath);
        }
    }

    public string CreateTempPath()
    {
        Directory.CreateDirectory(_rootDirectory);
        return Path.Combine(_rootDirectory, ".download-" + Guid.NewGuid().ToString("N") + ".tmp");
    }

    public async Task<string> CommitDownloadAsync(
        AttachmentRef attachment,
        string tempPath,
        CancellationToken cancellationToken)
    {
        try
        {
            var info = new FileInfo(tempPath);
            if (!info.Exists || info.Length != attachment.Size)
            {
                throw new AttachmentException(
                    "下载的附件大小不正确，请重试。");
            }

            var hash = await ComputeHashAsync(tempPath, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(hash, attachment.Id, StringComparison.Ordinal))
            {
                throw new AttachmentException(
                    "下载的附件校验失败，可能已损坏。");
            }

            var targetPath = GetLocalPath(attachment);
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
            File.Move(tempPath, targetPath, overwrite: true);
            return targetPath;
        }
        finally
        {
            TryDelete(tempPath);
        }
    }

    public void RemoveTempFile(string tempPath) => TryDelete(tempPath);

    private static async Task<(string Id, long Size)> CopyAndHashAsync(
        string sourcePath,
        string targetPath,
        CancellationToken cancellationToken)
    {
        await using var source = new FileStream(
            sourcePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            CopyBufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using var target = new FileStream(
            targetPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            CopyBufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[CopyBufferSize];
        long total = 0;

        while (true)
        {
            var read = await source
                .ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)
                .ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total > AttachmentRef.MaxFileBytes)
            {
                throw new AttachmentException("附件超过 100 MB，无法添加。");
            }

            hash.AppendData(buffer, 0, read);
            await target
                .WriteAsync(buffer.AsMemory(0, read), cancellationToken)
                .ConfigureAwait(false);
        }

        await target.FlushAsync(cancellationToken).ConfigureAwait(false);
        var id = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        return (id, total);
    }

    private static async Task<string> ComputeHashAsync(
        string path,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            CopyBufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
        }
    }
}

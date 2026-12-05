using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace DeskNote;

internal enum WebDavSyncStatus
{
    UpToDate,
    Uploaded,
    Downloaded,
    Conflict,
    NotConfigured,
    Failed,
}

internal enum ConflictResolution
{
    KeepLocal,
    UseRemote,
    Cancel,
}

internal sealed record ConflictInfo(
    string LocalText,
    string RemoteText,
    DateTimeOffset? RemoteLastModified);

internal sealed record WebDavSyncResult(
    WebDavSyncStatus Status,
    string? Text = null,
    string? Message = null,
    string? Warning = null);

internal sealed class WebDavSyncService
{
    private readonly WebDavSettings _settings;
    private readonly AttachmentStore _attachments;
    private readonly Action? _persistSettings;

    public WebDavSyncService(WebDavSettings settings, AttachmentStore attachments, Action? persistSettings = null)
    {
        _settings = settings;
        _attachments = attachments;
        _persistSettings = persistSettings;
    }

    public async Task<WebDavSyncResult> SyncAsync(
        string localText,
        Func<ConflictInfo, ConflictResolution> resolveConflict,
        CancellationToken cancellationToken)
    {
        if (!_settings.IsConfigured)
        {
            return new WebDavSyncResult(WebDavSyncStatus.NotConfigured);
        }

        WebDavClient client;
        try
        {
            client = CreateClient();
        }
        catch (WebDavException ex)
        {
            return new WebDavSyncResult(WebDavSyncStatus.Failed, Message: ex.Message);
        }

        using (client)
        {
            try
            {
                EnsureSyncIdentity();
                var local = Canonicalize(localText);
                var result = await SyncTextAsync(
                    client,
                    local,
                    resolveConflict,
                    cancellationToken).ConfigureAwait(false);

                if (result.Status is WebDavSyncStatus.Uploaded
                    or WebDavSyncStatus.Downloaded
                    or WebDavSyncStatus.UpToDate)
                {
                    var finalText = result.Status == WebDavSyncStatus.Downloaded
                        ? Canonicalize(result.Text ?? string.Empty)
                        : local;
                    var attachmentWarning = await SyncAttachmentsAsync(
                        client,
                        finalText,
                        cancellationToken).ConfigureAwait(false);
                    var deletionWarning = string.IsNullOrEmpty(attachmentWarning)
                        ? await ProcessPendingAttachmentDeletionsAsync(
                            client,
                            finalText,
                            cancellationToken).ConfigureAwait(false)
                        : null;
                    var warnings = new[] { attachmentWarning, deletionWarning }
                        .Where(value => !string.IsNullOrEmpty(value))
                        .ToArray();
                    if (warnings.Length > 0)
                    {
                        result = result with { Warning = string.Join(" ", warnings) };
                    }
                }

                return result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (WebDavException ex)
            {
                return new WebDavSyncResult(WebDavSyncStatus.Failed, Message: ex.Message);
            }
            catch (HttpRequestException ex)
            {
                return new WebDavSyncResult(
                    WebDavSyncStatus.Failed,
                    Message: "网络错误：" + ex.Message);
            }
            catch (Exception ex)
            {
                return new WebDavSyncResult(
                    WebDavSyncStatus.Failed,
                    Message: "同步失败：" + ex.Message);
            }
        }
    }

    public async Task<string> EnsureAttachmentDownloadedAsync(
        AttachmentRef attachment,
        CancellationToken cancellationToken)
    {
        var localPath = _attachments.GetLocalPath(attachment);
        if (await _attachments
                .HasValidCopyAsync(attachment, verifyHash: true, cancellationToken)
                .ConfigureAwait(false))
        {
            return localPath;
        }

        if (!_settings.IsConfigured)
        {
            throw new AttachmentException("附件尚未下载到本机，请先配置并启用云同步。");
        }

        using var client = CreateClient();
        try
        {
            await EnsureAttachmentAvailableAsync(
                client,
                attachment,
                verifyLocalHash: true,
                cancellationToken).ConfigureAwait(false);
            return localPath;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (WebDavException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new AttachmentException("读取附件失败：" + ex.Message, ex);
        }
    }

    internal static string Canonicalize(string text)
    {
        return text.Replace("\r\n", "\n").Replace('\r', '\n');
    }

    private async Task<WebDavSyncResult> SyncTextAsync(
        WebDavClient client,
        string local,
        Func<ConflictInfo, ConflictResolution> resolveConflict,
        CancellationToken cancellationToken)
    {
        var remote = await client.DownloadAsync(cancellationToken).ConfigureAwait(false);

        if (remote is null)
        {
            if (local.Length == 0)
            {
                MarkSynced(local);
                return new WebDavSyncResult(WebDavSyncStatus.UpToDate);
            }

            return await UploadAsync(client, local, remote: null, cancellationToken)
                .ConfigureAwait(false);
        }

        var remoteText = Canonicalize(remote.Text);
        if (string.Equals(local, remoteText, StringComparison.Ordinal))
        {
            MarkSynced(local);
            return new WebDavSyncResult(WebDavSyncStatus.UpToDate);
        }

        var lastHash = _settings.LastSyncedHash;
        var hasPreviousSync = !string.IsNullOrEmpty(lastHash);
        var localChanged = !hasPreviousSync
            || !string.Equals(Hash(local), lastHash, StringComparison.Ordinal);
        var remoteChanged = !hasPreviousSync
            || !string.Equals(Hash(remoteText), lastHash, StringComparison.Ordinal);

        if (!hasPreviousSync)
        {
            if (local.Length == 0)
            {
                return Download(remote, remoteText);
            }

            if (remoteText.Length == 0)
            {
                return await UploadAsync(client, local, remote, cancellationToken)
                    .ConfigureAwait(false);
            }

            return await ResolveConflictAsync(
                client,
                local,
                remote,
                remoteText,
                resolveConflict,
                cancellationToken).ConfigureAwait(false);
        }

        if (!localChanged && remoteChanged)
        {
            return Download(remote, remoteText);
        }

        if (localChanged && !remoteChanged)
        {
            return await UploadAsync(client, local, remote, cancellationToken)
                .ConfigureAwait(false);
        }

        if (localChanged && remoteChanged)
        {
            return await ResolveConflictAsync(
                client,
                local,
                remote,
                remoteText,
                resolveConflict,
                cancellationToken).ConfigureAwait(false);
        }

        MarkSynced(remoteText);
        return new WebDavSyncResult(WebDavSyncStatus.UpToDate);
    }

    private async Task<string?> SyncAttachmentsAsync(
        WebDavClient client,
        string canonicalText,
        CancellationToken cancellationToken)
    {
        var attachments = AttachmentRef.FindAll(canonicalText)
            .GroupBy(attachment => attachment.RelativePath, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToArray();
        if (attachments.Length == 0)
        {
            return null;
        }

        var failures = new List<string>();
        foreach (var attachment in attachments)
        {
            try
            {
                await EnsureAttachmentAvailableAsync(
                    client,
                    attachment,
                    verifyLocalHash: false,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (WebDavException ex)
            {
                failures.Add(attachment.FileName + "：" + ex.Message);
                break;
            }
            catch (Exception ex) when (ex is AttachmentException
                or IOException
                or UnauthorizedAccessException)
            {
                failures.Add(attachment.FileName + "：" + ex.Message);
            }
        }

        if (failures.Count == 0)
        {
            return null;
        }

        var detail = string.Join("；", failures.Take(3));
        if (failures.Count > 3)
        {
            detail += "；另有 " + (failures.Count - 3) + " 个";
        }

        return "附件同步失败（" + failures.Count + " 个）：" + detail;
    }

    private async Task<string?> ProcessPendingAttachmentDeletionsAsync(
        WebDavClient client,
        string canonicalText,
        CancellationToken cancellationToken)
    {
        if (_settings.PendingAttachmentDeletions.Count == 0)
        {
            return null;
        }

        var referencedPaths = AttachmentRef.FindAll(canonicalText)
            .Select(attachment => attachment.RelativePath)
            .ToHashSet(StringComparer.Ordinal);
        var failures = new List<string>();

        for (var index = _settings.PendingAttachmentDeletions.Count - 1; index >= 0; index--)
        {
            var relativePath = _settings.PendingAttachmentDeletions[index];
            if (!IsSafeAttachmentDeletionPath(relativePath)
                || referencedPaths.Contains(relativePath))
            {
                _settings.PendingAttachmentDeletions.RemoveAt(index);
                continue;
            }

            try
            {
                var current = await client.DownloadAsync(cancellationToken).ConfigureAwait(false);
                if (current is null
                    || !string.Equals(Canonicalize(current.Text), canonicalText, StringComparison.Ordinal))
                {
                    failures.Add("远端便签已变化，请再次同步");
                    break;
                }

                await client
                    .DeleteFileAsync(relativePath, cancellationToken)
                    .ConfigureAwait(false);
                _settings.PendingAttachmentDeletions.RemoveAt(index);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (WebDavException ex)
            {
                failures.Add(ex.Message);
                break;
            }
        }

        return failures.Count == 0
            ? null
            : "远端附件清理失败：" + string.Join("；", failures.Take(3));
    }

    private static bool IsSafeAttachmentDeletionPath(string relativePath)
    {
        var segments = relativePath.Split('/');
        if (segments.Length != 3
            || !string.Equals(segments[0], "attachments", StringComparison.Ordinal)
            || segments[1].Length != 64
            || !segments[1].All(char.IsAsciiHexDigit)
            || !segments[2].StartsWith("a_", StringComparison.Ordinal))
        {
            return false;
        }

        return string.Equals(
            AttachmentRef.Create(segments[1], 0, segments[2][2..]).RelativePath,
            relativePath,
            StringComparison.Ordinal);
    }

    private async Task EnsureAttachmentAvailableAsync(
        WebDavClient client,
        AttachmentRef attachment,
        bool verifyLocalHash,
        CancellationToken cancellationToken)
    {
        var localValid = await _attachments
            .HasValidCopyAsync(attachment, verifyLocalHash, cancellationToken)
            .ConfigureAwait(false);
        var remoteState = await client
            .GetFileStateAsync(attachment.RelativePath, cancellationToken)
            .ConfigureAwait(false);

        if (localValid)
        {
            if (remoteState == RemoteFileState.Exists)
            {
                return;
            }

            var localPath = _attachments.GetLocalPath(attachment);
            if (!await _attachments
                    .HasValidCopyAsync(attachment, verifyHash: true, cancellationToken)
                    .ConfigureAwait(false))
            {
                throw new AttachmentException("本地附件校验失败，请重新添加该文件。");
            }

            await client
                .UploadFileAsync(attachment.RelativePath, localPath, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        if (remoteState == RemoteFileState.Missing)
        {
            throw new AttachmentException("附件在本机和远端都不存在，请重新添加该文件。");
        }

        var tempPath = _attachments.CreateTempPath();
        try
        {
            await using (var target = new FileStream(
                tempPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                await client.DownloadFileAsync(
                    attachment.RelativePath,
                    target,
                    attachment.Size,
                    cancellationToken).ConfigureAwait(false);
            }

            await _attachments
                .CommitDownloadAsync(attachment, tempPath, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (WebDavException ex) when (ex.Kind == WebDavFailureKind.NotFound)
        {
            throw new AttachmentException("远端附件不存在，且本机没有可用副本。", ex);
        }
        finally
        {
            _attachments.RemoveTempFile(tempPath);
        }
    }

    private WebDavClient CreateClient()
    {
        var password = SecretProtector.Unprotect(_settings.PasswordProtected);
        if (!string.IsNullOrEmpty(_settings.PasswordProtected) && string.IsNullOrEmpty(password))
        {
            throw new WebDavException(
                WebDavFailureKind.Authentication,
                "已保存的密码无法解密，请在云同步设置中重新输入密码。");
        }

        return new WebDavClient(_settings.Url, _settings.UserName, password);
    }

    private async Task<WebDavSyncResult> ResolveConflictAsync(
        WebDavClient client,
        string local,
        RemoteNote remote,
        string remoteText,
        Func<ConflictInfo, ConflictResolution> resolveConflict,
        CancellationToken cancellationToken)
    {
        var resolution = resolveConflict(
            new ConflictInfo(local, remote.Text, remote.LastModified));

        if (resolution == ConflictResolution.UseRemote)
        {
            return Download(remote, remoteText);
        }

        if (resolution == ConflictResolution.KeepLocal)
        {
            return await UploadAsync(client, local, remote, cancellationToken)
                .ConfigureAwait(false);
        }

        return new WebDavSyncResult(
            WebDavSyncStatus.Conflict,
            Message: "本地和远端都有修改，本次未同步。");
    }

    private async Task<WebDavSyncResult> UploadAsync(
        WebDavClient client,
        string local,
        RemoteNote? remote,
        CancellationToken cancellationToken)
    {
        // Include removals made with the keyboard, as well as the attachment context menu.
        // Persist before publishing so failed uploads/deletions can safely be retried.
        if (remote is not null)
        {
            var retained = AttachmentRef.FindAll(local)
                .Select(attachment => attachment.RelativePath)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var attachment in AttachmentRef.FindAll(Canonicalize(remote.Text)))
            {
                if (!retained.Contains(attachment.RelativePath))
                {
                    _settings.QueueAttachmentDeletion(attachment.RelativePath);
                }
            }

            if (_settings.PendingAttachmentDeletions.Count > 0)
            {
                _persistSettings?.Invoke();
            }
        }

        await client.UploadAsync(
            ToRemoteText(local),
            remote?.ETag,
            remote is null,
            cancellationToken).ConfigureAwait(false);
        MarkSynced(local);
        return new WebDavSyncResult(WebDavSyncStatus.Uploaded);
    }

    private WebDavSyncResult Download(RemoteNote remote, string remoteText)
    {
        MarkSynced(remoteText);
        return new WebDavSyncResult(WebDavSyncStatus.Downloaded, remote.Text);
    }

    private void EnsureSyncIdentity()
    {
        var identity = ComputeIdentity();
        if (!string.Equals(_settings.LastSyncIdentity, identity, StringComparison.Ordinal))
        {
            _settings.ResetSyncState();
            _settings.LastSyncIdentity = identity;
        }
    }

    private void MarkSynced(string canonicalText)
    {
        _settings.LastSyncedHash = Hash(canonicalText);
        _settings.LastSyncIdentity = ComputeIdentity();
        _settings.LastSyncedAt = DateTimeOffset.Now;
    }

    private string ComputeIdentity()
    {
        var value = _settings.Url.Trim()
            + "\n" + _settings.UserName
            + "\n" + _settings.PasswordProtected;
        return Hash(value);
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string ToRemoteText(string canonicalText) =>
        canonicalText.Replace("\n", "\r\n");
}

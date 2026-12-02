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
    string? Message = null);

internal sealed class WebDavSyncService
{
    private readonly WebDavSettings _settings;

    public WebDavSyncService(WebDavSettings settings)
    {
        _settings = settings;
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

        var password = SecretProtector.Unprotect(_settings.PasswordProtected);
        if (!string.IsNullOrEmpty(_settings.PasswordProtected) && string.IsNullOrEmpty(password))
        {
            return new WebDavSyncResult(
                WebDavSyncStatus.Failed,
                Message: "已保存的密码无法解密，请在云同步设置中重新输入密码。");
        }

        WebDavClient client;
        try
        {
            client = new WebDavClient(_settings.Url, _settings.UserName, password);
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

    internal static string Canonicalize(string text)
    {
        return text.Replace("\r\n", "\n").Replace('\r', '\n');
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

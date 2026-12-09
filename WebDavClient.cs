using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace DeskNote;

internal enum WebDavFailureKind
{
    InvalidConfiguration,
    Network,
    Timeout,
    Authentication,
    Authorization,
    Conflict,
    PreconditionFailed,
    NotFound,
    Server,
}

internal enum RemoteFileState
{
    Missing,
    Exists,
    Unknown,
}

internal sealed class WebDavException : Exception
{
    public WebDavException(WebDavFailureKind kind, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
    }

    public WebDavFailureKind Kind { get; }
}

internal sealed record RemoteNote(string Text, string? ETag, DateTimeOffset? LastModified);

internal sealed record WebDavEntry(
    string RelativePath,
    bool IsCollection,
    long? Length,
    DateTimeOffset? LastModified);

internal sealed class WebDavClient : IDisposable
{
    private const int MaxNoteChars = 2 * 1024 * 1024;
    private readonly HttpClient _client;
    private readonly Uri _fileUri;

    public WebDavClient(string url, string userName, string password)
    {
        if (!TryNormalizeUri(url, out var fileUri, out var error, out _))
        {
            throw new WebDavException(WebDavFailureKind.InvalidConfiguration, error);
        }

        _fileUri = fileUri!;

        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = false,
        };

        _client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(25),
        };
        var version = typeof(WebDavClient).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("DeskNote/" + version);

        if (!string.IsNullOrEmpty(userName) || !string.IsNullOrEmpty(password))
        {
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes(userName + ":" + password));
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
        }
    }

    public static bool TryNormalizeUri(
        string value,
        out Uri? uri,
        out string error,
        out bool insecure)
    {
        uri = null;
        error = string.Empty;
        insecure = false;

        if (string.IsNullOrWhiteSpace(value))
        {
            error = "请填写 WebDAV 文件地址。";
            return false;
        }

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var parsed))
        {
            error = "地址格式不正确，请填写完整的 http(s) 地址。";
            return false;
        }

        if (parsed.Scheme != Uri.UriSchemeHttps && parsed.Scheme != Uri.UriSchemeHttp)
        {
            error = "只支持 http 或 https 地址。";
            return false;
        }

        if (!string.IsNullOrEmpty(parsed.UserInfo))
        {
            error = "请不要把用户名或密码写进地址，填写到下方输入框。";
            return false;
        }

        if (!string.IsNullOrEmpty(parsed.Fragment))
        {
            error = "地址不能包含 # 片段。";
            return false;
        }

        if (parsed.Scheme == Uri.UriSchemeHttp)
        {
            if (!IsPrivateHost(parsed.Host))
            {
                error = "公网 WebDAV 必须使用 HTTPS，以免明文传输密码。";
                return false;
            }

            insecure = true;
        }

        var builder = new UriBuilder(parsed);
        if (string.IsNullOrEmpty(builder.Path) || builder.Path.EndsWith('/'))
        {
            builder.Path = builder.Path.TrimEnd('/') + "/note.txt";
        }

        uri = builder.Uri;
        return true;
    }

    public async Task<RemoteNote?> DownloadAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _fileUri);
        using var response = await SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        ThrowIfNotSuccess(response, "下载远端便签");

        if (response.Content.Headers.ContentLength > MaxNoteChars)
        {
            throw new WebDavException(WebDavFailureKind.Server, "远端便签超过 2 MB，已停止下载。");
        }

        await using var stream = await response.Content
            .ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);
        var text = await ReadLimitedTextAsync(stream, cancellationToken).ConfigureAwait(false);
        return new RemoteNote(
            text,
            response.Headers.ETag?.Tag,
            response.Content.Headers.LastModified);
    }

    public async Task<RemoteNote> UploadAsync(
        string text,
        string? ifMatch,
        bool remoteExpectedMissing,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, _fileUri)
            {
                Content = new StringContent(text, new UTF8Encoding(false), "text/plain"),
            };

            if (!string.IsNullOrEmpty(ifMatch)
                && !ifMatch.StartsWith("W/", StringComparison.OrdinalIgnoreCase))
            {
                request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
            }
            else if (remoteExpectedMissing)
            {
                request.Headers.TryAddWithoutValidation("If-None-Match", "*");
            }

            using var response = await SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);

            if (attempt == 0
                && (response.StatusCode == HttpStatusCode.Conflict
                    || response.StatusCode == HttpStatusCode.NotFound))
            {
                await EnsureParentCollectionsAsync(_fileUri, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (response.StatusCode == HttpStatusCode.PreconditionFailed)
            {
                throw new WebDavException(
                    WebDavFailureKind.PreconditionFailed,
                    "远端便签已被其他设备修改，请重新同步。");
            }

            ThrowIfNotSuccess(response, "上传便签");
            return new RemoteNote(
                text,
                response.Headers.ETag?.Tag,
                response.Content.Headers.LastModified);
        }
    }

    public async Task<RemoteFileState> GetFileStateAsync(
        string relativePath,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Head,
            BuildChildUri(relativePath));
        using var response = await SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        if (response.IsSuccessStatusCode)
        {
            return RemoteFileState.Exists;
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return RemoteFileState.Missing;
        }

        if (response.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented)
        {
            return await GetFileStateWithPropFindAsync(relativePath, cancellationToken)
                .ConfigureAwait(false);
        }

        ThrowIfNotSuccess(response, "检查远端附件");
        return RemoteFileState.Unknown;
    }

    public async Task DownloadFileAsync(
        string relativePath,
        Stream destination,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            BuildChildUri(relativePath));
        using var response = await SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            throw new WebDavException(
                WebDavFailureKind.NotFound,
                "远端附件不存在。");
        }

        ThrowIfNotSuccess(response, "下载附件");
        if (response.Content.Headers.ContentLength > maxBytes)
        {
            throw new WebDavException(
                WebDavFailureKind.Server,
                "附件大小与记录不一致，已停止下载。");
        }

        await using var source = await response.Content
            .ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);
        var buffer = new byte[81920];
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
            if (total > maxBytes)
            {
                throw new WebDavException(
                    WebDavFailureKind.Server,
                    "附件大小与记录不一致，已停止下载。");
            }

            await destination
                .WriteAsync(buffer.AsMemory(0, read), cancellationToken)
                .ConfigureAwait(false);
        }

        await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UploadFileAsync(
        string relativePath,
        string localPath,
        CancellationToken cancellationToken)
    {
        var uri = BuildChildUri(relativePath);
        for (var attempt = 0; ; attempt++)
        {
            await using var source = new FileStream(
                localPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var request = new HttpRequestMessage(HttpMethod.Put, uri)
            {
                Content = new StreamContent(source),
            };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            request.Content.Headers.ContentLength = source.Length;

            using var response = await SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);

            if (attempt == 0
                && (response.StatusCode == HttpStatusCode.Conflict
                    || response.StatusCode == HttpStatusCode.NotFound))
            {
                await EnsureParentCollectionsAsync(uri, cancellationToken).ConfigureAwait(false);
                continue;
            }

            ThrowIfNotSuccess(response, "上传附件");
            return;
        }
    }

    public async Task DeleteFileAsync(
        string relativePath,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Delete,
            BuildChildUri(relativePath));
        using var response = await SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return;
        }

        ThrowIfNotSuccess(response, "删除远端附件");
    }

    public async Task DeleteCollectionAsync(
        string relativePath,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Delete,
            BuildChildUri(relativePath, collection: true));
        using var response = await SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict)
        {
            return;
        }

        ThrowIfNotSuccess(response, "删除远端附件目录");
    }

    public async Task<IReadOnlyList<WebDavEntry>?> ListCollectionAsync(
        string relativePath,
        CancellationToken cancellationToken)
    {
        var uri = BuildChildUri(relativePath, collection: true);
        using var request = new HttpRequestMessage(new HttpMethod("PROPFIND"), uri);
        request.Headers.TryAddWithoutValidation("Depth", "1");
        request.Content = new StringContent(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>"
                + "<d:propfind xmlns:d=\"DAV:\"><d:prop>"
                + "<d:resourcetype/><d:getlastmodified/><d:getcontentlength/>"
                + "</d:prop></d:propfind>",
            Encoding.UTF8,
            "application/xml");

        using var response = await SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return Array.Empty<WebDavEntry>();
        }

        if (response.StatusCode is HttpStatusCode.MethodNotAllowed
            or HttpStatusCode.NotImplemented)
        {
            return null;
        }

        ThrowIfNotSuccess(response, "列出远端附件");

        const int maxListingChars = 4 * 1024 * 1024;
        if (response.Content.Headers.ContentLength > maxListingChars)
        {
            throw new WebDavException(
                WebDavFailureKind.Server,
                "远端附件目录列表过大，已停止读取。");
        }

        var xml = await response.Content
            .ReadAsStringAsync(cancellationToken)
            .ConfigureAwait(false);
        if (xml.Length > maxListingChars)
        {
            throw new WebDavException(
                WebDavFailureKind.Server,
                "远端附件目录列表过大，已停止读取。");
        }

        return ParseMultiStatus(xml, uri, relativePath);
    }

    public async Task TestAsync(CancellationToken cancellationToken)
    {
        using (var head = new HttpRequestMessage(HttpMethod.Head, _fileUri))
        using (var response = await SendAsync(
            head,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false))
        {
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound)
            {
                return;
            }

            if (response.StatusCode is not (HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented))
            {
                ThrowIfNotSuccess(response, "连接 WebDAV");
                return;
            }
        }

        using (var propfind = new HttpRequestMessage(new HttpMethod("PROPFIND"), _fileUri))
        {
            propfind.Headers.TryAddWithoutValidation("Depth", "0");
            using var response = await SendAsync(
                propfind,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);

            if (response.IsSuccessStatusCode
                || response.StatusCode is HttpStatusCode.MultiStatus or HttpStatusCode.NotFound)
            {
                return;
            }

            if (response.StatusCode is not (HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented))
            {
                ThrowIfNotSuccess(response, "连接 WebDAV");
                return;
            }
        }

        using var options = new HttpRequestMessage(HttpMethod.Options, _fileUri);
        using var optionsResponse = await SendAsync(
            options,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        ThrowIfNotSuccess(optionsResponse, "连接 WebDAV");
    }

    public void Dispose() => _client.Dispose();

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        HttpCompletionOption completionOption,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _client
                .SendAsync(request, completionOption, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new WebDavException(
                WebDavFailureKind.Timeout,
                "连接超时，请检查服务器地址和网络。",
                ex);
        }
        catch (HttpRequestException ex)
        {
            throw new WebDavException(
                WebDavFailureKind.Network,
                "网络错误：" + ex.Message,
                ex);
        }
    }

    private async Task EnsureParentCollectionsAsync(
        Uri fileUri,
        CancellationToken cancellationToken)
    {
        var segments = Uri.UnescapeDataString(fileUri.AbsolutePath)
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var count = 1; count < segments.Length; count++)
        {
            var path = "/" + string.Join('/', segments.Take(count)) + "/";
            var builder = new UriBuilder(fileUri)
            {
                Path = path,
                Query = fileUri.Query.TrimStart('?'),
                Fragment = string.Empty,
            };

            using var request = new HttpRequestMessage(new HttpMethod("MKCOL"), builder.Uri);
            using var response = await SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                ThrowIfNotSuccess(response, "创建远端目录");
            }
        }
    }

    private Uri BuildChildUri(string relativePath, bool collection = false)
    {
        var segments = relativePath
            .Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString);
        var child = new Uri(_fileUri, string.Join('/', segments));
        var builder = new UriBuilder(child);
        if (collection && !builder.Path.EndsWith('/'))
        {
            builder.Path += "/";
        }

        if (!string.IsNullOrEmpty(_fileUri.Query))
        {
            builder.Query = _fileUri.Query.TrimStart('?');
        }

        return builder.Uri;
    }

    private static IReadOnlyList<WebDavEntry> ParseMultiStatus(
        string xml,
        Uri requestUri,
        string requestedRelativePath)
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(xml);
        }
        catch (XmlException ex)
        {
            throw new WebDavException(
                WebDavFailureKind.Server,
                "远端附件目录列表格式无效。",
                ex);
        }

        XNamespace dav = "DAV:";
        var result = new List<WebDavEntry>();
        var requestPath = requestUri.AbsolutePath;
        var relativeBase = requestedRelativePath.Trim('/');

        foreach (var response in document.Descendants(dav + "response"))
        {
            var href = (string?)response.Element(dav + "href");
            if (string.IsNullOrWhiteSpace(href))
            {
                continue;
            }

            Uri? absolute = null;
            if (!Uri.TryCreate(href, UriKind.Absolute, out absolute)
                && !Uri.TryCreate(requestUri, href, out absolute))
            {
                continue;
            }

            if (!string.Equals(absolute.Scheme, requestUri.Scheme, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(absolute.Host, requestUri.Host, StringComparison.OrdinalIgnoreCase)
                || absolute.Port != requestUri.Port
                || !absolute.AbsolutePath.StartsWith(requestPath, StringComparison.Ordinal))
            {
                continue;
            }

            var escaped = absolute.AbsolutePath[requestPath.Length..].Trim('/');
            if (escaped.Length == 0)
            {
                continue;
            }

            var segments = escaped.Split('/');
            if (segments.Length != 1)
            {
                continue;
            }

            string name;
            try
            {
                name = Uri.UnescapeDataString(segments[0]);
            }
            catch (UriFormatException)
            {
                continue;
            }

            if (string.IsNullOrEmpty(name)
                || name is "." or ".."
                || name.Contains('/')
                || name.Contains('\\')
                || name.Contains(':'))
            {
                continue;
            }

            var isCollection = response.Descendants(dav + "collection").Any();
            long? length = null;
            var lengthText = response.Descendants(dav + "getcontentlength")
                .Select(element => element.Value)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
            if (long.TryParse(
                    lengthText,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var parsedLength))
            {
                length = parsedLength;
            }

            DateTimeOffset? lastModified = null;
            var modifiedText = response.Descendants(dav + "getlastmodified")
                .Select(element => element.Value)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
            if (DateTimeOffset.TryParse(
                    modifiedText,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out var parsedModified))
            {
                lastModified = parsedModified;
            }

            result.Add(new WebDavEntry(
                relativeBase + "/" + name,
                isCollection,
                length,
                lastModified));
        }

        return result;
    }

    private async Task<RemoteFileState> GetFileStateWithPropFindAsync(
        string relativePath,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            new HttpMethod("PROPFIND"),
            BuildChildUri(relativePath));
        request.Headers.TryAddWithoutValidation("Depth", "0");
        using var response = await SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.MultiStatus)
        {
            return RemoteFileState.Exists;
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return RemoteFileState.Missing;
        }

        if (response.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented)
        {
            return RemoteFileState.Unknown;
        }

        ThrowIfNotSuccess(response, "检查远端附件");
        return RemoteFileState.Unknown;
    }

    private static async Task<string> ReadLimitedTextAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(
            stream,
            new UTF8Encoding(false, true),
            detectEncodingFromByteOrderMarks: true,
            bufferSize: 8192,
            leaveOpen: false);
        var buffer = new char[8192];
        var text = new StringBuilder();

        try
        {
            while (true)
            {
                var read = await reader
                    .ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)
                    .ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                if (text.Length + read > MaxNoteChars)
                {
                    throw new WebDavException(WebDavFailureKind.Server, "远端便签超过 2 MB，已停止下载。");
                }

                text.Append(buffer, 0, read);
            }
        }
        catch (DecoderFallbackException ex)
        {
            throw new WebDavException(
                WebDavFailureKind.Server,
                "远端文件不是有效的 UTF-8 文本。",
                ex);
        }

        var value = text.ToString();
        return value.Length > 0 && value[0] == '\uFEFF' ? value[1..] : value;
    }

    private static void ThrowIfNotSuccess(HttpResponseMessage response, string action)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        switch (response.StatusCode)
        {
            case HttpStatusCode.Unauthorized:
                var schemes = response.Headers.WwwAuthenticate
                    .Select(value => value.Scheme)
                    .Where(value => !string.IsNullOrEmpty(value))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                var onlyUnsupported = schemes.Length > 0
                    && !schemes.Contains("Basic", StringComparer.OrdinalIgnoreCase)
                    && schemes.Any(value =>
                        value.Equals("Digest", StringComparison.OrdinalIgnoreCase)
                        || value.Equals("NTLM", StringComparison.OrdinalIgnoreCase)
                        || value.Equals("Negotiate", StringComparison.OrdinalIgnoreCase)
                        || value.Equals("Bearer", StringComparison.OrdinalIgnoreCase));
                throw new WebDavException(
                    WebDavFailureKind.Authentication,
                    onlyUnsupported
                        ? "认证失败：服务器要求 " + string.Join("/", schemes)
                            + " 认证，DeskNote 目前仅支持 Basic 认证。请改用应用密码或支持 Basic 的 WebDAV 地址。"
                        : "认证失败：请检查用户名和密码（部分服务需使用应用密码）。");
            case HttpStatusCode.Forbidden:
                throw new WebDavException(
                    WebDavFailureKind.Authorization,
                    "无权限：请检查账号和远端路径。");
            case HttpStatusCode.Conflict:
                throw new WebDavException(
                    WebDavFailureKind.Conflict,
                    "无法创建远端目录，请检查文件地址和目录权限。");
            case HttpStatusCode.PreconditionFailed:
                throw new WebDavException(
                    WebDavFailureKind.PreconditionFailed,
                    "远端便签已被其他设备修改，请重新同步。");
            case HttpStatusCode.NotFound:
                throw new WebDavException(
                    WebDavFailureKind.NotFound,
                    action + "失败：远端文件不存在。");
            default:
                throw new WebDavException(
                    WebDavFailureKind.Server,
                    action + "失败：服务器返回 " + (int)response.StatusCode + "。");
        }
    }

    private static bool IsPrivateHost(string host)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var value = host.Trim('[', ']');
        if (!IPAddress.TryParse(value, out var address))
        {
            return false;
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return bytes[0] == 10
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 169 && bytes[1] == 254);
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6
            && (address.IsIPv6LinkLocal || (bytes[0] & 0xFE) == 0xFC);
    }
}

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DeskNote;

await Run("removed reference deletes after publication", async s =>
{
    var marker = s.Attachment.ToMarker();
    s.Reply(marker); s.Reply("", 204); s.Reply(""); s.Reply("", 204);
    var result = await s.Sync("", marker);
    Check(result.Status == WebDavSyncStatus.Uploaded && result.Warning is null);
    Check(s.Methods.SequenceEqual(new[] { "GET", "PUT", "GET", "DELETE" }));
    Check(s.Paths.Last() == "/dav/" + s.Attachment.RelativePath);
    Check(s.Persisted.Contains(s.Attachment.RelativePath));
});
await Run("failed cleanup persists and retries after restart", async s =>
{
    var marker = s.Attachment.ToMarker();
    s.Reply(marker); s.Reply("", 204); s.Reply(""); s.Reply("", 503);
    Check((await s.Sync("", marker)).Warning is not null);
    s.Settings = JsonSerializer.Deserialize<WebDavSettings>(JsonSerializer.Serialize(s.Settings))!;
    s.Reply(""); s.Reply(""); s.Reply("", 404);
    Check((await s.Sync("", "")).Warning is null);
    Check(s.Settings.PendingAttachmentDeletions.Count == 0);
    Check(s.Methods.Last() == "DELETE");
});
await Run("failed note upload never deletes", async s =>
{
    var marker = s.Attachment.ToMarker();
    s.Reply(marker); s.Reply("", 412);
    Check((await s.Sync("", marker)).Status == WebDavSyncStatus.Failed);
    Check(s.Methods.SequenceEqual(new[] { "GET", "PUT" }));
    Check(s.Settings.PendingAttachmentDeletions.Contains(s.Attachment.RelativePath));
});
await Run("concurrent remote update defers cleanup", async s =>
{
    var marker = s.Attachment.ToMarker();
    s.Reply(marker); s.Reply("", 204); s.Reply(marker);
    Check((await s.Sync("", marker)).Warning is not null);
    Check(!s.Methods.Contains("DELETE"));
});
await Run("retained duplicate reference is never deleted", async s =>
{
    var marker = s.Attachment.ToMarker();
    s.Settings.QueueAttachmentDeletion(s.Attachment.RelativePath);
    await s.CacheAttachment();
    s.Reply(marker + "\n" + marker); s.Reply("", 204); s.Reply("", 200);
    Check((await s.Sync(marker, marker + "\n" + marker)).Warning is null);
    Check(!s.Methods.Contains("DELETE"));
    Check(s.Settings.PendingAttachmentDeletions.Count == 0);
});
await Run("conflict never deletes", async s =>
{
    s.Reply(s.Attachment.ToMarker());
    Check((await s.Sync("local change", "previous")).Status == WebDavSyncStatus.Conflict);
    Check(s.Methods.SequenceEqual(new[] { "GET" }));
});
await Run("cannot publish when cleanup journal cannot be saved", async s =>
{
    s.FailPersistence = true;
    s.Reply(s.Attachment.ToMarker());
    Check((await s.Sync("", s.Attachment.ToMarker())).Status == WebDavSyncStatus.Failed);
    Check(s.Methods.SequenceEqual(new[] { "GET" }));
});
await Run("case-only rename removes old case-sensitive remote path", async s =>
{
    var original = s.Attachment.ToMarker();
    var renamed = s.Attachment.WithFileName("IMAGE.png").ToMarker();
    await s.CacheAttachment();
    s.Reply(original); s.Reply("", 204); s.Reply("", 200); s.Reply(renamed); s.Reply("", 204);
    Check((await s.Sync(renamed, original)).Warning is null);
    Check(s.Methods.Last() == "DELETE");
    Check(s.Paths.Last().EndsWith("/a_image.png", StringComparison.Ordinal));
});
await Run("valid filenames with repeated dots are cleaned", async s =>
{
    s.Attachment = s.Attachment.WithFileName("image..backup.png");
    var marker = s.Attachment.ToMarker();
    s.Reply(marker); s.Reply("", 204); s.Reply(""); s.Reply("", 204);
    Check((await s.Sync("", marker)).Warning is null);
    Check(s.Methods.Last() == "DELETE");
});
await Run("unsafe pending paths are discarded without deletion", async s =>
{
    s.Settings.QueueAttachmentDeletion("../note.txt");
    s.Settings.QueueAttachmentDeletion("attachments/" + s.Attachment.Id + "/a_..\\secret");
    s.Reply("");
    Check((await s.Sync("", "")).Warning is null);
    Check(s.Settings.PendingAttachmentDeletions.Count == 0);
    Check(s.Methods.SequenceEqual(new[] { "GET" }));
});
await Run("orphaned local attachments are cleaned", async s =>
{
    s.Cleanup = true;
    var marker = s.Attachment.ToMarker();
    await s.CacheAttachment();
    var orphan = AttachmentRef.Create(
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("orphan-local"))),
        5,
        "old.png");
    var orphanPath = s.Store.GetLocalPath(orphan);
    Directory.CreateDirectory(Path.GetDirectoryName(orphanPath)!);
    await File.WriteAllTextAsync(orphanPath, "image");
    File.SetLastWriteTimeUtc(orphanPath, DateTime.UtcNow.AddHours(-1));
    s.Handler = request =>
    {
        var path = request.Url!.AbsolutePath;
        if (request.HttpMethod == "GET" && path == "/dav/note.txt")
        {
            return (marker, 200);
        }

        if (request.HttpMethod == "HEAD"
            && path == "/dav/" + s.Attachment.RelativePath)
        {
            return ("", 200);
        }

        if (request.HttpMethod == "PROPFIND" && path == "/dav/attachments/")
        {
            return (MultiStatus(), 207);
        }

        return ("Unexpected request", 500);
    };

    var result = await s.Sync(marker, marker);
    Check(result.Status == WebDavSyncStatus.UpToDate && result.Warning is null);
    Check(!File.Exists(orphanPath));
    Check(File.Exists(s.Store.GetLocalPath(s.Attachment)));
});
await Run("orphaned remote attachments and empty folders are cleaned", async s =>
{
    s.Cleanup = true;
    var marker = s.Attachment.ToMarker();
    await s.CacheAttachment();
    var orphan = AttachmentRef.Create(
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("orphan-remote"))),
        5,
        "old.png");
    var old = DateTimeOffset.UtcNow.AddHours(-1);
    var fileDeleted = false;
    var directoryDeleted = false;
    s.Handler = request =>
    {
        var path = request.Url!.AbsolutePath;
        if (request.HttpMethod == "GET" && path == "/dav/note.txt")
        {
            return (marker, 200);
        }

        if (request.HttpMethod == "HEAD"
            && path == "/dav/" + s.Attachment.RelativePath)
        {
            return ("", 200);
        }

        if (request.HttpMethod == "PROPFIND" && path == "/dav/attachments/")
        {
            return (MultiStatus(
                DavEntry("/dav/attachments/" + s.Attachment.Id + "/", true, old),
                DavEntry("/dav/attachments/" + orphan.Id + "/", true, old)), 207);
        }

        if (request.HttpMethod == "PROPFIND"
            && path == "/dav/attachments/" + orphan.Id + "/")
        {
            return (fileDeleted
                ? MultiStatus()
                : MultiStatus(DavEntry("/dav/" + orphan.RelativePath, false, old)), 207);
        }

        if (request.HttpMethod == "DELETE"
            && path == "/dav/" + orphan.RelativePath)
        {
            fileDeleted = true;
            return ("", 204);
        }

        if (request.HttpMethod == "DELETE"
            && path == "/dav/attachments/" + orphan.Id + "/")
        {
            directoryDeleted = true;
            return ("", 204);
        }

        return ("Unexpected request", 500);
    };

    var result = await s.Sync(marker, marker);
    Check(result.Status == WebDavSyncStatus.UpToDate && result.Warning is null);
    Check(fileDeleted && directoryDeleted);
    Check(s.Methods.Count(method => method == "DELETE") == 2);
});
await Run("recent remote orphan is retained", async s =>
{
    s.Cleanup = true;
    var marker = s.Attachment.ToMarker();
    await s.CacheAttachment();
    var orphan = AttachmentRef.Create(
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("young-remote"))),
        5,
        "new.png");
    var now = DateTimeOffset.UtcNow;
    s.Handler = request =>
    {
        var path = request.Url!.AbsolutePath;
        if (request.HttpMethod == "GET" && path == "/dav/note.txt")
        {
            return (marker, 200);
        }

        if (request.HttpMethod == "HEAD"
            && path == "/dav/" + s.Attachment.RelativePath)
        {
            return ("", 200);
        }

        if (request.HttpMethod == "PROPFIND" && path == "/dav/attachments/")
        {
            return (MultiStatus(
                DavEntry("/dav/attachments/" + s.Attachment.Id + "/", true, now),
                DavEntry("/dav/attachments/" + orphan.Id + "/", true, now)), 207);
        }

        if (request.HttpMethod == "PROPFIND"
            && path == "/dav/attachments/" + orphan.Id + "/")
        {
            return (MultiStatus(
                DavEntry("/dav/" + orphan.RelativePath, false, now)), 207);
        }

        return ("Unexpected request", 500);
    };

    var result = await s.Sync(marker, marker);
    Check(result.Status == WebDavSyncStatus.UpToDate && result.Warning is null);
    Check(!s.Methods.Contains("DELETE"));
});
await Run("cleanup pauses when the remote note changes", async s =>
{
    s.Cleanup = true;
    var marker = s.Attachment.ToMarker();
    await s.CacheAttachment();
    var orphan = AttachmentRef.Create(
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("changed-remote"))),
        5,
        "old.png");
    var old = DateTimeOffset.UtcNow.AddHours(-1);
    var noteReads = 0;
    s.Handler = request =>
    {
        var path = request.Url!.AbsolutePath;
        if (request.HttpMethod == "GET" && path == "/dav/note.txt")
        {
            noteReads++;
            return (noteReads == 1 ? marker : "", 200);
        }

        if (request.HttpMethod == "HEAD"
            && path == "/dav/" + s.Attachment.RelativePath)
        {
            return ("", 200);
        }

        if (request.HttpMethod == "PROPFIND" && path == "/dav/attachments/")
        {
            return (MultiStatus(
                DavEntry("/dav/attachments/" + s.Attachment.Id + "/", true, old),
                DavEntry("/dav/attachments/" + orphan.Id + "/", true, old)), 207);
        }

        return ("Unexpected request", 500);
    };

    var result = await s.Sync(marker, marker);
    Check(result.Status == WebDavSyncStatus.UpToDate && result.Warning is null);
    Check(!s.Methods.Contains("DELETE"));
});
await Run("unknown remote content blocks folder cleanup", async s =>
{
    s.Cleanup = true;
    var marker = s.Attachment.ToMarker();
    await s.CacheAttachment();
    var orphan = AttachmentRef.Create(
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("unknown-remote"))),
        5,
        "old.png");
    var old = DateTimeOffset.UtcNow.AddHours(-1);
    s.Handler = request =>
    {
        var path = request.Url!.AbsolutePath;
        if (request.HttpMethod == "GET" && path == "/dav/note.txt")
        {
            return (marker, 200);
        }

        if (request.HttpMethod == "HEAD"
            && path == "/dav/" + s.Attachment.RelativePath)
        {
            return ("", 200);
        }

        if (request.HttpMethod == "PROPFIND" && path == "/dav/attachments/")
        {
            return (MultiStatus(
                DavEntry("/dav/attachments/" + s.Attachment.Id + "/", true, old),
                DavEntry("/dav/attachments/" + orphan.Id + "/", true, old)), 207);
        }

        if (request.HttpMethod == "PROPFIND"
            && path == "/dav/attachments/" + orphan.Id + "/")
        {
            return (MultiStatus(
                DavEntry("/dav/attachments/" + orphan.Id + "/notes.txt", false, old)), 207);
        }

        return ("Unexpected request", 500);
    };

    var result = await s.Sync(marker, marker);
    Check(result.Status == WebDavSyncStatus.UpToDate && result.Warning is null);
    Check(!s.Methods.Contains("DELETE"));
});
Console.WriteLine("PASS: 15 desktop sync regression checks");

static void Check(bool condition) { if (!condition) throw new Exception("Assertion failed"); }
static string DavEntry(string href, bool isCollection, DateTimeOffset? modified)
{
    var escapedHref = System.Security.SecurityElement.Escape(href) ?? "";
    var resourceType = isCollection
        ? "<d:resourcetype><d:collection/></d:resourcetype>"
        : "<d:resourcetype/>";
    var modifiedXml = modified is { } value
        ? "<d:getlastmodified>"
            + value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            + "</d:getlastmodified>"
        : "";
    return "<d:response><d:href>" + escapedHref + "</d:href><d:propstat><d:prop>"
        + resourceType + modifiedXml
        + "</d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response>";
}
static string MultiStatus(params string[] entries) =>
    "<?xml version=\"1.0\" encoding=\"utf-8\"?><d:multistatus xmlns:d=\"DAV:\">"
    + string.Concat(entries)
    + "</d:multistatus>";
static async Task Run(string name, Func<Scenario, Task> test)
{
    await using var scenario = new Scenario();
    await test(scenario);
    Console.WriteLine("PASS: " + name);
}

sealed class Scenario : IAsyncDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Task _server;
    private readonly System.Collections.Concurrent.ConcurrentQueue<(string Text, int Code)> _responses = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "DeskNote-SyncTests-" + Guid.NewGuid());
    private readonly AttachmentStore _store;
    public readonly List<string> Methods = [], Paths = [];
    public bool Cleanup;
    public Func<HttpListenerRequest, (string Text, int Code)>? Handler;
    public AttachmentRef Attachment = AttachmentRef.Create(
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("image"))), 5, "image.png");
    public WebDavSettings Settings;
    public string Persisted = "";
    public bool FailPersistence;

    public Scenario()
    {
        var portProbe = new TcpListener(IPAddress.Loopback, 0);
        portProbe.Start(); var port = ((IPEndPoint)portProbe.LocalEndpoint).Port; portProbe.Stop();
        var origin = "http://127.0.0.1:" + port + "/";
        Settings = new WebDavSettings { Enabled = true, Url = origin + "dav/note.txt" };
        _store = new AttachmentStore(_root);
        _listener.Prefixes.Add(origin); _listener.Start();
        _server = Serve();
    }
    public void Reply(string text, int code = 200) => _responses.Enqueue((text, code));
    public AttachmentStore Store => _store;
    public async Task CacheAttachment()
    {
        var file = _store.GetLocalPath(Attachment);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "image");
    }
    public Task<WebDavSyncResult> Sync(string local, string previous)
    {
        Settings.LastSyncedHash = Hash(previous);
        Settings.LastSyncIdentity = Hash(Settings.Url + "\n" + Settings.UserName + "\n" + Settings.PasswordProtected);
        return new WebDavSyncService(Settings, _store, () =>
        {
            if (FailPersistence) throw new IOException("Disk full");
            Persisted = string.Join("\n", Settings.PendingAttachmentDeletions);
        }, automaticAttachmentCleanup: Cleanup)
            .SyncAsync(local, _ => ConflictResolution.Cancel, CancellationToken.None);
    }
    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    private async Task Serve()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException) { return; }
            Methods.Add(context.Request.HttpMethod); Paths.Add(context.Request.Url!.AbsolutePath);
            using var requestBody = new StreamReader(context.Request.InputStream);
            await requestBody.ReadToEndAsync();
            var reply = Handler is not null
                ? Handler(context.Request)
                : _responses.TryDequeue(out var next)
                    ? next
                    : ("Unexpected request", 500);
            context.Response.StatusCode = reply.Item2;
            context.Response.Headers["ETag"] = "\"test\"";
            var bytes = Encoding.UTF8.GetBytes(reply.Item1);
            context.Response.ContentLength64 = bytes.Length;
            if (context.Request.HttpMethod != "HEAD" && reply.Item2 != 204)
                await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    }
    public async ValueTask DisposeAsync()
    {
        _listener.Stop(); _listener.Close(); await _server;
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}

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
Console.WriteLine("PASS: 10 desktop sync regression checks");

static void Check(bool condition) { if (!condition) throw new Exception("Assertion failed"); }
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
        }).SyncAsync(local, _ => ConflictResolution.Cancel, CancellationToken.None);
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
            var reply = _responses.TryDequeue(out var next) ? next : ("Unexpected request", 500);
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

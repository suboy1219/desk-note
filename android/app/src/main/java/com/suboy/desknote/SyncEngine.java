package com.suboy.desknote;

import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.*;
import java.util.concurrent.TimeUnit;
import okhttp3.*;

final class SyncEngine {
    enum Action { SAME, UPLOAD, DOWNLOAD, CONFLICT }
    static final class Config {
        final URI uri; final String user, password;
        Config(String url, String user, String password) throws Exception {
            uri = normalize(url); this.user = user; this.password = password;
        }
    }
    static final class Result {
        final Action action; final String text, remoteText, remoteFingerprint; String warning;
        Result(Action action, String text, Remote remote) throws Exception {
            this.action = action; this.text = text; remoteText = remote == null ? "" : remote.text;
            remoteFingerprint = fingerprint(remote);
        }
    }
    private static final class Remote {
        final String text, etag;
        Remote(String text, String etag) { this.text = NoteData.canonical(text); this.etag = etag; }
    }
    private final Config config; private final File files;
    SyncEngine(Config config, File files) { this.config = config; this.files = files; }

    static URI normalize(String value) throws Exception {
        URI uri = new URI(value.trim()); String scheme = uri.getScheme();
        if (!("https".equalsIgnoreCase(scheme) || "http".equalsIgnoreCase(scheme)) || uri.getHost() == null)
            throw new IOException("请填写完整的 HTTPS WebDAV 文件地址");
        if (uri.getUserInfo() != null || uri.getFragment() != null) throw new IOException("地址不能包含账号密码或 # 片段");
        if ("http".equalsIgnoreCase(scheme) && !privateHost(uri.getHost())) throw new IOException("公网地址必须使用 HTTPS");
        String path = uri.getPath();
        if (path == null || path.isEmpty() || path.endsWith("/")) path = (path == null ? "/" : path.isEmpty() ? "/" : path) + "note.txt";
        return new URI(scheme.toLowerCase(Locale.ROOT), null, uri.getHost(), uri.getPort(), path, uri.getQuery(), null);
    }
    static boolean privateHost(String host) {
        String h = host.toLowerCase(Locale.ROOT);
        if (h.equals("localhost") || h.equals("[::1]") || h.equals("::1")) return true;
        if (h.matches("[0-9]+\\.[0-9]+\\.[0-9]+\\.[0-9]+")) {
            String[] p = h.split("\\."); int[] n = new int[4];
            try { for (int i = 0; i < 4; i++) { n[i] = Integer.parseInt(p[i]); if (n[i] > 255) return false; } }
            catch (NumberFormatException e) { return false; }
            return n[0] == 10 || n[0] == 127 || (n[0] == 192 && n[1] == 168) || (n[0] == 172 && n[1] >= 16 && n[1] <= 31) || (n[0] == 169 && n[1] == 254);
        }
        return h.startsWith("[fc") || h.startsWith("[fd") || h.startsWith("[fe80:");
    }
    static Action decide(String local, String remote, String baseHash) throws Exception {
        if (remote == null) return local.isEmpty() ? Action.SAME : Action.UPLOAD;
        if (local.equals(remote)) return Action.SAME;
        if (baseHash.isEmpty()) return local.isEmpty() ? Action.DOWNLOAD : remote.isEmpty() ? Action.UPLOAD : Action.CONFLICT;
        boolean localChanged = !NoteData.hash(local).equals(baseHash), remoteChanged = !NoteData.hash(remote).equals(baseHash);
        return !localChanged ? Action.DOWNLOAD : !remoteChanged ? Action.UPLOAD : Action.CONFLICT;
    }
    Result sync(String local, String baseHash, Action choice, String expectedRemote) throws Exception {
        local = NoteData.canonical(local);
        if (NoteData.utf8(local).length > NoteData.MAX_NOTE_BYTES) throw new IOException("便签超过 2 MB，未同步");
        Remote remote = downloadNote();
        Action action = decide(local, remote == null ? null : remote.text, baseHash);
        if (choice != null) {
            if (!fingerprint(remote).equals(expectedRemote)) return new Result(Action.CONFLICT, local, remote);
            action = choice;
        }
        if (action == Action.CONFLICT) return new Result(action, local, remote);
        String selected = action == Action.DOWNLOAD && remote != null ? remote.text : local;
        ensureAttachments(selected, action != Action.DOWNLOAD);
        File journal = new File(files, ".pending-deletions-" + NoteData.hash(config.uri + "\n" + config.user));
        Set<String> pending = loadDeletions(journal);
        if (action == Action.UPLOAD) {
            // Persist before publishing: a crash or failed DELETE must not lose cleanup work.
            if (remote != null) {
                Set<String> retained = attachmentPaths(selected);
                for (String path : attachmentPaths(remote.text)) if (!retained.contains(path)) pending.add(path);
                saveDeletions(journal, pending);
            }
            uploadNote(selected, remote);
        }
        Result result = new Result(action, selected, remote);
        try { cleanupAttachments(selected, journal, pending); }
        catch (Exception e) { result.warning = "便签已同步，云端附件清理未完成，下次同步重试：" + e.getMessage(); }
        return result;
    }
    private static Set<String> attachmentPaths(String text) {
        Set<String> paths = new LinkedHashSet<>();
        for (NoteData.Attachment attachment : NoteData.attachments(text)) paths.add(attachment.relativePath());
        return paths;
    }
    private static boolean safeDeletionPath(String path) {
        String[] parts = path.split("/", -1);
        return parts.length == 3 && parts[0].equals("attachments") && parts[1].matches("[0-9a-f]{64}")
            && parts[2].startsWith("a_") && parts[2].substring(2).equals(NoteData.safeName(parts[2].substring(2)));
    }
    private static Set<String> loadDeletions(File journal) throws IOException {
        Set<String> pending = new LinkedHashSet<>();
        if (journal.exists()) {
            for (String path : Files.readAllLines(journal.toPath(), StandardCharsets.UTF_8))
                if (safeDeletionPath(path)) pending.add(path);
        }
        return pending;
    }
    private static void saveDeletions(File journal, Set<String> pending) throws IOException {
        if (pending.isEmpty()) { Files.deleteIfExists(journal.toPath()); return; }
        NoteData.writeAtomic(journal, NoteData.utf8(String.join("\n", pending)));
    }
    private void cleanupAttachments(String selected, File journal, Set<String> pending) throws Exception {
        pending.removeAll(attachmentPaths(selected));
        saveDeletions(journal, pending);
        for (String path : new ArrayList<>(pending)) {
            // Recheck the note before each deletion, including retries from a previous process.
            Remote current = downloadNote();
            if (current == null || !current.text.equals(selected))
                throw new IOException("远端便签已变化，请再次同步");
            Connection c = connect(child(path), "DELETE");
            try { if (c.getResponseCode() != 404) requireSuccess(c); }
            finally { c.disconnect(); }
            pending.remove(path);
            saveDeletions(journal, pending);
        }
    }
    void test() throws Exception { downloadNote(); }
    private static String fingerprint(Remote remote) throws Exception { return remote == null ? "missing" : NoteData.hash(remote.text); }
    private static final OkHttpClient HTTP = new OkHttpClient.Builder()
        .connectTimeout(15, TimeUnit.SECONDS).readTimeout(25, TimeUnit.SECONDS)
        .callTimeout(120, TimeUnit.SECONDS).followRedirects(false).followSslRedirects(false).build();
    private static final class Connection {
        final Request.Builder request; final String method; Response response; RequestBody body;
        Connection(URI uri, String method) { request = new Request.Builder().url(uri.toString()); this.method = method; }
        void setRequestProperty(String key, String value) { request.header(key, value); }
        int getResponseCode() throws IOException { execute(); return response.code(); }
        String getHeaderField(String key) throws IOException { execute(); return response.header(key); }
        InputStream getInputStream() throws IOException { execute(); return response.body().byteStream(); }
        void execute() throws IOException { if (response == null) response = HTTP.newCall(request.method(method, body).build()).execute(); }
        void disconnect() { if (response != null) response.close(); }
    }
    private Connection connect(URI uri, String method) throws Exception {
        Connection c = new Connection(uri, method);
        c.setRequestProperty("User-Agent", "DeskNote-Android/" + BuildConfig.VERSION_NAME);
        c.setRequestProperty("Accept-Encoding", "identity");
        if (!config.user.isEmpty() || !config.password.isEmpty())
            c.setRequestProperty("Authorization", "Basic " + Base64.getEncoder().encodeToString(NoteData.utf8(config.user + ":" + config.password)));
        return c;
    }
    private void requireSuccess(Connection c) throws IOException {
        int code = c.getResponseCode(); if (code >= 200 && code < 300) return;
        if (code == 401 || code == 403) throw new IOException("认证失败或没有访问权限（" + code + "）");
        if (code == 409 || code == 412) throw new IOException("远端已变化，请重新同步，未覆盖远端");
        if (code >= 300 && code < 400) throw new IOException("服务器重定向，请使用最终的 WebDAV 文件地址");
        throw new IOException("WebDAV 请求失败（HTTP " + code + "）");
    }
    private Remote downloadNote() throws Exception {
        Connection c = connect(config.uri, "GET");
        try {
            if (c.getResponseCode() == 404) return null; requireSuccess(c);
            try (InputStream stream = c.getInputStream()) {
                String text = NoteData.decodeUtf8(NoteData.readLimited(stream, NoteData.MAX_NOTE_BYTES));
                if (text.startsWith("\uFEFF")) text = text.substring(1);
                return new Remote(text, c.getHeaderField("ETag"));
            }
        } finally { c.disconnect(); }
    }
    private URI child(String path) throws Exception {
        String base = config.uri.getPath(); base = base.substring(0, base.lastIndexOf('/') + 1);
        return new URI(config.uri.getScheme(), null, config.uri.getHost(), config.uri.getPort(), base + path, config.uri.getQuery(), null);
    }
    private void ensureParents(URI uri) throws Exception {
        String[] parts = uri.getPath().split("/"); String path = "/";
        for (int i = 1; i < parts.length - 1; i++) {
            path += parts[i] + "/";
            URI dir = new URI(uri.getScheme(), null, uri.getHost(), uri.getPort(), path, uri.getQuery(), null);
            Connection c = connect(dir, "MKCOL");
            try { int code = c.getResponseCode(); if (code != 405) requireSuccess(c); }
            finally { c.disconnect(); }
        }
    }
    private boolean exists(URI uri) throws Exception {
        Connection c = connect(uri, "HEAD");
        try {
            int code = c.getResponseCode(); if (code == 404) return false;
            if (code == 405 || code == 501) {
                c.disconnect(); c = connect(uri, "GET");
                if (c.getResponseCode() == 404) return false;
            }
            requireSuccess(c); return true;
        } finally { c.disconnect(); }
    }
    private void uploadNote(String text, Remote remote) throws Exception {
        if (remote != null && (remote.etag == null || remote.etag.startsWith("W/")))
            throw new IOException("服务器未提供强 ETag，无法安全覆盖便签，请启用服务器 ETag 支持");
        put(config.uri, NoteData.utf8(text.replace("\n", "\r\n")), null, remote == null ? "*" : null, remote == null ? null : remote.etag);
    }
    private void put(URI uri, byte[] data, File file, String ifNoneMatch, String ifMatch) throws Exception {
        for (int attempt = 0; attempt < 2; attempt++) {
            Connection c = connect(uri, "PUT");
            try {
                if (ifNoneMatch != null) c.setRequestProperty("If-None-Match", ifNoneMatch);
                if (ifMatch != null) c.setRequestProperty("If-Match", ifMatch);
                MediaType type = MediaType.parse(file == null ? "text/plain; charset=utf-8" : "application/octet-stream");
                c.body = file == null ? RequestBody.create(type, data) : RequestBody.create(type, file);
                int code = c.getResponseCode();
                if (attempt == 0 && (code == 404 || code == 409)) { ensureParents(uri); continue; }
                requireSuccess(c); return;
            } finally { c.disconnect(); }
        }
    }
    private void ensureAttachments(String text, boolean uploadMissing) throws Exception {
        Set<String> handled = new HashSet<>();
        for (NoteData.Attachment attachment : NoteData.attachments(text)) {
            if (!handled.add(attachment.relativePath())) continue;
            boolean local = attachment.verified(files); URI uri = child(attachment.relativePath());
            if (!local) {
                downloadFile(attachment, uri);
            } else if (uploadMissing && !exists(uri)) {
                try { put(uri, null, attachment.localFile(files), "*", null); }
                catch (IOException e) { if (!exists(uri)) throw e; }
            }
        }
    }
    void downloadFile(NoteData.Attachment attachment) throws Exception { downloadFile(attachment, child(attachment.relativePath())); }
    private void downloadFile(NoteData.Attachment a, URI uri) throws Exception {
        Connection c = connect(uri, "GET"); File temp = null;
        try {
            requireSuccess(c); File destination = a.localFile(files); File parent = destination.getParentFile();
            if (!parent.isDirectory() && !parent.mkdirs()) throw new IOException("无法创建附件目录");
            temp = File.createTempFile("download-", ".tmp", parent);
            long total;
            try (InputStream input = c.getInputStream(); OutputStream output = new FileOutputStream(temp)) { total = NoteData.copy(input, output, a.size); }
            if (total != a.size || !NoteData.fileHash(temp).equals(a.id)) throw new IOException("附件校验失败，未保存");
            Files.move(temp.toPath(), destination.toPath(), java.nio.file.StandardCopyOption.REPLACE_EXISTING, java.nio.file.StandardCopyOption.ATOMIC_MOVE);
        } finally { c.disconnect(); if (temp != null) temp.delete(); }
    }
}

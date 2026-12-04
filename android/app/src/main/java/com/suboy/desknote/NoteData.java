package com.suboy.desknote;

import java.io.*;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.security.MessageDigest;
import java.util.*;
import java.util.regex.*;

final class NoteData {
    static final int MAX_NOTE_BYTES = 2 * 1024 * 1024;
    static final long MAX_FILE_BYTES = 100L * 1024 * 1024;
    static final Pattern MARKER = Pattern.compile("(?m)^\\s*(\\[\\[desknote-attachment-v1\\|([0-9a-f]{64})\\|([0-9]+)\\|([A-Za-z0-9_-]*)\\]\\])\\s*$");

    static String canonical(String text) { return text.replace("\r\n", "\n").replace('\r', '\n'); }
    static byte[] utf8(String text) { return text.getBytes(StandardCharsets.UTF_8); }
    static String decodeUtf8(byte[] bytes) throws IOException {
        try { return StandardCharsets.UTF_8.newDecoder().decode(java.nio.ByteBuffer.wrap(bytes)).toString(); }
        catch (java.nio.charset.CharacterCodingException e) { throw new IOException("便签不是有效的 UTF-8 文本，未替换本地内容", e); }
    }
    static String hash(String text) throws Exception { return hex(MessageDigest.getInstance("SHA-256").digest(utf8(canonical(text)))); }
    static String hex(byte[] bytes) {
        StringBuilder out = new StringBuilder();
        for (byte b : bytes) out.append(String.format(Locale.ROOT, "%02x", b & 255));
        return out.toString();
    }
    static byte[] readLimited(InputStream input, long limit) throws IOException {
        ByteArrayOutputStream output = new ByteArrayOutputStream();
        copy(input, output, limit); return output.toByteArray();
    }
    static long copy(InputStream input, OutputStream output, long limit) throws IOException {
        byte[] buffer = new byte[32768]; long total = 0; int read;
        while ((read = input.read(buffer)) != -1) {
            total += read;
            if (total > limit) throw new IOException("文件超过允许的大小");
            output.write(buffer, 0, read);
        }
        return total;
    }
    static void writeAtomic(File file, byte[] bytes) throws IOException {
        File parent = file.getParentFile();
        if (parent == null || (!parent.isDirectory() && !parent.mkdirs())) throw new IOException("无法创建保存目录");
        File temp = File.createTempFile("save-", ".tmp", parent);
        try {
            try (FileOutputStream stream = new FileOutputStream(temp)) { stream.write(bytes); stream.getFD().sync(); }
            Files.move(temp.toPath(), file.toPath(), java.nio.file.StandardCopyOption.REPLACE_EXISTING,
                java.nio.file.StandardCopyOption.ATOMIC_MOVE);
        } finally { temp.delete(); }
    }
    static String fileHash(File file) throws Exception {
        MessageDigest digest = MessageDigest.getInstance("SHA-256");
        try (InputStream stream = new FileInputStream(file)) {
            byte[] buffer = new byte[32768]; int read;
            while ((read = stream.read(buffer)) != -1) digest.update(buffer, 0, read);
        }
        return hex(digest.digest());
    }
    static String safeName(String value) {
        String name = value.replaceAll("[\\\\/:*?\"<>|\\p{Cntrl}\\uFFFC\\uFFFD]", "_").trim().replaceAll("[. ]+$", "");
        if (name.isEmpty()) name = "附件";
        if (name.length() > 80) {
            int dot = name.lastIndexOf('.');
            String suffix = dot > 0 ? name.substring(dot) : "";
            if (suffix.length() > 24) suffix = suffix.substring(0, 24);
            name = name.substring(0, 80 - suffix.length()) + suffix;
        }
        return name;
    }
    static List<Attachment> attachments(String text) {
        List<Attachment> out = new ArrayList<>(); Matcher matcher = MARKER.matcher(canonical(text));
        while (matcher.find()) {
            try {
                long size = Long.parseLong(matcher.group(3));
                if (size > MAX_FILE_BYTES) continue;
                String name = new String(Base64.getUrlDecoder().decode(matcher.group(4)), StandardCharsets.UTF_8);
                out.add(new Attachment(matcher.group(2), size, safeName(name), matcher.start(1), matcher.end(1)));
            } catch (IllegalArgumentException ignored) { }
        }
        return out;
    }
    static final class Attachment {
        final String id, name; final long size; final int start, end;
        Attachment(String id, long size, String name, int start, int end) {
            this.id = id; this.size = size; this.name = safeName(name); this.start = start; this.end = end;
        }
        String marker() { return "[[desknote-attachment-v1|" + id + "|" + size + "|" + Base64.getUrlEncoder().withoutPadding().encodeToString(utf8(name)) + "]]"; }
        String relativePath() { return "attachments/" + id + "/a_" + name; }
        File localFile(File root) { return new File(new File(root, id), "a_" + name); }
        boolean verified(File root) throws Exception {
            File file = localFile(root); return file.isFile() && file.length() == size && fileHash(file).equals(id);
        }
    }
}

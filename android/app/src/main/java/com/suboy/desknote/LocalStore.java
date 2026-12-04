package com.suboy.desknote;

import android.content.*;
import android.security.keystore.*;
import android.util.AtomicFile;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.util.Base64;
import javax.crypto.*;
import javax.crypto.spec.GCMParameterSpec;

final class LocalStore {
    final SharedPreferences prefs; final File attachments; private final AtomicFile note;
    LocalStore(Context context) {
        prefs = context.getSharedPreferences("settings", Context.MODE_PRIVATE);
        attachments = new File(context.getFilesDir(), "attachments");
        note = new AtomicFile(new File(context.getFilesDir(), "note.txt"));
    }
    String load() throws IOException {
        if (!note.getBaseFile().exists() && !new File(note.getBaseFile().getPath() + ".bak").exists()) return "";
        try (InputStream stream = note.openRead()) { return NoteData.canonical(NoteData.decodeUtf8(NoteData.readLimited(stream, NoteData.MAX_NOTE_BYTES))); }
    }
    void save(String text) throws IOException {
        byte[] bytes = NoteData.utf8(text);
        if (bytes.length > NoteData.MAX_NOTE_BYTES) throw new IOException("便签超过 2 MB，请减少内容后保存");
        FileOutputStream output = null;
        try { output = note.startWrite(); output.write(bytes); note.finishWrite(output); }
        catch (IOException e) { note.failWrite(output); throw e; }
    }
    SyncEngine.Config config() throws Exception {
        return new SyncEngine.Config(prefs.getString("url", ""), prefs.getString("user", ""), password());
    }
    boolean enabled() { return prefs.getBoolean("enabled", false); }
    boolean autoSync() { return prefs.getBoolean("auto", true); }
    String password() throws Exception {
        String value = prefs.getString("secret", ""); if (value.isEmpty()) return "";
        String[] parts = value.split(":", -1);
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE, key(), new GCMParameterSpec(128, Base64.getDecoder().decode(parts[0])));
        return new String(cipher.doFinal(Base64.getDecoder().decode(parts[1])), StandardCharsets.UTF_8);
    }
    void configure(boolean enabled, boolean auto, String url, String user, String password) throws Exception {
        String secret = "";
        if (!password.isEmpty()) {
            Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding"); cipher.init(Cipher.ENCRYPT_MODE, key());
            secret = Base64.getEncoder().encodeToString(cipher.getIV()) + ":" + Base64.getEncoder().encodeToString(cipher.doFinal(NoteData.utf8(password)));
        }
        String previousPassword;
        try { previousPassword = password(); } catch (Exception ignored) { previousPassword = null; }
        boolean changed = !url.equals(prefs.getString("url", "")) || !user.equals(prefs.getString("user", "")) || !password.equals(previousPassword);
        SharedPreferences.Editor editor = prefs.edit().putBoolean("enabled", enabled).putBoolean("auto", auto)
            .putString("url", url).putString("user", user).putString("secret", secret);
        if (changed) editor.remove("baseHash");
        if (!editor.commit()) throw new IOException("无法保存云同步设置");
    }
    private SecretKey key() throws Exception {
        KeyStore store = KeyStore.getInstance("AndroidKeyStore"); store.load(null);
        if (store.containsAlias("DeskNote.WebDav")) return (SecretKey)store.getKey("DeskNote.WebDav", null);
        KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        generator.init(new KeyGenParameterSpec.Builder("DeskNote.WebDav", KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).setKeySize(256).build());
        return generator.generateKey();
    }
}

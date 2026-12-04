package com.suboy.desknote;

import org.junit.*;
import org.junit.rules.TemporaryFolder;
import static org.junit.Assert.*;
import java.io.*;
import java.nio.file.Files;
import java.util.*;
import okhttp3.mockwebserver.*;
import okio.Buffer;

public class SyncEngineTest {
    @Rule public TemporaryFolder temp = new TemporaryFolder();
    private MockWebServer server; private SyncEngine engine;
    @Before public void setup() throws Exception {
        server = new MockWebServer(); server.start();
        engine = new SyncEngine(new SyncEngine.Config(server.url("/dav/DeskNote/note.txt").toString(), "user", "secret"), temp.getRoot());
    }
    @After public void teardown() throws Exception { server.shutdown(); }
    @Test public void markersInteroperateAndKeepUnicodeNames() throws Exception {
        byte[] bytes = NoteData.utf8("图片内容");
        String id = NoteData.hex(java.security.MessageDigest.getInstance("SHA-256").digest(bytes));
        NoteData.Attachment a = new NoteData.Attachment(id, bytes.length, "旅行 照片.png",0,0);
        String text = "便签\r\n" + a.marker() + "\r\n下一条";
        NoteData.Attachment parsed = NoteData.attachments(text).get(0);
        assertEquals(a.name,parsed.name); assertEquals("attachments/"+id+"/a_旅行 照片.png", parsed.relativePath());
        assertEquals(a.marker(), NoteData.canonical(text).substring(parsed.start,parsed.end));
        assertEquals(NoteData.hash("a\nb"),NoteData.hash("a\r\nb"));
        assertEquals(".._.._x.txt",NoteData.safeName("../../x.txt"));
    }
    @Test public void syncDecisionCoversFirstSyncAndBothSidesChanging() throws Exception {
        assertEquals(SyncEngine.Action.DOWNLOAD,SyncEngine.decide("", "远端", ""));
        assertEquals(SyncEngine.Action.UPLOAD,SyncEngine.decide("本地", null, ""));
        assertEquals(SyncEngine.Action.CONFLICT,SyncEngine.decide("本地", "远端", ""));
        assertEquals(SyncEngine.Action.DOWNLOAD,SyncEngine.decide("原文", "远端", NoteData.hash("原文")));
        assertEquals(SyncEngine.Action.UPLOAD,SyncEngine.decide("本地", "原文", NoteData.hash("原文")));
        assertEquals(SyncEngine.Action.CONFLICT,SyncEngine.decide("本地", "远端",NoteData.hash("原文")));
        assertEquals(SyncEngine.Action.SAME,SyncEngine.decide("相同","相同",""));
    }
    @Test public void rejectsPublicCleartextAndCredentialsInUrl() throws Exception {
        assertEquals("https://example.com/dav/note.txt",SyncEngine.normalize("https://example.com/dav/").toString());
        for (String value : new String[]{"http://example.com/note.txt","https://user:pass@example.com/note.txt","https://example.com/#x","file:///note.txt"}) {
            try { SyncEngine.normalize(value); fail(value); } catch (IOException expected) { }
        }
        assertFalse(SyncEngine.privateHost("192.168.999.1")); assertTrue(SyncEngine.privateHost("192.168.1.2"));
    }
    @Test public void createsMissingNoteWithAtomicPrecondition() throws Exception {
        server.enqueue(new MockResponse().setResponseCode(404)); server.enqueue(new MockResponse().setResponseCode(201));
        assertEquals(SyncEngine.Action.UPLOAD,engine.sync("你好\n手机","",null,null).action);
        assertEquals("GET",server.takeRequest().getMethod()); RecordedRequest put = server.takeRequest();
        assertEquals("*",put.getHeader("If-None-Match")); assertEquals("你好\r\n手机",put.getBody().readUtf8());
        assertNotNull(put.getHeader("Authorization"));
    }
    @Test public void conflictDoesNotWriteAndChoiceRechecksRemote() throws Exception {
        server.enqueue(new MockResponse().setBody("远端").setHeader("ETag","\"one\""));
        SyncEngine.Result conflict = engine.sync("本地","",null,null);
        assertEquals(SyncEngine.Action.CONFLICT,conflict.action); assertEquals(1,server.getRequestCount());
        server.enqueue(new MockResponse().setBody("远端又变了").setHeader("ETag","\"two\""));
        assertEquals(SyncEngine.Action.CONFLICT,engine.sync("本地","",SyncEngine.Action.UPLOAD,conflict.remoteFingerprint).action);
        assertEquals(2,server.getRequestCount());
    }
    @Test public void updateHonorsEtagAndPreconditionFailure() throws Exception {
        server.enqueue(new MockResponse().setBody("旧内容").setHeader("ETag","\"old\""));
        server.enqueue(new MockResponse().setResponseCode(412));
        try { engine.sync("新内容",NoteData.hash("旧内容"),null,null); fail(); }
        catch (IOException expected) { assertTrue(expected.getMessage().contains("未覆盖")); }
        server.takeRequest(); assertEquals("\"old\"",server.takeRequest().getHeader("If-Match"));
    }
    @Test public void doesNotFollowRedirectOrLeakCredentials() throws Exception {
        server.enqueue(new MockResponse().setResponseCode(302).setHeader("Location","http://example.com/"));
        try { engine.test(); fail(); } catch (IOException expected) { assertTrue(expected.getMessage().contains("重定向")); }
        assertEquals(1,server.getRequestCount());
    }
    @Test public void downloadsAndVerifiesDesktopAttachment() throws Exception {
        byte[] content = NoteData.utf8("附件内容"); String hash=NoteData.hex(java.security.MessageDigest.getInstance("SHA-256").digest(content));
        NoteData.Attachment a = new NoteData.Attachment(hash,content.length,"资料.txt",0,0);
        server.enqueue(new MockResponse().setBody(a.marker()).setHeader("ETag","\"note\""));
        server.enqueue(new MockResponse().setBody(new Buffer().write(content)));
        assertEquals(SyncEngine.Action.DOWNLOAD,engine.sync("","",null,null).action);
        assertTrue(a.verified(temp.getRoot()));
        server.takeRequest(); assertTrue(server.takeRequest().getPath().contains("a_%E8%B5%84%E6%96%99.txt"));
    }
    @Test public void corruptAttachmentNeverReplacesLocalFile() throws Exception {
        NoteData.Attachment a = new NoteData.Attachment(new String(new char[64]).replace('\0','a'),3,"x.txt",0,0);
        server.enqueue(new MockResponse().setBody(a.marker())); server.enqueue(new MockResponse().setBody("bad"));
        try { engine.sync("","",null,null); fail(); } catch (IOException expected) { assertTrue(expected.getMessage().contains("校验")); }
        assertFalse(a.localFile(temp.getRoot()).exists());
    }
    @Test public void createsCollectionsBeforeRetryingUpload() throws Exception {
        server.enqueue(new MockResponse().setResponseCode(404)); server.enqueue(new MockResponse().setResponseCode(409));
        server.enqueue(new MockResponse().setResponseCode(405)); server.enqueue(new MockResponse().setResponseCode(201));
        server.enqueue(new MockResponse().setResponseCode(201));
        assertEquals(SyncEngine.Action.UPLOAD,engine.sync("首条","",null,null).action);
        assertEquals("GET",server.takeRequest().getMethod()); assertEquals("PUT",server.takeRequest().getMethod());
        assertEquals("MKCOL",server.takeRequest().getMethod()); assertEquals("MKCOL",server.takeRequest().getMethod()); assertEquals("PUT",server.takeRequest().getMethod());
    }
    @Test public void tooLargeNoteFailsBeforeNetwork() throws Exception {
        char[] value = new char[NoteData.MAX_NOTE_BYTES/2]; Arrays.fill(value,'中');
        try { engine.sync(new String(value),"",null,null); fail(); } catch (IOException expected) { assertTrue(expected.getMessage().contains("2 MB")); }
        assertEquals(0,server.getRequestCount());
    }
    @Test public void missingEtagPreventsUnsafeOverwrite() throws Exception {
        server.enqueue(new MockResponse().setBody("旧文"));
        try { engine.sync("新文",NoteData.hash("旧文"),null,null); fail(); }
        catch (IOException expected) { assertTrue(expected.getMessage().contains("ETag")); }
        assertEquals(1,server.getRequestCount());
    }
    @Test public void malformedUtf8IsRejectedWithoutWriting() throws Exception {
        server.enqueue(new MockResponse().setBody(new Buffer().write(new byte[]{(byte)0xc3,0x28})));
        try { engine.sync("","",null,null); fail(); }
        catch (IOException expected) { assertTrue(expected.getMessage().contains("UTF-8")); }
        assertEquals(1,server.getRequestCount());
    }
}

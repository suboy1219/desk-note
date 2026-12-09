package com.suboy.desknote;

import android.app.*;
import android.content.*;
import android.graphics.*;
import android.net.Uri;
import android.os.*;
import android.provider.OpenableColumns;
import android.text.*;
import android.text.style.*;
import android.view.*;
import android.view.inputmethod.InputMethodManager;
import android.widget.*;
import java.io.*;
import java.nio.file.Files;
import java.text.DateFormat;
import java.util.*;
import java.util.concurrent.*;

public final class MainActivity extends Activity {
    private static final int PICK_FILE = 20, EXPORT_NOTE = 21;
    private final Handler handler = new Handler(Looper.getMainLooper());
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private LocalStore store; private EditText editor; private TextView status; private LinearLayout toolbar;
    private boolean dark, loading, busy, dirty, queuedSync, stopped; private String savedText = "";
    private final Runnable saveTask = () -> save(true);
    private final Runnable syncTask = () -> { if (store.enabled() && store.autoSync()) synchronize(null, null, null); };
    private int paper, ink, muted, accent, footer;

    @Override public void onCreate(Bundle state) {
        store = new LocalStore(this); dark = store.prefs.getBoolean("dark", false);
        setTheme(dark ? R.style.AppTheme_Dark : R.style.AppTheme);
        super.onCreate(state);
        paper = Color.rgb(dark ? 30 : 251, dark ? 30 : 250, dark ? 34 : 247);
        ink = dark ? Color.rgb(228,228,232) : Color.rgb(33,33,33);
        muted = dark ? Color.rgb(160,160,170) : Color.rgb(110,110,106);
        accent = dark ? Color.rgb(138,171,255) : Color.rgb(52,104,232);
        footer = dark ? Color.rgb(23,23,27) : Color.rgb(241,240,235);
        buildUi();
        try { savedText = store.load(); setNote(savedText); }
        catch (Exception e) { message("读取便签失败：" + friendly(e)); editor.setEnabled(false); return; }
        message("内容自动保存到此设备");
        if (store.enabled() && store.autoSync()) handler.postDelayed(syncTask, 800);
    }
    private void buildUi() {
        LinearLayout root = new LinearLayout(this); root.setOrientation(LinearLayout.VERTICAL); root.setBackgroundColor(paper);
        if (Build.VERSION.SDK_INT >= 30) {
            getWindow().setDecorFitsSystemWindows(false);
            root.setOnApplyWindowInsetsListener((view, insets) -> {
                android.graphics.Insets edges = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
                view.setPadding(edges.left, edges.top, edges.right, edges.bottom); return insets;
            });
        }
        getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
        LinearLayout heading = new LinearLayout(this); heading.setGravity(Gravity.CENTER_VERTICAL); heading.setPadding(dp(18), dp(4), dp(8), dp(4));
        TextView title = label("便签", 23, ink); heading.addView(title, new LinearLayout.LayoutParams(0, -2, 1));
        Button theme = button(dark ? "亮色" : "暗色"); theme.setOnClickListener(v -> {
            if (busy || !save(false)) return;
            store.prefs.edit().putBoolean("dark", !dark).apply(); recreate();
        }); heading.addView(theme);
        Button more = button("更多"); more.setOnClickListener(v -> showMore(more)); heading.addView(more); root.addView(heading);
        editor = new AttachmentEditor(); editor.setId(View.generateViewId()); editor.setGravity(Gravity.TOP | Gravity.START);
        editor.setTextSize(16); editor.setTextColor(ink); editor.setHintTextColor(muted); editor.setBackgroundColor(paper);
        editor.setHint("随手记点什么…"); editor.setPadding(dp(18), dp(12), dp(18), dp(20));
        editor.setInputType(android.text.InputType.TYPE_CLASS_TEXT | android.text.InputType.TYPE_TEXT_FLAG_MULTI_LINE | android.text.InputType.TYPE_TEXT_FLAG_CAP_SENTENCES);
        editor.setHorizontallyScrolling(false); editor.setSingleLine(false); editor.setSelectAllOnFocus(false);
        editor.addTextChangedListener(new TextWatcher() {
            public void beforeTextChanged(CharSequence s, int start, int count, int after) { }
            public void onTextChanged(CharSequence s, int start, int before, int count) { }
            public void afterTextChanged(Editable text) {
                if (loading) return; dirty = true;
                handler.removeCallbacks(saveTask); handler.postDelayed(saveTask, 600);
                decorate();
            }
        });
        root.addView(editor, new LinearLayout.LayoutParams(-1, 0, 1));
        status = label("", 12, muted); status.setPadding(dp(18), dp(6), dp(18), dp(4)); status.setBackgroundColor(footer); root.addView(status);
        toolbar = new LinearLayout(this); toolbar.setBackgroundColor(footer); toolbar.setGravity(Gravity.CENTER_VERTICAL);
        for (String text : new String[]{"附件", "同步", "云设置"}) {
            Button b = button(text); toolbar.addView(b, new LinearLayout.LayoutParams(0, -2, 1));
            if (text.equals("附件")) b.setOnClickListener(v -> chooseFile());
            if (text.equals("同步")) b.setOnClickListener(v -> { if (!store.enabled()) settings(); else synchronize(null, null, null); });
            if (text.equals("云设置")) b.setOnClickListener(v -> settings());
        }
        root.addView(toolbar); setContentView(root); root.requestApplyInsets();
        if (Build.VERSION.SDK_INT >= 30) {
            // PhoneWindow has no DecorView before setContentView. Configure the
            // controller only once our content has been attached to the window.
            root.post(() -> {
                if (isDestroyed()) return;
                WindowInsetsController controller = root.getWindowInsetsController();
                if (controller != null) controller.setSystemBarsAppearance(dark ? 0
                        : WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS | WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS,
                    WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS | WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS);
            });
        }
    }
    private TextView label(String text, float size, int color) { TextView v = new TextView(this); v.setText(text); v.setTextSize(size); v.setTextColor(color); return v; }
    private Button button(String text) { Button b = new Button(this); b.setText(text); b.setTextSize(14); b.setTextColor(accent); b.setMinWidth(dp(56)); b.setMinimumHeight(dp(48)); b.setAllCaps(false); return b; }
    private int dp(int value) { return Math.round(value * getResources().getDisplayMetrics().density); }
    private void message(String text) { if (!isDestroyed()) status.setText(text); }
    private String friendly(Exception e) { String text = e.getMessage(); return text == null || text.isEmpty() ? "操作失败，请重试" : text; }
    private void setNote(String text) { loading = true; editor.setText(text); loading = false; decorate(); dirty = false; }
    private boolean save(boolean auto) {
        handler.removeCallbacks(saveTask); if (editor == null || !dirty) return true;
        String text = editor.getText().toString();
        try {
            store.save(text); savedText = text; dirty = false;
            message("已保存 " + DateFormat.getTimeInstance(DateFormat.SHORT).format(new Date()));
            if (auto && store.enabled() && store.autoSync()) { handler.removeCallbacks(syncTask); handler.postDelayed(syncTask, 1500); }
            return true;
        } catch (Exception e) { message("保存失败：" + friendly(e)); return false; }
    }
    private void decorate() {
        Editable text = editor.getText();
        for (AttachmentSpan span : text.getSpans(0, text.length(), AttachmentSpan.class)) text.removeSpan(span);
        for (EntryBackground span : text.getSpans(0, text.length(), EntryBackground.class)) text.removeSpan(span);
        int[] colors = dark ? new int[]{0xff362e20,0xff213042,0xff243529,0xff392527,0xff2f273d,0xff292d34}
            : new int[]{0xfffff2de,0xffe4f1fc,0xffe6f6e9,0xfffce9e7,0xfff2ebfa,0xffeef1f5};
        String value = text.toString(); int start = 0, index = 0;
        while (start < value.length()) {
            int end = value.indexOf('\n', start); if (end == -1) end = value.length();
            if (!value.substring(start, end).trim().isEmpty()) text.setSpan(new EntryBackground(colors[index++ % colors.length]), start, end, Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
            start = end + 1;
        }
        for (NoteData.Attachment a : NoteData.attachments(value)) text.setSpan(new AttachmentSpan(a, accent), a.start, a.end, Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
    }
    private static final class EntryBackground implements LineBackgroundSpan {
        final int color; EntryBackground(int color) { this.color = color; }
        public void drawBackground(Canvas canvas, Paint paint, int left, int right, int top, int baseline, int bottom, CharSequence text, int start, int end, int line) {
            int old = paint.getColor(); paint.setColor(color); canvas.drawRect(left, top, right, bottom, paint); paint.setColor(old);
        }
    }
    private final class AttachmentSpan extends ReplacementSpan {
        final NoteData.Attachment attachment; final int color;
        AttachmentSpan(NoteData.Attachment a, int color) { attachment = a; this.color = color; }
        String caption(Paint paint) {
            int width = editor.getWidth() > 0 ? editor.getWidth() : getResources().getDisplayMetrics().widthPixels;
            int available = Math.max(dp(24), width - editor.getPaddingLeft() - editor.getPaddingRight());
            return TextUtils.ellipsize("[附件] " + attachment.name, new TextPaint(paint), available, TextUtils.TruncateAt.END).toString();
        }
        @Override public int getSize(Paint paint, CharSequence text, int start, int end, Paint.FontMetricsInt metrics) {
            if (metrics != null) {
                Paint.FontMetricsInt original = paint.getFontMetricsInt();
                metrics.top = original.top; metrics.ascent = original.ascent;
                metrics.descent = original.descent; metrics.bottom = original.bottom; metrics.leading = original.leading;
            }
            return (int)Math.ceil(paint.measureText(caption(paint)));
        }
        @Override public void draw(Canvas canvas, CharSequence text, int start, int end, float x, int top, int y, int bottom, Paint paint) {
            int old = paint.getColor(); paint.setColor(color); canvas.drawText(caption(paint), x, y, paint); paint.setColor(old);
        }
    }
    private final class AttachmentEditor extends EditText {
        private float downX, downY;
        AttachmentEditor() { super(MainActivity.this); }
        @Override public boolean onTouchEvent(MotionEvent event) {
            if (event.getActionMasked() == MotionEvent.ACTION_DOWN) { downX = event.getX(); downY = event.getY(); }
            int slop = ViewConfiguration.get(getContext()).getScaledTouchSlop();
            if (!busy && event.getActionMasked() == MotionEvent.ACTION_UP && Math.abs(downX-event.getX()) <= slop && Math.abs(downY-event.getY()) <= slop) {
                AttachmentSpan span = attachmentAt(event.getX(),event.getY());
                if (span != null) { performClick(); attachmentActions(span.attachment); return true; }
            }
            return super.onTouchEvent(event);
        }
        private AttachmentSpan attachmentAt(float x, float y) {
            Layout layout = getLayout();
            if (layout == null) return null;
            float localX = x - getTotalPaddingLeft() + getScrollX(), localY = y - getTotalPaddingTop() + getScrollY();
            int extra = dp(4);
            Editable text = getText();
            for (AttachmentSpan span : text.getSpans(0,text.length(),AttachmentSpan.class)) {
                int start = text.getSpanStart(span), end = text.getSpanEnd(span);
                if (start < 0 || end <= start) continue;
                int line = layout.getLineForOffset(start);
                if (localY < layout.getLineTop(line) - extra || localY >= layout.getLineBottom(line) + extra) continue;
                float left = layout.getPrimaryHorizontal(start), right = layout.getPrimaryHorizontal(end);
                if (localX >= left - extra && localX <= right + extra) return span;
            }
            return null;
        }
        @Override public boolean performClick() { return super.performClick(); }
    }
    private void setBusy(boolean value) { busy = value; editor.setEnabled(!value); for (int i=0;i<toolbar.getChildCount();i++) toolbar.getChildAt(i).setEnabled(!value); }
    private void synchronize(SyncEngine.Action choice, String expectedRemote, String expectedLocal) {
        if (busy) { queuedSync = true; return; }
        if (!store.enabled()) { message("请先启用云同步"); return; }
        if (expectedLocal != null && !expectedLocal.equals(editor.getText().toString())) { message("本地内容已修改，请重新同步"); return; }
        if (!save(false)) return;
        final SyncEngine.Config config;
        try { config = store.config(); } catch (Exception e) { message("云设置需要更新：" + friendly(e)); return; }
        String local = savedText, base = store.prefs.getString("baseHash", "");
        setBusy(true); message("正在同步…"); handler.removeCallbacks(syncTask);
        worker.execute(() -> {
            try {
                SyncEngine.Result result = new SyncEngine(config, store.attachments).sync(local, base, choice, expectedRemote);
                handler.post(() -> {
                    if (isDestroyed()) return; setBusy(false);
                    if (result.action == SyncEngine.Action.CONFLICT) { conflict(local, result); return; }
                    try {
                        if (!result.text.equals(savedText)) {
                            // Keep a local recovery copy before accepting a remote revision.
                            if (!savedText.isEmpty()) NoteData.writeAtomic(new File(getFilesDir(), "note.before-sync.txt"), NoteData.utf8(savedText));
                            store.save(result.text); savedText = result.text; setNote(savedText);
                        }
                        if (!store.prefs.edit().putString("baseHash", NoteData.hash(result.text)).commit()) throw new IOException("同步状态保存失败");
                        message(result.warning != null ? result.warning : result.action == SyncEngine.Action.UPLOAD ? "已上传" : result.action == SyncEngine.Action.DOWNLOAD ? "已下载" : "已是最新");
                        if (queuedSync) { queuedSync = false; handler.post(syncTask); }
                    } catch (Exception e) { message("同步后保存失败：" + friendly(e)); }
                });
            } catch (Exception e) { handler.post(() -> { if (!isDestroyed()) { setBusy(false); message("同步失败：" + friendly(e)); queuedSync = false; } }); }
        });
    }
    private void conflict(String local, SyncEngine.Result result) {
        String preview = "本地：\n" + humanPreview(local) + "\n\n远端：\n" + humanPreview(result.remoteText) + "\n\n选择前不会覆盖任何一份内容。";
        ScrollView scroll = new ScrollView(this); TextView text = label(preview, 14, ink); text.setPadding(dp(20),dp(8),dp(20),dp(8)); scroll.addView(text);
        new AlertDialog.Builder(this).setTitle("两端都有修改").setView(scroll)
            .setPositiveButton("保留本地", (d,w) -> synchronize(SyncEngine.Action.UPLOAD, result.remoteFingerprint, local))
            .setNeutralButton("稍后", (d,w) -> message("同步冲突，已保留本地内容"))
            .setNegativeButton("使用远端", (d,w) -> synchronize(SyncEngine.Action.DOWNLOAD, result.remoteFingerprint, local)).show();
    }
    private String humanPreview(String text) {
        String preview = text;
        for (NoteData.Attachment a : NoteData.attachments(text)) preview = preview.replace(a.marker(), "[附件] " + a.name);
        return preview.length() > 500 ? preview.substring(0,500) + "…" : preview.isEmpty() ? "（空）" : preview;
    }
    private void settings() {
        if (busy) return;
        ScrollView scroll = new ScrollView(this); LinearLayout fields = new LinearLayout(this); fields.setOrientation(LinearLayout.VERTICAL);
        fields.setPadding(dp(20),dp(8),dp(20),dp(8)); scroll.addView(fields);
        CheckBox enabled = new CheckBox(this); enabled.setText("启用 WebDAV 云同步"); enabled.setChecked(store.enabled()); fields.addView(enabled);
        EditText url = field(fields, "远端文件地址", store.prefs.getString("url", ""), "https://dav.example.com/DeskNote/note.txt", android.text.InputType.TYPE_CLASS_TEXT | android.text.InputType.TYPE_TEXT_VARIATION_URI);
        EditText user = field(fields, "用户名", store.prefs.getString("user", ""), "WebDAV 用户名", android.text.InputType.TYPE_CLASS_TEXT | android.text.InputType.TYPE_TEXT_VARIATION_EMAIL_ADDRESS);
        String secret = ""; try { secret = store.password(); } catch (Exception e) { message("密码无法解密，请重新填写"); }
        EditText password = field(fields, "密码 / 应用密码", secret, "密码只保存在此设备", android.text.InputType.TYPE_CLASS_TEXT | android.text.InputType.TYPE_TEXT_VARIATION_PASSWORD);
        CheckBox auto = new CheckBox(this); auto.setText("保存和回到前台时自动同步（不常驻后台）"); auto.setChecked(store.autoSync()); fields.addView(auto);
        TextView hint = label("与电脑填写相同的 note.txt 地址即可互通。\n公网地址须使用 HTTPS。密码由 Android Keystore 加密。\n局域网 HTTP 会明文传输凭据，请仅用于可信网络。", 12, muted); fields.addView(hint);
        TextView feedback = label("", 13, muted); fields.addView(feedback);
        AlertDialog dialog = new AlertDialog.Builder(this).setTitle("云同步设置").setView(scroll)
            .setPositiveButton("保存", null).setNegativeButton("取消", null).setNeutralButton("测试连接", null).create();
        dialog.setOnShowListener(v -> {
            dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(b -> {
                String enteredUrl = url.getText().toString().trim(), enteredUser = user.getText().toString().trim(), enteredPassword = password.getText().toString();
                try {
                    if (enabled.isChecked() || !enteredUrl.isEmpty()) enteredUrl = SyncEngine.normalize(enteredUrl).toString();
                    final String normalized = enteredUrl;
                    Runnable persist = () -> {
                        try {
                            store.configure(enabled.isChecked(), auto.isChecked(), normalized, enteredUser, enteredPassword);
                            dialog.dismiss(); message("云同步设置已保存"); if (store.enabled() && store.autoSync()) handler.post(syncTask);
                        } catch (Exception e) { feedback.setText("保存失败：" + friendly(e)); }
                    };
                    if (enabled.isChecked() && enteredUrl.startsWith("http:")) new AlertDialog.Builder(this).setTitle("局域网 HTTP")
                        .setMessage("HTTP 会明文传输用户名和密码，仍要保存吗？").setNegativeButton("取消",null).setPositiveButton("保存",(d,w)->persist.run()).show();
                    else persist.run();
                } catch (Exception e) { feedback.setText(friendly(e)); }
            });
            dialog.getButton(AlertDialog.BUTTON_NEUTRAL).setOnClickListener(b -> {
                final SyncEngine.Config config;
                try {
                    config = new SyncEngine.Config(url.getText().toString(), user.getText().toString().trim(), password.getText().toString());
                } catch (Exception e) { feedback.setText(friendly(e)); return; }
                if (config.uri.getScheme().equals("http")) {
                    new AlertDialog.Builder(this).setTitle("局域网 HTTP").setMessage("测试会通过 HTTP 明文发送凭据，是否继续？")
                        .setNegativeButton("取消", null).setPositiveButton("测试", (d,w) -> testConnection(dialog, feedback, config)).show();
                } else testConnection(dialog, feedback, config);
            });
        });
        dialog.show();
    }
    private EditText field(LinearLayout parent, String caption, String value, String placeholder, int inputType) {
        TextView title = label(caption, 13, muted); title.setPadding(0,dp(12),0,dp(2)); parent.addView(title);
        EditText input = new EditText(this); input.setTextSize(15); input.setSingleLine(true); input.setInputType(inputType);
        if ((inputType & android.text.InputType.TYPE_MASK_VARIATION) == android.text.InputType.TYPE_TEXT_VARIATION_PASSWORD)
            input.setTransformationMethod(android.text.method.PasswordTransformationMethod.getInstance());
        input.setHint(placeholder); input.setText(value); parent.addView(input, new LinearLayout.LayoutParams(-1,-2)); return input;
    }
    private void testConnection(AlertDialog dialog, TextView feedback, SyncEngine.Config config) {
        feedback.setText("正在测试…"); dialog.getButton(AlertDialog.BUTTON_NEUTRAL).setEnabled(false);
        worker.execute(() -> {
            String answer; try { new SyncEngine(config, store.attachments).test(); answer = "连接成功（未写入服务器）"; }
            catch (Exception e) { answer = "连接失败：" + friendly(e); }
            final String result = answer; handler.post(() -> { if (dialog.isShowing() && !isDestroyed()) { feedback.setText(result); dialog.getButton(AlertDialog.BUTTON_NEUTRAL).setEnabled(true); } });
        });
    }
    private void chooseFile() {
        if (busy) return;
        Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT).setType("*/*").addCategory(Intent.CATEGORY_OPENABLE);
        try { startActivityForResult(intent, PICK_FILE); } catch (ActivityNotFoundException e) { message("系统没有可用的文件选择器"); }
    }
    @Override protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request,result,data); if (result != RESULT_OK || data == null || data.getData() == null) return;
        if (request == PICK_FILE) importFile(data.getData());
        if (request == EXPORT_NOTE) {
            if (!save(false)) return; byte[] bytes = NoteData.utf8(savedText); Uri uri = data.getData();
            worker.execute(() -> { try (OutputStream out = getContentResolver().openOutputStream(uri, "wt")) {
                if (out == null) throw new IOException("无法写入所选位置"); out.write(bytes); handler.post(() -> message("已导出 note.txt"));
            } catch (Exception e) { handler.post(() -> message("导出失败：" + friendly(e))); } });
        }
    }
    @Override protected void onResume() {
        super.onResume();
        if (!stopped) return;
        stopped = false;
        if (busy) return;
        handler.removeCallbacks(syncTask);
        handler.postDelayed(syncTask, 800);
    }
    @Override protected void onStop() { stopped = true; super.onStop(); }
    private void importFile(Uri uri) {
        if (busy) { message("正在同步，请稍后添加附件"); return; }
        String name = "附件";
        try (android.database.Cursor cursor = getContentResolver().query(uri, new String[]{OpenableColumns.DISPLAY_NAME,OpenableColumns.SIZE}, null,null,null)) {
            if (cursor != null && cursor.moveToFirst()) {
                name = cursor.getString(0); if (!cursor.isNull(1) && cursor.getLong(1) > NoteData.MAX_FILE_BYTES) { message("附件不能超过 100 MB"); return; }
            }
        } catch (Exception e) { message("无法读取附件信息"); return; }
        final String fileName = NoteData.safeName(name == null ? "附件" : name); final int position = Math.max(0,editor.getSelectionStart());
        setBusy(true); message("正在导入附件…");
        worker.execute(() -> {
            File temp = null;
            try {
                temp = File.createTempFile("attachment-", ".tmp", getCacheDir()); long size;
                try (InputStream input = getContentResolver().openInputStream(uri); OutputStream output = new FileOutputStream(temp)) {
                    if (input == null) throw new IOException("无法读取所选文件"); size = NoteData.copy(input,output,NoteData.MAX_FILE_BYTES);
                }
                NoteData.Attachment attachment = new NoteData.Attachment(NoteData.fileHash(temp),size,fileName,0,0);
                File destination = attachment.localFile(store.attachments); File parent = destination.getParentFile();
                if (!parent.isDirectory() && !parent.mkdirs()) throw new IOException("无法创建附件目录");
                Files.move(temp.toPath(),destination.toPath(),java.nio.file.StandardCopyOption.REPLACE_EXISTING);
                handler.post(() -> {
                    if (isDestroyed()) return; setBusy(false);
                    Editable text = editor.getText(); int offset = Math.min(position,text.length());
                    String before = offset > 0 && text.charAt(offset-1) != '\n' ? "\n" : "";
                    String after = offset < text.length() && text.charAt(offset) != '\n' ? "\n" : "";
                    text.insert(offset,before + attachment.marker() + after); save(true);
                });
            } catch (Exception e) { handler.post(() -> { if (!isDestroyed()) { setBusy(false); message("导入失败：" + friendly(e)); } }); }
            finally { if (temp != null) temp.delete(); }
        });
    }
    private void attachmentActions(NoteData.Attachment attachment) {
        new AlertDialog.Builder(this).setTitle(attachment.name).setItems(new String[]{"打开附件", "修改名称", "移除此条附件"}, (d,w) -> {
            if (w == 0) openAttachment(attachment);
            if (w == 1) renameAttachment(attachment);
            if (w == 2) new AlertDialog.Builder(this).setMessage("移除「" + attachment.name + "」？其他设备将在同步后移除此条记录。")
                .setNegativeButton("取消",null).setPositiveButton("移除",(confirm,which) -> replaceMarker(attachment, "")).show();
        }).show();
    }
    private void replaceMarker(NoteData.Attachment a, String marker) {
        String text = editor.getText().toString();
        if (a.end <= text.length() && text.substring(a.start,a.end).equals(a.marker())) { editor.getText().replace(a.start,a.end,marker); save(true); }
        else message("附件位置已变化，请重新点击");
    }
    private void renameAttachment(NoteData.Attachment a) {
        EditText name = new EditText(this); name.setText(a.name); name.setSelectAllOnFocus(true);
        new AlertDialog.Builder(this).setTitle("附件名称").setView(name).setNegativeButton("取消",null).setPositiveButton("保存",(d,w) -> {
            NoteData.Attachment renamed = new NoteData.Attachment(a.id,a.size,NoteData.safeName(name.getText().toString()),0,0);
            setBusy(true);
            worker.execute(() -> {
                try {
                    if (!a.verified(store.attachments)) { if (!store.enabled()) throw new IOException("请先启用云同步并下载附件"); new SyncEngine(store.config(),store.attachments).downloadFile(a); }
                    if (!a.localFile(store.attachments).equals(renamed.localFile(store.attachments))) Files.copy(a.localFile(store.attachments).toPath(), renamed.localFile(store.attachments).toPath(), java.nio.file.StandardCopyOption.REPLACE_EXISTING);
                    handler.post(() -> { if (!isDestroyed()) { setBusy(false); replaceMarker(a,renamed.marker()); } });
                } catch (Exception e) { handler.post(() -> { if (!isDestroyed()) { setBusy(false); message("重命名失败：" + friendly(e)); } }); }
            });
        }).show();
    }
    private void openAttachment(NoteData.Attachment a) {
        setBusy(true); message("正在打开附件…");
        worker.execute(() -> {
            try {
                if (!a.verified(store.attachments)) { if (!store.enabled()) throw new IOException("附件不在此设备，请先配置云同步"); new SyncEngine(store.config(),store.attachments).downloadFile(a); }
                handler.post(() -> {
                    if (isDestroyed()) return; setBusy(false);
                    Uri uri = new Uri.Builder().scheme("content").authority(AttachmentProvider.AUTHORITY).appendPath(a.id).appendPath("a_" + a.name).build();
                    Intent intent = new Intent(Intent.ACTION_VIEW).setDataAndType(uri,getContentResolver().getType(uri)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                    intent.setClipData(ClipData.newRawUri(a.name,uri));
                    try { startActivity(Intent.createChooser(intent,"打开附件")); message("已打开附件"); }
                    catch (ActivityNotFoundException e) { message("没有可打开此文件类型的应用"); }
                });
            } catch (Exception e) { handler.post(() -> { if (!isDestroyed()) { setBusy(false); message("打开失败：" + friendly(e)); } }); }
        });
    }
    private void showMore(View anchor) {
        PopupMenu menu = new PopupMenu(this,anchor); menu.getMenu().add("立即保存"); menu.getMenu().add("附件列表"); menu.getMenu().add("导出便签"); menu.getMenu().add("关于");
        menu.setOnMenuItemClickListener(item -> {
            if (item.getTitle().equals("立即保存")) { if (save(true)) message("便签已保存"); }
            if (item.getTitle().equals("附件列表")) {
                if (busy) return true;
                java.util.List<NoteData.Attachment> attachments = NoteData.attachments(editor.getText().toString());
                String[] names = new String[attachments.size()]; for (int i=0;i<names.length;i++) names[i]=attachments.get(i).name;
                if (names.length == 0) message("暂无附件");
                else new AlertDialog.Builder(this).setTitle("附件列表").setItems(names,(d,w)->attachmentActions(attachments.get(w))).setNegativeButton("关闭",null).show();
            }
            if (item.getTitle().equals("导出便签")) {
                Intent intent = new Intent(Intent.ACTION_CREATE_DOCUMENT).setType("text/plain").addCategory(Intent.CATEGORY_OPENABLE).putExtra(Intent.EXTRA_TITLE,"note.txt");
                try { startActivityForResult(intent,EXPORT_NOTE); } catch (ActivityNotFoundException e) { message("系统没有可用的文件选择器"); }
            }
            if (item.getTitle().equals("关于")) new AlertDialog.Builder(this).setTitle("DeskNote · 便签 " + BuildConfig.VERSION_NAME)
                .setMessage("Android 客户端\n\n便签自动保存；支持图片和文件附件、WebDAV 同步及冲突选择。\n\n自动同步仅在应用使用期间触发，回到前台时会检查一次；不常驻后台。导出 note.txt 包含附件引用，附件文件需另行保存。")
                .setPositiveButton("知道了",null).show();
            return true;
        }); menu.show();
    }
    @Override protected void onPause() { save(false); super.onPause(); }
    @Override protected void onDestroy() { handler.removeCallbacksAndMessages(null); worker.shutdown(); super.onDestroy(); }
}

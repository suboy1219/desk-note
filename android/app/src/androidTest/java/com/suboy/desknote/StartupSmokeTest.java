package com.suboy.desknote;

import android.app.*;
import android.content.*;
import android.os.*;
import android.view.*;
import android.view.accessibility.AccessibilityNodeInfo;
import android.widget.*;

/** Device-level launch regression test, run only against an isolated emulator. */
public final class StartupSmokeTest extends Instrumentation {
    private Bundle arguments;
    @Override public void onCreate(Bundle arguments) { this.arguments = arguments; start(); }
    @Override public void onStart() {
        Bundle result = new Bundle();
        try {
            if (arguments == null || !"true".equals(arguments.getString("isolatedEmulator")) || !"ranchu".equals(Build.HARDWARE))
                throw new AssertionError("Run only on an isolated Android emulator with -e isolatedEmulator true");
            LocalStore store = new LocalStore(getTargetContext());
            store.prefs.edit().clear().putBoolean("enabled", false).putBoolean("auto", false).commit();
            store.save("");
            getUiAutomation();
            Activity activity = launch();
            EditText editor = editor(activity.getWindow().getDecorView());
            check(editor != null && editor.isAttachedToWindow(), "Editor did not attach after launch");
            verifyPasswordField((MainActivity)activity);
            String content = "手机启动验证\n第二条便签";
            runOnMainSync(() -> editor.setText(content));
            waitForIdleSync();
            long deadline = System.currentTimeMillis() + 5000;
            while (!content.equals(store.load()) && System.currentTimeMillis() < deadline) Thread.sleep(100);
            check(content.equals(store.load()), "Autosave did not persist the edited note");
            Button cloud = button(activity.getWindow().getDecorView(), "云设置");
            check(cloud != null, "Cloud settings button missing");
            runOnMainSync(cloud::performClick); waitForIdleSync();
            long settingsDeadline = System.currentTimeMillis() + 5000;
            while (!contains(getUiAutomation().getRootInActiveWindow(), "云同步设置") && System.currentTimeMillis() < settingsDeadline) Thread.sleep(100);
            check(contains(getUiAutomation().getRootInActiveWindow(), "云同步设置"), "Cloud settings dialog did not open");
            sendKeyDownUpSync(KeyEvent.KEYCODE_BACK); waitForIdleSync();
            if (contains(getUiAutomation().getRootInActiveWindow(), "云同步设置")) { sendKeyDownUpSync(KeyEvent.KEYCODE_BACK); waitForIdleSync(); }
            runOnMainSync(activity::finish); waitForIdleSync();
            store.prefs.edit().putBoolean("dark", true).commit();
            Activity darkActivity = launch();
            check(content.equals(editor(darkActivity.getWindow().getDecorView()).getText().toString()), "Dark-theme restart lost the saved note");
            runOnMainSync(darkActivity::finish); waitForIdleSync();
            store.configure(false, false, "https://example.com/note.txt", "test", "temporary-password");
            check("temporary-password".equals(store.password()), "Keystore password round trip failed");
            check(!store.prefs.getString("secret", "").contains("temporary-password"), "Password was stored in plaintext");
            result.putString("stream", "PASS: launch, attached window, masked password field, edit, autosave, cloud settings, dark restart, Keystore\n");
            finish(Activity.RESULT_OK, result);
        } catch (Throwable error) {
            result.putString("stream", "FAIL: " + android.util.Log.getStackTraceString(error));
            finish(Activity.RESULT_CANCELED, result);
        }
    }
    private Activity launch() {
        Intent intent = new Intent().setClassName(getTargetContext(), MainActivity.class.getName()).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
        Activity activity = startActivitySync(intent); waitForIdleSync(); return activity;
    }
    private void verifyPasswordField(MainActivity activity) {
        java.util.concurrent.atomic.AtomicReference<Throwable> failure = new java.util.concurrent.atomic.AtomicReference<>();
        runOnMainSync(() -> {
            try {
                java.lang.reflect.Method factory = MainActivity.class.getDeclaredMethod("field", LinearLayout.class, String.class, String.class, String.class, int.class);
                factory.setAccessible(true);
                String sample = "Mask-test-123!";
                EditText password = (EditText)factory.invoke(activity, new LinearLayout(activity), "密码", sample, "", android.text.InputType.TYPE_CLASS_TEXT | android.text.InputType.TYPE_TEXT_VARIATION_PASSWORD);
                check(password.getTransformationMethod() instanceof android.text.method.PasswordTransformationMethod, "Password field lost its masking transformation");
                check(!sample.contentEquals(password.getTransformationMethod().getTransformation(password.getText(),password)), "Prefilled password is visible");
                password.setText("Edited-password-456!");
                check(!password.getText().toString().contentEquals(password.getTransformationMethod().getTransformation(password.getText(),password)), "Edited password is visible");
                check("Edited-password-456!".contentEquals(password.getText()), "Masking changed the actual credential");
            } catch (Throwable error) { failure.set(error); }
        });
        if (failure.get() != null) throw new AssertionError(failure.get());
    }
    private static void check(boolean condition, String message) { if (!condition) throw new AssertionError(message); }
    private static EditText editor(View view) {
        if (view instanceof EditText) return (EditText)view;
        if (view instanceof ViewGroup) {
            ViewGroup group = (ViewGroup)view;
            for (int i=0;i<group.getChildCount();i++) { EditText found = editor(group.getChildAt(i)); if (found != null) return found; }
        }
        return null;
    }
    private static Button button(View view, String text) {
        if (view instanceof Button && text.contentEquals(((Button)view).getText())) return (Button)view;
        if (view instanceof ViewGroup) {
            ViewGroup group = (ViewGroup)view;
            for (int i=0;i<group.getChildCount();i++) { Button found = button(group.getChildAt(i),text); if (found != null) return found; }
        }
        return null;
    }
    private static boolean contains(AccessibilityNodeInfo node, String text) {
        if (node == null) return false;
        if (node.getText() != null && text.contentEquals(node.getText())) return true;
        for (int i=0;i<node.getChildCount();i++) if (contains(node.getChild(i),text)) return true;
        return false;
    }
}

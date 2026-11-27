package com.tripounity;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.lang.reflect.Method;

/** SAF copies a content URI to the app cache; no external storage permission required. */
public final class TripoPickerActivity extends Activity {
    private String receiver;
    public static void launch(Activity activity, String receiver) {
        Intent intent = new Intent(activity, TripoPickerActivity.class);
        intent.putExtra("receiver", receiver);
        activity.startActivity(intent);
    }
    @Override protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        receiver = saved != null ? saved.getString("receiver") : getIntent().getStringExtra("receiver");
        if (saved == null) {
            try {
                Intent pick = new Intent(Intent.ACTION_OPEN_DOCUMENT);
                pick.addCategory(Intent.CATEGORY_OPENABLE);
                pick.setType("image/*");
                pick.putExtra(Intent.EXTRA_MIME_TYPES, new String[]{"image/png", "image/jpeg"});
                startActivityForResult(pick, 731);
            } catch (Exception e) { send("OnPickerError", e.getMessage()); finish(); }
        }
    }
    @Override protected void onSaveInstanceState(Bundle state) {
        state.putString("receiver", receiver); super.onSaveInstanceState(state);
    }
    private void send(String method, String value) {
        try {
            Class<?> player = Class.forName("com.unity3d.player.UnityPlayer");
            Method sender = player.getMethod("UnitySendMessage", String.class, String.class, String.class);
            sender.invoke(null, receiver, method, value == null ? "" : value);
        } catch (Exception ignored) { }
    }
    @Override protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        if (request != 731) return;
        if (result != RESULT_OK || data == null || data.getData() == null) {
            send("OnPickerCancelled", ""); finish(); return;
        }
        final Uri uri = data.getData();
        new Thread(() -> {
            File target = null;
            try {
                String mime = getContentResolver().getType(uri);
                if (!"image/png".equals(mime) && !"image/jpeg".equals(mime))
                    throw new Exception("请选择 PNG 或 JPEG 图片。");
                File directory = new File(getCacheDir(), "TripoInputs");
                if (!directory.exists() && !directory.mkdirs()) throw new Exception("无法创建图片缓存目录。");
                target = new File(directory, "selected." + ("image/png".equals(mime) ? "png" : "jpg"));
                try (InputStream in = getContentResolver().openInputStream(uri);
                     FileOutputStream out = new FileOutputStream(target)) {
                    if (in == null) throw new Exception("无法读取所选图片。");
                    byte[] buffer = new byte[65536];
                    int size, total = 0;
                    while ((size = in.read(buffer)) != -1) {
                        total += size;
                        if (total > 20 * 1024 * 1024) throw new Exception("图片超过 20 MB。");
                        out.write(buffer, 0, size);
                    }
                    if (total == 0) throw new Exception("图片为空。");
                }
                send("OnImagePicked", target.getAbsolutePath());
            } catch (Exception e) {
                if (target != null) target.delete();
                send("OnPickerError", e.getMessage());
            } finally { runOnUiThread(() -> finish()); }
        }, "TripoImageCopy").start();
    }
}

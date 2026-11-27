package com.tripounity;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.os.Bundle;
import android.text.InputFilter;
import android.text.InputType;
import android.view.WindowManager;
import android.widget.EditText;

/** A normal focused Activity provides the IME unavailable on the transparent Spatial Activity. */
public final class TripoTextActivity extends Activity {
    private String receiver;
    private boolean sent;
    public static void launch(Activity activity, String receiver, String value,
                              boolean password, boolean multiline, int limit) {
        Intent intent = new Intent(activity, TripoTextActivity.class);
        intent.putExtra("receiver", receiver);
        intent.putExtra("value", value);
        intent.putExtra("password", password);
        intent.putExtra("multiline", multiline);
        intent.putExtra("limit", limit);
        activity.startActivity(intent);
    }
    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        receiver = getIntent().getStringExtra("receiver");
        boolean password = getIntent().getBooleanExtra("password", false);
        EditText input = new EditText(this);
        input.setSaveEnabled(false);
        input.setInputType(InputType.TYPE_CLASS_TEXT | (password ?
            InputType.TYPE_TEXT_VARIATION_PASSWORD : InputType.TYPE_TEXT_FLAG_MULTI_LINE));
        input.setSingleLine(!getIntent().getBooleanExtra("multiline", false));
        int limit = getIntent().getIntExtra("limit", 0);
        if (limit > 0) input.setFilters(new InputFilter[]{new InputFilter.LengthFilter(limit)});
        input.setText(getIntent().getStringExtra("value"));
        input.setSelection(input.length());
        if (password) getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        AlertDialog dialog = new AlertDialog.Builder(this).setTitle(password ? "输入 API Key" : "编辑内容")
            .setView(input)
            .setPositiveButton("确定", (d, which) -> { send("OnTextEdited", input.getText().toString()); finish(); })
            .setNegativeButton("取消", (d, which) -> { send("OnPickerCancelled", ""); finish(); })
            .setOnCancelListener(d -> { send("OnPickerCancelled", ""); finish(); }).create();
        dialog.show();
        if (password) dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        input.requestFocus();
        dialog.getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_STATE_ALWAYS_VISIBLE);
    }
    private void send(String method, String value) {
        if (sent) return;
        sent = true;
        try {
            Class.forName("com.unity3d.player.UnityPlayer")
                .getMethod("UnitySendMessage", String.class, String.class, String.class)
                .invoke(null, receiver, method, value == null ? "" : value);
        } catch (Exception ignored) { }
        getIntent().removeExtra("value");
    }
}

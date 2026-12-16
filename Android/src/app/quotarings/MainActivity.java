package app.quotarings;

import android.Manifest;
import android.app.Activity;
import android.app.AlertDialog;
import android.appwidget.AppWidgetManager;
import android.content.ComponentName;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.WindowManager;
import android.widget.*;
import org.json.JSONObject;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;

public final class MainActivity extends Activity {
    private static final int GREEN = 0xFF63E594;
    private static final int MUTED = 0xFFACB9BE;
    private static final int CAMERA = 10, SCAN = 11;
    private LinearLayout content;
    private ImageView preview;
    private LinearLayout actions;
    private TextView status;
    private boolean busy;
    private boolean linked;
    private boolean resumed;
    private boolean disconnecting;
    private final Handler timer = new Handler(Looper.getMainLooper());
    private final Runnable autoRefresh = this::refreshIfVisible;
    private long nextRefresh;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        ScrollView scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        scroll.setBackground(new GradientDrawable(GradientDrawable.Orientation.TL_BR,
                new int[]{0xFF17312B, 0xFF121A1E, 0xFF0E1216}));
        scroll.setOnApplyWindowInsetsListener((view, insets) -> {
            view.setPadding(0, insets.getSystemWindowInsetTop(), 0, insets.getSystemWindowInsetBottom());
            return insets;
        });
        content = new LinearLayout(this);
        content.setOrientation(LinearLayout.VERTICAL);
        content.setPadding(dp(24), dp(32), dp(24), dp(26));
        scroll.addView(content);
        LinearLayout heading = new LinearLayout(this);
        heading.setGravity(Gravity.CENTER_VERTICAL);
        ImageView logo = new ImageView(this);
        logo.setImageResource(R.drawable.icon);
        heading.addView(logo, dp(42), dp(42));
        TextView title = label("Quota Rings", 25, Color.WHITE, true);
        title.setPadding(dp(12), 0, 0, 0);
        heading.addView(title);
        content.addView(heading);
        preview = new ImageView(this);
        preview.setAdjustViewBounds(true);
        preview.setContentDescription("四环额度预览");
        add(content, preview, 32);
        status = label("", 14, GREEN, false);
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        add(content, status, 16);
        actions = new LinearLayout(this);
        actions.setOrientation(LinearLayout.VERTICAL);
        add(content, actions, 6);
        setContentView(scroll);
        busy = true;
        Sync.load(this, this::show);
    }

    @Override protected void onResume() {
        super.onResume();
        resumed = true;
        refreshIfVisible();
    }

    @Override protected void onPause() {
        resumed = false;
        timer.removeCallbacks(autoRefresh);
        super.onPause();
    }

    private void refreshIfVisible() {
        if (resumed && linked && !busy) refresh(null, true);
    }

    private int dp(int n) { return Math.round(n * getResources().getDisplayMetrics().density); }

    private TextView label(String text, int size, int color, boolean bold) {
        TextView label = new TextView(this);
        label.setText(text);
        label.setTextSize(size);
        label.setTextColor(color);
        label.setTypeface(Typeface.create(bold ? "sans-serif-medium" : "sans-serif", Typeface.NORMAL));
        label.setLineSpacing(dp(3), 1);
        return label;
    }

    private void add(LinearLayout parent, View view, int top) {
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(-1, -2);
        params.topMargin = dp(top);
        parent.addView(view, params);
    }

    private void action(String text, boolean primary, View.OnClickListener click) {
        Button button = new Button(this);
        button.setText(text);
        button.setTextSize(16);
        button.setAllCaps(false);
        button.setTextColor(primary ? 0xFF092614 : Color.WHITE);
        button.setMinHeight(dp(50));
        GradientDrawable shape = new GradientDrawable();
        shape.setColor(primary ? GREEN : 0x14FFFFFF);
        shape.setCornerRadius(dp(16));
        shape.setStroke(dp(1), primary ? 0x5063E594 : 0x22FFFFFF);
        button.setBackground(new android.graphics.drawable.RippleDrawable(
                android.content.res.ColorStateList.valueOf(0x33FFFFFF), shape, null));
        button.setOnClickListener(click);
        add(actions, button, 12);
    }

    private void show(JSONObject record, String message) {
        if (isFinishing() || isDestroyed()) return;
        busy = false;
        linked = record != null;
        JSONObject snapshot = linked ? record.optJSONObject("snapshot") : null;
        boolean offline = linked && record.optBoolean("offline");
        preview.setImageBitmap(new Dial(this).render(snapshot, offline));
        actions.removeAllViews();
        status.setText(message.isEmpty() ? (linked ? (offline ? "离线缓存" : "已连接电脑") : "等待连接") : message);
        if (linked) {
            action("立即刷新", true, view -> refresh(null, false));
            action("添加到桌面", false, view -> pin());
            add(actions, label("四环读数", 19, Color.WHITE, true), 26);
            for (int i = 0; i < 4; i++) {
                JSONObject ring = snapshot.optJSONArray("rings").optJSONObject(i);
                String time = ring.has("time") ? new SimpleDateFormat("MM-dd HH:mm", Locale.getDefault())
                        .format(new Date(ring.optLong("time") * 1000)) : "等待读数";
                LinearLayout row = new LinearLayout(this);
                row.addView(label(source(ring.optString("icon")), 15, Color.WHITE, false),
                        new LinearLayout.LayoutParams(0, -2, 1));
                row.addView(label(time, 14, MUTED, false));
                add(actions, row, 12);
            }
            add(actions, label("电脑每 5 分钟检查，有变化时加密发送。Android 每 5 分钟请求刷新，系统可能延后执行。", 13, MUTED, false), 24);
            action("断开这台手机", false, v -> new AlertDialog.Builder(this)
                    .setTitle("断开连接？").setMessage("将清除这台手机的配对和读数，其他设备可继续使用。")
                    .setNegativeButton("取消", null).setPositiveButton("断开", (d, i) -> {
                        timer.removeCallbacks(autoRefresh);
                        disconnecting = true;
                        pending("正在清除…");
                        Sync.forget(this, (saved, result) -> {
                            disconnecting = false;
                            show(saved, result);
                        });
                    }).show());
            if (resumed) timer.postAtTime(autoRefresh, nextRefresh);
        } else {
            add(actions, label("连接你的电脑", 22, Color.WHITE, true), 20);
            add(actions, label("右键桌面四环，在 Mac 选「连接手机…」，在 Windows 选「连接手机同步…」，进入 Android 页显示配对码。", 15, MUTED, false), 10);
            action("扫描配对码", true, v -> startCamera());
            action("粘贴配对链接", false, v -> paste());
            add(actions, label("配对后可将四环添加到桌面。相机只在扫码时使用，二维码在本机识别。", 14, MUTED, false), 22);
        }
    }

    private String source(String icon) {
        switch (icon) {
            case "codex": return "Codex";
            case "gemini": return "Antigravity · Gemini";
            case "partner": return "Antigravity · Claude";
            case "claude": return "Claude Code";
            case "deepseek": return "DeepSeek";
            case "openRouter": return "OpenRouter";
            default: return "API 网关";
        }
    }

    private void pending(String text) {
        busy = true;
        status.setText(text);
        actions.removeAllViews();
        add(actions, new ProgressBar(this), 26);
    }

    private void refresh(Relay link, boolean automatic) {
        if (busy) {
            if (!automatic && linked && !disconnecting) status.setText("正在刷新…");
            return;
        }
        timer.removeCallbacks(autoRefresh);
        nextRefresh = SystemClock.uptimeMillis() + Sync.INTERVAL_MS;
        if (automatic) {
            // Keep the cached rings and the disconnect action available during a background read.
            busy = true;
        } else {
            pending(link == null ? "正在刷新…" : "正在连接，请保持电脑配对窗口打开…");
        }
        Sync.refresh(this, link, automatic ? Sync.COALESCE_MS : 0, (saved, result) -> {
            if (!disconnecting) show(saved, result);
        });
    }

    private void pin() {
        AppWidgetManager manager = AppWidgetManager.getInstance(this);
        if (manager.isRequestPinAppWidgetSupported()
                && manager.requestPinAppWidget(new ComponentName(this, RingsWidget.class), null, null)) return;
        status.setText("长按桌面空白处，在「小组件」中选择 Quota Rings。");
    }

    private void startCamera() {
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(new String[]{Manifest.permission.CAMERA}, CAMERA);
        } else startActivityForResult(new Intent(this, ScanActivity.class), SCAN);
    }

    @Override public void onRequestPermissionsResult(int code, String[] names, int[] results) {
        super.onRequestPermissionsResult(code, names, results);
        if (code != CAMERA) return;
        if (results.length > 0 && results[0] == PackageManager.PERMISSION_GRANTED) startCamera();
        else status.setText("相机不可用，可以粘贴配对链接。");
    }

    @Override protected void onActivityResult(int code, int result, Intent data) {
        super.onActivityResult(code, result, data);
        if (code == SCAN && result == RESULT_OK && data != null) confirm(data.getStringExtra("link"));
        else if (code == SCAN && result == RESULT_FIRST_USER) status.setText("相机不可用，可以粘贴配对链接。");
    }

    private void paste() {
        EditText input = new EditText(this);
        input.setSingleLine(true);
        input.setHint("电脑上复制的私密链接");
        input.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD);
        input.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        input.setSaveEnabled(false);
        AlertDialog dialog = new AlertDialog.Builder(this).setTitle("粘贴配对链接").setView(input)
                .setNegativeButton("取消", null)
                .setPositiveButton("继续", (d, i) -> confirm(input.getText().toString())).create();
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        dialog.show();
    }

    private void confirm(String text) {
        try {
            Relay link = new Relay(text == null ? "" : text);
            new AlertDialog.Builder(this).setTitle("连接这台电脑？")
                    .setMessage("确认后通过 ntfy.sh 接收加密四环读数。中转可见网络地址、时间和随机频道名。")
                    .setNegativeButton("取消", null).setPositiveButton("连接", (d, i) -> refresh(link, false)).show();
        } catch (IllegalArgumentException invalid) {
            status.setText("无法识别配对码，请重新扫码或粘贴完整链接。");
        }
    }
}

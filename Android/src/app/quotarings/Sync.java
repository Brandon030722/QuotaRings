package app.quotarings;

import android.content.Context;
import android.os.Handler;
import android.os.Looper;
import org.json.JSONObject;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;

final class Sync {
    static final long INTERVAL_MS = 5 * 60_000L;
    static final long COALESCE_MS = 30_000L;
    interface Done { void finish(JSONObject record, String message); }
    private static final ExecutorService worker = Executors.newSingleThreadExecutor();
    private static final Handler main = new Handler(Looper.getMainLooper());

    static synchronized void renderLatest(Context context) {
        try {
            JSONObject record = new Vault(context).load();
            RingsWidget.render(context, record);
            if (record != null) RefreshJob.schedule(context);
        } catch (Exception e) {
            RingsWidget.render(context, null);
        }
    }

    static void updateWidget(Context context, Runnable finish) {
        new Thread(() -> {
            try { renderLatest(context); }
            finally { finish.run(); }
        }, "widget-load").start();
    }

    static void load(Context context, Done done) {
        Context app = context.getApplicationContext();
        worker.execute(() -> {
            try {
                JSONObject saved = new Vault(app).load();
                if (saved != null) RefreshJob.schedule(app);
                main.post(() -> done.finish(saved, ""));
            } catch (Exception e) {
                main.post(() -> done.finish(null, "无法读取本机缓存，请重新配对。"));
            }
        });
    }

    static boolean due(JSONObject saved, long now, long minimumAge) {
        long age = now - saved.optLong("pollStarted");
        return age < 0 || age >= minimumAge;
    }

    static Future<?> refresh(Context context, Relay incoming, long minimumAge, Done done) {
        Context app = context.getApplicationContext();
        return worker.submit(() -> {
            Vault vault = new Vault(app);
            JSONObject saved = null;
            String message = "";
            long now = System.currentTimeMillis();
            try {
                try { saved = vault.load(); }
                catch (Exception broken) { if (incoming == null) throw broken; }
                // The persisted job restores the non-waking widget alarm after a reboot, even offline.
                if (saved != null) RefreshJob.schedule(app);
                if (incoming != null || (saved != null && due(saved, now, minimumAge))) {
                    Relay relay = incoming != null ? incoming : new Relay(saved.getString("pairing"));
                    long previous = saved != null && relay.pairing.equals(saved.optString("pairing"))
                            ? saved.getJSONObject("snapshot").getLong("sent") : 0;
                    JSONObject next = new JSONObject().put("pairing", relay.pairing).put("pollStarted", now)
                            .put("snapshot", relay.read(previous));
                    if (Thread.currentThread().isInterrupted()) return;
                    synchronized (Sync.class) {
                        vault.save(next);
                        saved = next;
                        if (incoming != null) RefreshJob.schedule(app);
                    }
                    message = incoming == null ? "已获取最近一次读数" : "已连接这台 Mac";
                }
            } catch (Exception e) {
                if (Thread.currentThread().isInterrupted()) return;
                if (saved != null && incoming == null) {
                    synchronized (Sync.class) {
                        try { vault.save(saved.put("offline", true).put("pollStarted", now)); } catch (Exception ignored) {}
                    }
                }
                message = incoming != null ? "配对未完成，请检查网络并在 Mac 重新显示配对码。"
                        : "无法验证新读数，请检查 Mac 和网络。";
            }
            JSONObject state = saved;
            String result = message;
            RingsWidget.render(app, state);
            main.post(() -> done.finish(state, result));
        });
    }

    static void forget(Context context, Done done) {
        Context app = context.getApplicationContext();
        worker.execute(() -> {
            try {
                synchronized (Sync.class) {
                    RefreshJob.cancel(app);
                    new Vault(app).clear();
                    RingsWidget.render(app, null);
                }
                main.post(() -> done.finish(null, "已清除本机配对和缓存"));
            } catch (Exception e) {
                main.post(() -> done.finish(null, "清除未完成，请在系统设置中清除应用数据。"));
            }
        });
    }
}

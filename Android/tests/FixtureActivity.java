package app.quotarings;

import android.app.Activity;
import android.appwidget.AppWidgetHost;
import android.appwidget.AppWidgetManager;
import android.content.ComponentName;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.os.Bundle;
import android.view.View;
import android.widget.FrameLayout;
import android.widget.RemoteViews;
import com.google.zxing.BarcodeFormat;
import com.google.zxing.common.BitMatrix;
import com.google.zxing.qrcode.QRCodeWriter;
import org.json.JSONObject;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.util.Scanner;

public final class FixtureActivity extends Activity {
    @Override public void onCreate(Bundle bundle) {
        super.onCreate(bundle);
        try {
            runChecks();
            report("PASS QR decoding, ChaCha20-Poly1305, tampering, replay, Keystore, RemoteViews, five-minute alarm and deduplication");
        } catch (Throwable failure) {
            report("FAIL " + failure.getClass().getSimpleName() + " " + failure.getStackTrace()[0]);
        }
    }

    private void report(String message) {
        try (FileOutputStream file = openFileOutput("test-result", MODE_PRIVATE)) {
            file.write(message.getBytes(StandardCharsets.UTF_8));
        } catch (Exception ignored) {}
    }

    private void runChecks() throws Exception {
        JSONObject fixture;
        try (InputStream in = getAssets().open("fixture.json")) {
            fixture = new JSONObject(new Scanner(in, "UTF-8").useDelimiter("\\A").next());
        }
        String code = Relay.PREFIX + fixture.getString("link") + "." + fixture.getString("challenge");
        BitMatrix qr = new QRCodeWriter().encode(code, BarcodeFormat.QR_CODE, 540, 540);
        byte[] y = new byte[540 * 540];
        for (int i = 0; i < y.length; i++) y[i] = qr.get(i % 540, i / 540) ? 0 : (byte) 255;
        String text = ScanActivity.decode(y, 540, 540);
        if (!text.equals(code)) throw new AssertionError();
        Relay relay = new Relay(text);
        if (!relay.pairing.equals(fixture.getString("link"))) throw new AssertionError();
        try {
            new Relay("https://example.org/" + code);
            throw new AssertionError();
        } catch (IllegalArgumentException expected) {}
        JSONObject packet = fixture.getJSONObject("envelope");
        JSONObject snapshot = relay.decrypt(packet, 0);
        try {
            relay.decrypt(packet, snapshot.getLong("sent") + 1);
            throw new AssertionError();
        } catch (GeneralSecurityException expected) {}
        String message = packet.getString("message");
        String changed = message.substring(0, 32) + (message.charAt(32) == 'A' ? "B" : "A") + message.substring(33);
        try {
            relay.decrypt(packet.put("message", changed), 0);
            throw new AssertionError();
        } catch (GeneralSecurityException expected) {}
        Vault vault = new Vault(this);
        JSONObject record = new JSONObject().put("pairing", relay.pairing).put("snapshot", snapshot);
        long now = System.currentTimeMillis();
        if (Sync.INTERVAL_MS != 300_000 || !Sync.due(record, now, Sync.INTERVAL_MS)) throw new AssertionError();
        record.put("pollStarted", now);
        if (Sync.due(record, now + 1, Sync.COALESCE_MS) || !Sync.due(record, now, 0)
                || !Sync.due(record, now - 1, Sync.INTERVAL_MS)
                || !Sync.due(record, now + 300_000, Sync.INTERVAL_MS)) throw new AssertionError();
        vault.save(record);
        if (!new Vault(this).load().getString("pairing").equals(relay.pairing)) throw new AssertionError();
        vault.clear();
        if (vault.load() != null) throw new AssertionError();
        vault.save(record);
        boolean registered = AppWidgetManager.getInstance(this).getInstalledProviders().stream().anyMatch(
                info -> info.provider.getClassName().equals(RingsWidget.class.getName()));
        if (!registered) throw new AssertionError();
        checkWidgetTimer();
        RemoteViews remote = RingsWidget.views(this, vault.load());
        FrameLayout parent = new FrameLayout(this);
        View widget = remote.apply(this, parent);
        widget.measure(View.MeasureSpec.makeMeasureSpec(856, View.MeasureSpec.EXACTLY),
                View.MeasureSpec.makeMeasureSpec(320, View.MeasureSpec.EXACTLY));
        widget.layout(0, 0, 856, 320);
        Bitmap screen = Bitmap.createBitmap(856, 320, Bitmap.Config.ARGB_8888);
        widget.draw(new Canvas(screen));
        if (screen.getPixel(428, 160) == 0) throw new AssertionError();
        try (FileOutputStream out = openFileOutput("widget.png", MODE_PRIVATE)) {
            screen.compress(Bitmap.CompressFormat.PNG, 100, out);
        }
        parent.addView(widget);
        setContentView(parent);
    }

    private void checkWidgetTimer() {
        RefreshJob.schedule(this);
        if (RefreshJob.widgetTimerExists(this)) throw new AssertionError();
        AppWidgetHost host = new AppWidgetHost(this, 42);
        int id = host.allocateAppWidgetId();
        try {
            ComponentName provider = new ComponentName(this, RingsWidget.class);
            if (!AppWidgetManager.getInstance(this).bindAppWidgetIdIfAllowed(id, provider)) throw new AssertionError();
            Sync.renderLatest(this);
            if (!RefreshJob.widgetTimerExists(this)) throw new AssertionError();
            RefreshJob.cancel(this);
            if (RefreshJob.widgetTimerExists(this)) throw new AssertionError();
            RefreshJob.schedule(this);
            if (!RefreshJob.widgetTimerExists(this)) throw new AssertionError();
        } finally {
            host.deleteAppWidgetId(id);
        }
        new RingsWidget().onDisabled(this);
        if (RefreshJob.widgetTimerExists(this)) throw new AssertionError();
    }
}

package app.quotarings;

import android.app.Activity;
import android.content.Intent;
import android.graphics.Color;
import android.graphics.SurfaceTexture;
import android.hardware.Camera;
import android.os.Bundle;
import android.view.Gravity;
import android.view.TextureView;
import android.view.WindowManager;
import android.widget.FrameLayout;
import android.widget.TextView;
import com.google.zxing.BinaryBitmap;
import com.google.zxing.PlanarYUVLuminanceSource;
import com.google.zxing.ReaderException;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

// One frame at a time. No Play Services dependency or image upload.
@SuppressWarnings("deprecation")
public final class ScanActivity extends Activity implements TextureView.SurfaceTextureListener {
    private final ExecutorService reader = Executors.newSingleThreadExecutor();
    private Camera camera;
    private TextureView surface;
    private TextView hint;
    private boolean active;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        FrameLayout content = new FrameLayout(this);
        surface = new TextureView(this);
        surface.setSurfaceTextureListener(this);
        content.addView(surface);
        hint = new TextView(this);
        hint.setText("将 Mac 配对码放在画面中央");
        hint.setTextSize(17);
        hint.setTextColor(Color.WHITE);
        hint.setBackgroundColor(0xBF101418);
        hint.setGravity(Gravity.CENTER);
        int pad = Math.round(32 * getResources().getDisplayMetrics().density);
        hint.setPadding(pad, pad, pad, pad * 2);
        content.addView(hint, new FrameLayout.LayoutParams(-1, -2, Gravity.BOTTOM));
        setContentView(content);
    }

    @Override protected void onResume() {
        super.onResume();
        active = true;
        if (surface.isAvailable()) start(surface.getSurfaceTexture());
    }

    private void start(SurfaceTexture texture) {
        if (!active || camera != null) return;
        try {
            camera = Camera.open();
            Camera.Parameters parameters = camera.getParameters();
            if (parameters.getSupportedFocusModes().contains(Camera.Parameters.FOCUS_MODE_CONTINUOUS_PICTURE)) {
                parameters.setFocusMode(Camera.Parameters.FOCUS_MODE_CONTINUOUS_PICTURE);
            }
            camera.setParameters(parameters);
            camera.setDisplayOrientation(90);
            camera.setPreviewTexture(texture);
            camera.startPreview();
            next();
        } catch (Exception broken) {
            release();
            setResult(RESULT_FIRST_USER);
            finish();
        }
    }

    static String decode(byte[] frame, int width, int height) throws ReaderException {
        PlanarYUVLuminanceSource source = new PlanarYUVLuminanceSource(
                frame, width, height, 0, 0, width, height, false);
        BinaryBitmap bitmap = new BinaryBitmap(new HybridBinarizer(source));
        return new QRCodeReader().decode(bitmap).getText();
    }

    private void next() {
        if (camera == null || !active) return;
        camera.setOneShotPreviewCallback((bytes, source) -> {
            if (source != camera || !active) return;
            Camera.Size size = source.getParameters().getPreviewSize();
            reader.execute(() -> {
                try {
                    String link = decode(bytes, size.width, size.height);
                    new Relay(link);
                    runOnUiThread(() -> {
                        if (source != camera || !active) return;
                        setResult(RESULT_OK, new Intent().putExtra("link", link));
                        finish();
                    });
                } catch (ReaderException | RuntimeException retry) {
                    runOnUiThread(() -> {
                        if (source != camera || !active) return;
                        if (retry instanceof IllegalArgumentException) hint.setText("请扫描 Quota Rings 配对码");
                        surface.postDelayed(this::next, 120);
                    });
                }
            });
        });
    }

    private void release() {
        if (camera == null) return;
        camera.setPreviewCallback(null);
        camera.stopPreview();
        camera.release();
        camera = null;
    }

    @Override protected void onPause() { active = false; release(); super.onPause(); }
    @Override protected void onDestroy() { reader.shutdownNow(); super.onDestroy(); }
    @Override public void onSurfaceTextureAvailable(SurfaceTexture s, int w, int h) { start(s); }
    @Override public boolean onSurfaceTextureDestroyed(SurfaceTexture s) { release(); return true; }
    @Override public void onSurfaceTextureSizeChanged(SurfaceTexture s, int w, int h) {}
    @Override public void onSurfaceTextureUpdated(SurfaceTexture s) {}
}

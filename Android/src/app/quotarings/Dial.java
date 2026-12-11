package app.quotarings;

import android.content.Context;
import android.graphics.*;
import android.graphics.drawable.Drawable;
import org.json.JSONArray;
import org.json.JSONObject;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;

final class Dial {
    private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Drawable blossom;

    Dial(Context context) {
        blossom = context.getDrawable(R.drawable.blossom);
    }

    Bitmap render(JSONObject snapshot, boolean offline) {
        Bitmap image = Bitmap.createBitmap(856, 320, Bitmap.Config.ARGB_8888);
        Canvas canvas = new Canvas(image);
        canvas.scale(2, 2);
        RectF bounds = new RectF(1, 1, 427, 159);
        paint.setShader(new LinearGradient(12, 0, 245, 230,
                new int[]{0xD45A6265, 0xD02D353A, 0xDA1D2428}, null, Shader.TileMode.CLAMP));
        canvas.drawRoundRect(bounds, 29, 29, paint);
        paint.setStyle(Paint.Style.STROKE);
        paint.setStrokeWidth(1.3f);
        paint.setShader(new LinearGradient(0, 0, 390, 174,
                new int[]{0xB4FFFFFF, 0x1FFFFFFF, 0x14FFFFFF, 0x69FFFFFF}, null, Shader.TileMode.CLAMP));
        canvas.drawRoundRect(bounds, 29, 29, paint);
        paint.setShader(null);
        long now = System.currentTimeMillis() / 1000;
        JSONArray rings = snapshot == null ? null : snapshot.optJSONArray("rings");
        for (int i = 0; i < 4; i++) {
            JSONObject ring = rings == null ? null : rings.optJSONObject(i);
            drawRing(canvas, 61 + i * 102, ring, now, offline);
        }
        String status = "打开 Quota Rings 连接 Mac";
        if (snapshot != null) {
            long sent = snapshot.optLong("sent");
            String when = new SimpleDateFormat(now - sent > 86400 ? "MM-dd HH:mm" : "HH:mm",
                    Locale.getDefault()).format(new Date(sent * 1000));
            status = (offline ? "离线缓存" : now - sent > 1800 ? "上次同步" : "最近同步") + "   " + when;
        }
        text(canvas, status, 214, 140, 13, 0xCCFFFFFF);
        return image;
    }

    private void drawRing(Canvas c, int x, JSONObject r, long now, boolean offline) {
        paint.setStyle(Paint.Style.STROKE);
        paint.setStrokeWidth(5.8f);
        paint.setStrokeCap(Paint.Cap.ROUND);
        paint.setColor(0x33FFFFFF);
        c.drawCircle(x, 55, 27, paint);
        if (r == null || !r.has("level") || !r.has("time")) {
            text(c, "—", x, 109, 17, 0x88FFFFFF);
            return;
        }
        float level = (float) r.optDouble("level");
        boolean expired = r.optLong("reset", Long.MAX_VALUE) <= now;
        boolean stale = offline || expired || now - r.optLong("time") > 1200;
        paint.setColor(level > .2 ? 0xFF40DE70 : level > .1 ? 0xFFFFCC30 : 0xFFFF534B);
        if (stale) paint.setAlpha(120);
        if (level > 0) c.drawArc(x - 27, 28, x + 27, 82, -90, 360 * level, false, paint);
        c.save();
        c.translate(x, 55);
        logo(c, r.optString("icon"));
        c.restore();
        String label = expired ? "待更新" : value(r, level);
        text(c, label, x, 109, label.length() > 7 ? 13 : 17, stale ? 0xABFFFFFF : Color.WHITE);
    }

    private String value(JSONObject r, float level) {
        if (r.has("amount")) {
            double amount = r.optDouble("amount");
            String unit = "CNY".equals(r.optString("unit")) ? "¥" : "$";
            if (Math.abs(amount) >= 10000) return unit + String.format(Locale.US, "%.1fk", amount / 1000);
            return unit + String.format(Locale.US, "%.2f", amount);
        }
        if (level > .99f && level < 1) return ">99%";
        if (level > 0 && level < .01f) return "<1%";
        return Math.round(level * 100) + "%";
    }

    private void text(Canvas c, String value, int x, int y, int size, int color) {
        paint.setStyle(Paint.Style.FILL);
        paint.setColor(color);
        paint.setTextAlign(Paint.Align.CENTER);
        paint.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        paint.setTextSize(size);
        if (x != 214 && paint.measureText(value) > 94) paint.setTextSize(94 * size / paint.measureText(value));
        c.drawText(value, x, y, paint);
    }

    private void logo(Canvas c, String name) {
        paint.setColor(Color.WHITE);
        paint.setStyle(Paint.Style.FILL);
        paint.setStrokeWidth(2.7f);
        switch (name) {
            case "codex":
                blossom.setBounds(-32, -32, 32, 32);
                blossom.draw(c);
                break;
            case "gemini":
                Path star = new Path();
                star.moveTo(0, -14);
                star.cubicTo(2, -5, 5, -2, 14, 0);
                star.cubicTo(5, 2, 2, 5, 0, 14);
                star.cubicTo(-2, 5, -5, 2, -14, 0);
                star.cubicTo(-5, -2, -2, -5, 0, -14);
                c.drawPath(star, paint);
                break;
            case "partner":
            case "claude":
                for (int i = 0; i < 12; i++) {
                    c.rotate(i % 3 == 0 ? 34 : 28);
                    c.drawLine(0, 0, 0, i % 2 == 0 ? 12 : 10.5f, paint);
                }
                break;
            case "deepseek":
                paint.setStyle(Paint.Style.STROKE);
                for (int y = -6; y <= 6; y += 6) {
                    Path wave = new Path();
                    wave.moveTo(-12, y);
                    wave.cubicTo(-5, y - 8, 5, y + 8, 12, y);
                    c.drawPath(wave, paint);
                }
                break;
            case "openRouter":
                c.drawLine(-12, 0, -4, 0, paint);
                for (int y : new int[]{-8, 8}) {
                    c.drawLine(-4, 0, 4, y, paint);
                    c.drawLine(4, y, 12, y, paint);
                    c.drawLine(8, y - 4, 12, y, paint);
                    c.drawLine(8, y + 4, 12, y, paint);
                }
                break;
            default:
                c.drawLines(new float[]{0,-9,-9,7, -9,7,9,7, 9,7,0,-9}, paint);
                c.drawCircle(0, -9, 4, paint);
                c.drawCircle(-9, 7, 4, paint);
                c.drawCircle(9, 7, 4, paint);
        }
    }
}

package app.quotarings;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.util.Arrays;
import java.util.Base64;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import javax.crypto.Cipher;
import javax.crypto.spec.IvParameterSpec;
import javax.crypto.spec.SecretKeySpec;
import javax.net.ssl.HttpsURLConnection;

final class Relay {
    static final String PREFIX = "scriptable:///run/QuotaRingsGo?link=";
    private static final Pattern LINK = Pattern.compile("([a-f0-9]{32})\\.([a-f0-9]{64})(?:\\.([a-f0-9]{32}))?");
    private static final String HOST = "https://ntfy.sh/";
    final String channel;
    final String pairing;
    private final byte[] key = new byte[32];
    private final String challenge;

    Relay(String input) {
        String text = input.trim();
        if (text.startsWith(PREFIX)) text = text.substring(PREFIX.length());
        Matcher match = LINK.matcher(text);
        if (!match.matches()) throw new IllegalArgumentException("Invalid pairing code");
        channel = match.group(1);
        pairing = channel + "." + match.group(2);
        challenge = match.group(3);
        String hex = match.group(2);
        for (int i = 0; i < key.length; i++) {
            key[i] = (byte) Integer.parseInt(hex.substring(i * 2, i * 2 + 2), 16);
        }
    }

    JSONObject read(long previous) throws Exception {
        if (challenge != null) {
            String join = "join1." + challenge;
            JSONObject response = request("qrg_join_" + channel, join);
            if (!join.equals(response.optString("message"))) throw new IOException();
        }
        int attempts = challenge == null ? 1 : 7;
        for (int i = 0; i < attempts; i++) {
            if (challenge != null) Thread.sleep(2000);
            try {
                JSONObject envelope = request("qrg_" + channel, null);
                return decrypt(envelope, previous);
            } catch (IOException e) {
                if (i == attempts - 1) throw e;
            }
        }
        throw new IOException();
    }

    private JSONObject request(String topic, String body) throws Exception {
        String suffix = body == null ? "/json?poll=1&since=latest" : "";
        HttpsURLConnection conn = (HttpsURLConnection) new URL(HOST + topic + suffix).openConnection();
        try {
            conn.setInstanceFollowRedirects(false);
            conn.setUseCaches(false);
            conn.setConnectTimeout(6000);
            conn.setReadTimeout(7000);
            conn.setRequestProperty("Cache-Control", "no-cache");
            if (body != null) {
                conn.setRequestMethod("POST");
                conn.setDoOutput(true);
                conn.setRequestProperty("Content-Type", "text/plain");
                conn.setRequestProperty("Firebase", "no");
                try (OutputStream out = conn.getOutputStream()) {
                    out.write(body.getBytes(StandardCharsets.US_ASCII));
                }
            }
            int code = conn.getResponseCode();
            if (code == 429) throw new IllegalStateException("Rate limited");
            if (code != 200) throw new IOException();
            ByteArrayOutputStream bytes = new ByteArrayOutputStream();
            try (InputStream in = conn.getInputStream()) {
                byte[] buffer = new byte[1024];
                for (int n; (n = in.read(buffer)) != -1;) {
                    if (bytes.size() + n > 8192) throw new IOException();
                    bytes.write(buffer, 0, n);
                }
            }
            if (bytes.size() == 0) throw new IOException();
            JSONObject response = new JSONObject(bytes.toString("UTF-8"));
            if (!topic.equals(response.optString("topic")) || !"message".equals(response.optString("event"))) {
                throw new IOException();
            }
            return response;
        } finally {
            conn.disconnect();
        }
    }

    JSONObject decrypt(JSONObject envelope, long previous) throws Exception {
        String message = envelope.getString("message");
        if (!("qrg_" + channel).equals(envelope.optString("topic"))
                || !"message".equals(envelope.optString("event"))
                || !message.startsWith("qrg1.") || message.length() > 4000) throw new IOException();
        byte[] sealed = Base64.getDecoder().decode(message.substring(5));
        if (sealed.length < 29) throw new GeneralSecurityException();
        Cipher cipher;
        try {
            cipher = Cipher.getInstance("ChaCha20-Poly1305");
        } catch (GeneralSecurityException unavailable) {
            cipher = Cipher.getInstance("ChaCha20/Poly1305/NoPadding");
        }
        cipher.init(Cipher.DECRYPT_MODE, new SecretKeySpec(key, "ChaCha20"),
                new IvParameterSpec(Arrays.copyOf(sealed, 12)));
        byte[] plain = cipher.doFinal(sealed, 12, sealed.length - 12);
        JSONObject data = new JSONObject(new String(plain, StandardCharsets.UTF_8));
        long sent = data.getLong("sent");
        JSONArray rings = data.getJSONArray("rings");
        if (data.getInt("version") != 1 || sent <= 0 || sent < previous
                || sent > System.currentTimeMillis() / 1000 + 300 || rings.length() != 4) {
            throw new GeneralSecurityException();
        }
        for (int i = 0; i < 4; i++) {
            JSONObject ring = rings.getJSONObject(i);
            if (!ring.getString("icon").matches("codex|gemini|partner|claude|gateway|openRouter|deepseek")) {
                throw new GeneralSecurityException();
            }
            if (ring.has("level")) {
                double level = ring.getDouble("level");
                if (!Double.isFinite(level) || level < 0 || level > 1 || ring.getLong("time") < 1) {
                    throw new GeneralSecurityException();
                }
            }
            if (ring.has("amount") && (!Double.isFinite(ring.getDouble("amount"))
                    || !ring.getString("unit").matches("USD|CNY"))) throw new GeneralSecurityException();
        }
        return data;
    }
}

package app.quotarings;

import android.app.PendingIntent;
import android.appwidget.AppWidgetManager;
import android.appwidget.AppWidgetProvider;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.widget.RemoteViews;
import org.json.JSONObject;

public final class RingsWidget extends AppWidgetProvider {
    @Override public void onReceive(Context context, Intent intent) {
        if (RefreshJob.TICK.equals(intent.getAction())) {
            RefreshJob.requestWidgetUpdate(context);
            return;
        }
        super.onReceive(context, intent);
    }

    @Override public void onDisabled(Context context) {
        RefreshJob.cancelWidgetUpdates(context);
    }

    static boolean installed(Context context) {
        return AppWidgetManager.getInstance(context)
                .getAppWidgetIds(new ComponentName(context, RingsWidget.class)).length > 0;
    }

    @Override public void onUpdate(Context context, AppWidgetManager manager, int[] widgets) {
        PendingResult pending = goAsync();
        Sync.updateWidget(context, pending::finish);
    }

    static RemoteViews views(Context context, JSONObject record) {
        RemoteViews views = new RemoteViews(context.getPackageName(), R.layout.widget);
        JSONObject snapshot = record == null ? null : record.optJSONObject("snapshot");
        boolean offline = record != null && record.optBoolean("offline");
        views.setImageViewBitmap(R.id.dial, new Dial(context).render(snapshot, offline));
        Intent intent = new Intent(context, MainActivity.class);
        views.setOnClickPendingIntent(R.id.dial, PendingIntent.getActivity(context, 0, intent,
                PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT));
        return views;
    }

    static void render(Context context, JSONObject record) {
        if (!installed(context)) return;
        AppWidgetManager.getInstance(context).updateAppWidget(
                new ComponentName(context, RingsWidget.class), views(context, record));
    }
}

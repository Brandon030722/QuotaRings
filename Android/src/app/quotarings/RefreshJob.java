package app.quotarings;

import android.app.AlarmManager;
import android.app.PendingIntent;
import android.app.job.JobInfo;
import android.app.job.JobParameters;
import android.app.job.JobScheduler;
import android.app.job.JobService;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.os.SystemClock;
import java.util.concurrent.Future;

public final class RefreshJob extends JobService {
    static final String TICK = "app.quotarings.WIDGET_TICK";
    private static final int PERIODIC = 3671;
    private static final int WIDGET = 3672;
    private Future<?> current;
    private JobParameters running;

    static synchronized void schedule(Context context) {
        JobScheduler scheduler = context.getSystemService(JobScheduler.class);
        if (scheduler.getPendingJob(PERIODIC) == null) {
            scheduler.schedule(new JobInfo.Builder(PERIODIC, new ComponentName(context, RefreshJob.class))
                    .setPeriodic(15 * 60_000L)
                    .setPersisted(true)
                    .build());
        }
        if (!RingsWidget.installed(context) || widgetTimerExists(context)) return;
        // Only a placed widget needs the faster timer. Let Android batch ticks and sleep normally.
        context.getSystemService(AlarmManager.class).setInexactRepeating(AlarmManager.ELAPSED_REALTIME,
                SystemClock.elapsedRealtime() + Sync.INTERVAL_MS, Sync.INTERVAL_MS, tick(context, 0));
    }

    private static PendingIntent tick(Context context, int flags) {
        Intent intent = new Intent(context, RingsWidget.class).setAction(TICK);
        return PendingIntent.getBroadcast(context, WIDGET, intent, PendingIntent.FLAG_IMMUTABLE | flags);
    }

    static boolean widgetTimerExists(Context context) {
        return tick(context, PendingIntent.FLAG_NO_CREATE) != null;
    }

    static synchronized void requestWidgetUpdate(Context context) {
        if (!widgetTimerExists(context) || !RingsWidget.installed(context)) return;
        JobScheduler scheduler = context.getSystemService(JobScheduler.class);
        if (scheduler.getPendingJob(WIDGET) == null) {
            scheduler.schedule(new JobInfo.Builder(WIDGET, new ComponentName(context, RefreshJob.class))
                    .setMinimumLatency(0)
                    .build());
        }
    }

    static synchronized void cancelWidgetUpdates(Context context) {
        PendingIntent operation = tick(context, PendingIntent.FLAG_NO_CREATE);
        if (operation != null) {
            context.getSystemService(AlarmManager.class).cancel(operation);
            operation.cancel();
        }
        context.getSystemService(JobScheduler.class).cancel(WIDGET);
    }

    static synchronized void cancel(Context context) {
        cancelWidgetUpdates(context);
        context.getSystemService(JobScheduler.class).cancel(PERIODIC);
    }

    @Override public boolean onStartJob(JobParameters parameters) {
        if (running != null) return false;
        running = parameters;
        current = Sync.refresh(this, null, Sync.INTERVAL_MS - Sync.COALESCE_MS, (data, message) -> {
            if (running != parameters) return;
            running = null;
            current = null;
            jobFinished(parameters, false);
        });
        return true;
    }

    @Override public boolean onStopJob(JobParameters parameters) {
        if (running == null || running.getJobId() != parameters.getJobId()) return false;
        running = null;
        if (current != null) current.cancel(true);
        current = null;
        return false;
    }
}

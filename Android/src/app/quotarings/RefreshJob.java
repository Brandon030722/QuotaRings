package app.quotarings;

import android.app.job.JobInfo;
import android.app.job.JobParameters;
import android.app.job.JobScheduler;
import android.app.job.JobService;
import android.content.ComponentName;
import android.content.Context;
import java.util.concurrent.Future;

public final class RefreshJob extends JobService {
    private static final int JOB = 3671;
    private Future<?> current;

    static void schedule(Context context) {
        JobScheduler scheduler = context.getSystemService(JobScheduler.class);
        if (scheduler.getPendingJob(JOB) != null) return;
        scheduler.schedule(new JobInfo.Builder(JOB, new ComponentName(context, RefreshJob.class))
                .setPeriodic(15 * 60_000L)
                .setPersisted(true)
                .build());
    }

    static void cancel(Context context) {
        context.getSystemService(JobScheduler.class).cancel(JOB);
    }

    @Override public boolean onStartJob(JobParameters parameters) {
        current = Sync.refresh(this, null, (data, message) -> {
            if (current != null) jobFinished(parameters, false);
            current = null;
        });
        return true;
    }

    @Override public boolean onStopJob(JobParameters parameters) {
        if (current != null) current.cancel(true);
        current = null;
        return false;
    }
}

package io.github.synthmania89.athenaeum

import android.app.Notification
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager

/** Lets the downloads go on with the app closed or the screen off, and shows how far they are. The work is in [Offline]. */
class DownloadService : Service() {
    private lateinit var wake: PowerManager.WakeLock

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        running = this
        wake = getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "Athenaeum:downloads").apply { setReferenceCounted(false) }
        wake.acquire(4 * 3600_000L)
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        val n = notification(this, title, share)
        try { if (Build.VERSION.SDK_INT >= 29) startForeground(ID, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC) else startForeground(ID, n) } catch (_: IllegalStateException) { }
        if (finished) end()
        return START_NOT_STICKY
    }

    /** Android 15 gives a few hours a day to this kind of work. What is left goes on when the app opens again. */
    override fun onTimeout(startId: Int, fgsType: Int) = end()

    private fun end() { stopForeground(STOP_FOREGROUND_REMOVE); stopSelf() }

    override fun onDestroy() {
        running = null
        if (wake.isHeld) wake.release()
        super.onDestroy()
    }

    companion object {
        const val CHANNEL = "downloads"
        private const val ID = 2
        private val main = Handler(Looper.getMainLooper())
        private var running: DownloadService? = null
        @Volatile private var finished = false
        @Volatile private var title = ""
        @Volatile private var share = 0.0

        fun show(context: Context, what: String, how: Double) {
            finished = false; title = what; share = how
            main.post { if (running != null) context.getSystemService(NotificationManager::class.java).notify(ID, notification(context, what, how)) }
        }

        fun done(context: Context) { finished = true; main.post { if (finished) running?.end() } }

        private fun notification(c: Context, what: String, how: Double): Notification = Notification.Builder(c, CHANNEL)
            .setSmallIcon(R.drawable.ic_owl).setContentTitle(what.ifBlank { c.getString(R.string.app_name) }).setContentText(c.getString(R.string.keeping))
            .setProgress(100, (how * 100).toInt(), how <= 0.0).setOngoing(true).setOnlyAlertOnce(true).setShowWhen(false).setCategory(Notification.CATEGORY_PROGRESS)
            .setContentIntent(PendingIntent.getActivity(c, 0, Intent(c, MainActivity::class.java).setFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP), PendingIntent.FLAG_IMMUTABLE)).build()
    }
}

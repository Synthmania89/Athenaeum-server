package io.github.synthmania89.athenaeum

import android.app.Notification
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.ServiceInfo
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.drawable.Icon
import android.media.AudioManager
import android.media.MediaMetadata
import android.media.session.MediaSession
import android.media.session.PlaybackState
import android.net.wifi.WifiManager
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager
import android.os.SystemClock
import android.webkit.CookieManager
import java.net.HttpURLConnection
import java.net.URL
import kotlin.concurrent.thread

/** What the page plays, as it tells the app. Times in seconds. */
data class NowPlaying(
    val id: Int, val title: String, val author: String, val album: String, val cover: String?, val playing: Boolean,
    val position: Double, val duration: Double, val rate: Float, val chapter: String?, val chapters: Boolean,
) {
    val at: Long = SystemClock.elapsedRealtime()
}

/** Between the page (which plays the sound) and the service (which shows it to Android). */
object Playback {
    var now: NowPlaying? = null
        private set
    /** Set by the activity: "play", "pause", "seek", "skip", "chapter", "close". */
    var command: ((name: String, value: Double) -> Unit)? = null
    internal var service: PlaybackService? = null

    fun update(context: Context, next: NowPlaying?) {
        val before = now
        now = next
        // One sound at a time: the page and the car take turns.
        if (next?.playing == true && before?.playing != true) CarService.quiet()
        if (before?.playing == true && next?.playing != true) BookWidget.tell(context)
        val running = service
        if (running != null) { running.refresh(); return }
        // Started when the sound starts, always from the open app: Android refuses it from the background.
        if (next != null && next.playing && before?.playing != true) try {
            context.startForegroundService(Intent(context, PlaybackService::class.java))
        } catch (_: IllegalStateException) { }
    }
}

/**
 * Keeps the sound alive with the screen off, and gives Android its media controls: notification, lock screen,
 * headset and car buttons. The sound itself is played by the page.
 */
class PlaybackService : Service() {
    private lateinit var session: MediaSession
    private lateinit var wake: PowerManager.WakeLock
    private lateinit var wifi: WifiManager.WifiLock
    private val main = Handler(Looper.getMainLooper())
    private var coverUrl: String? = null
    private var cover: Bitmap? = null
    private val giveUp = Runnable { stopNow() }

    private val unplugged = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) = send("pause")
    }

    override fun onBind(intent: Intent?): IBinder? = null
    private fun send(name: String, value: Double = 0.0) { Playback.command?.invoke(name, value) }

    override fun onCreate() {
        super.onCreate()
        Playback.service = this
        session = MediaSession(this, "Athenaeum").apply {
            setCallback(object : MediaSession.Callback() {
                override fun onPlay() = send("play")
                override fun onPause() = send("pause")
                override fun onStop() = send("pause")
                override fun onSeekTo(pos: Long) = send("seek", pos / 1000.0)
                override fun onFastForward() = send("skip", 30.0)
                override fun onRewind() = send("skip", -30.0)
                override fun onSkipToNext() = if (Playback.now?.chapters == true) send("chapter", 1.0) else send("skip", 30.0)
                override fun onSkipToPrevious() = if (Playback.now?.chapters == true) send("chapter", -1.0) else send("skip", -30.0)
                override fun onCustomAction(action: String, extras: Bundle?) = send("skip", if (action == BACK) -30.0 else 30.0)
            })
            setSessionActivity(openApp())
            isActive = true
        }
        wake = getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "Athenaeum:playback").apply { setReferenceCounted(false) }
        @Suppress("DEPRECATION")
        wifi = applicationContext.getSystemService(WifiManager::class.java).createWifiLock(WifiManager.WIFI_MODE_FULL_HIGH_PERF, "Athenaeum:playback").apply { setReferenceCounted(false) }
        // Headphones pulled out: silence, not the loudspeaker.
        registerReceiver(unplugged, IntentFilter(AudioManager.ACTION_AUDIO_BECOMING_NOISY))
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            BACK -> send("skip", -30.0)
            FORWARD -> send("skip", 30.0)
            PLAY -> send("play")
            PAUSE -> send("pause")
            STOP -> { send("pause"); stopNow(); return START_NOT_STICKY }
        }
        show()
        return START_NOT_STICKY
    }

    /** The app was swiped away: the page is gone, and the sound with it. */
    override fun onTaskRemoved(rootIntent: Intent?) = stopNow()

    override fun onDestroy() {
        Playback.service = null
        main.removeCallbacks(giveUp)
        unregisterReceiver(unplugged)
        session.release()
        if (wake.isHeld) wake.release()
        if (wifi.isHeld) wifi.release()
        super.onDestroy()
    }

    private fun stopNow() {
        stopForeground(STOP_FOREGROUND_REMOVE)
        stopSelf()
    }

    internal fun refresh() { if (Playback.now == null) stopNow() else show() }

    private fun show() {
        val now = Playback.now
        if (now == null) {
            // Android wants a notification within seconds of the start, even to stop at once.
            startForegroundNow(Notification.Builder(this, CHANNEL).setSmallIcon(R.drawable.ic_owl).setContentTitle(getString(R.string.app_name)).build())
            stopNow()
            return
        }
        loadCover(now.cover)
        session.setMetadata(MediaMetadata.Builder()
            .putString(MediaMetadata.METADATA_KEY_TITLE, now.chapter ?: now.title)
            .putString(MediaMetadata.METADATA_KEY_ARTIST, if (now.chapter != null) now.title else now.author)
            .putString(MediaMetadata.METADATA_KEY_ALBUM, now.album)
            .putLong(MediaMetadata.METADATA_KEY_DURATION, (now.duration * 1000).toLong())
            .apply { cover?.let { putBitmap(MediaMetadata.METADATA_KEY_ALBUM_ART, it) } }.build())
        session.setPlaybackState(PlaybackState.Builder()
            .setState(if (now.playing) PlaybackState.STATE_PLAYING else PlaybackState.STATE_PAUSED, (now.position * 1000).toLong(), if (now.playing) now.rate else 0f, now.at)
            .setActions(PlaybackState.ACTION_PLAY or PlaybackState.ACTION_PAUSE or PlaybackState.ACTION_PLAY_PAUSE or PlaybackState.ACTION_STOP or PlaybackState.ACTION_SEEK_TO or
                PlaybackState.ACTION_FAST_FORWARD or PlaybackState.ACTION_REWIND or
                (if (now.chapters) PlaybackState.ACTION_SKIP_TO_NEXT or PlaybackState.ACTION_SKIP_TO_PREVIOUS else 0))
            .addCustomAction(BACK, getString(R.string.back30), R.drawable.ic_back30)
            .addCustomAction(FORWARD, getString(R.string.forward30), R.drawable.ic_forward30).build())
        startForegroundNow(notification(now))

        main.removeCallbacks(giveUp)
        if (now.playing) { wake.acquire(6 * 3600_000L); wifi.acquire() }
        else {
            if (wake.isHeld) wake.release()
            if (wifi.isHeld) wifi.release()
            // Paused for ten minutes: the controls go away, the book stays where it is.
            main.postDelayed(giveUp, 10 * 60_000L)
        }
    }

    private fun startForegroundNow(n: Notification) = try {
        if (Build.VERSION.SDK_INT >= 29) startForeground(ID, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK) else startForeground(ID, n)
    } catch (_: IllegalStateException) { getSystemService(NotificationManager::class.java).notify(ID, n) }

    private fun openApp() = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java).setFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP), PendingIntent.FLAG_IMMUTABLE)

    private fun button(action: String, icon: Int, label: Int): Notification.Action =
        Notification.Action.Builder(Icon.createWithResource(this, icon), getString(label),
            PendingIntent.getService(this, action.hashCode(), Intent(this, PlaybackService::class.java).setAction(action), PendingIntent.FLAG_IMMUTABLE)).build()

    private fun notification(now: NowPlaying): Notification = Notification.Builder(this, CHANNEL)
        .setSmallIcon(R.drawable.ic_owl).setLargeIcon(cover)
        .setContentTitle(now.chapter ?: now.title).setContentText(if (now.chapter != null) now.title else now.author)
        .setContentIntent(openApp()).setDeleteIntent(PendingIntent.getService(this, STOP.hashCode(), Intent(this, PlaybackService::class.java).setAction(STOP), PendingIntent.FLAG_IMMUTABLE))
        .setVisibility(Notification.VISIBILITY_PUBLIC).setCategory(Notification.CATEGORY_TRANSPORT).setOngoing(now.playing).setShowWhen(false)
        .addAction(button(BACK, R.drawable.ic_back30, R.string.back30))
        .addAction(if (now.playing) button(PAUSE, R.drawable.ic_pause, R.string.pause) else button(PLAY, R.drawable.ic_play, R.string.play))
        .addAction(button(FORWARD, R.drawable.ic_forward30, R.string.forward30))
        .setStyle(Notification.MediaStyle().setMediaSession(session.sessionToken).setShowActionsInCompactView(0, 1, 2)).build()

    /** The cover, with the page's own cookie: pictures are for signed-in people. */
    private fun loadCover(url: String?) {
        if (url == coverUrl) return
        coverUrl = url; cover = null
        if (url == null) return
        thread {
            val picture = Offline.file(url)?.let { BitmapFactory.decodeFile(it.path) } ?: try {
                (URL(url).openConnection() as HttpURLConnection).run {
                    connectTimeout = 8000; readTimeout = 8000
                    CookieManager.getInstance().getCookie(url)?.let { setRequestProperty("Cookie", it) }
                    inputStream.use { BitmapFactory.decodeStream(it) }
                }
            } catch (_: Exception) { null }
            main.post { if (picture != null && coverUrl == url && Playback.service === this) { cover = picture; if (Playback.now != null) show() } }
        }
    }

    companion object {
        const val CHANNEL = "playback"
        private const val ID = 1
        private const val BACK = "back30"
        private const val FORWARD = "forward30"
        private const val PLAY = "play"
        private const val PAUSE = "pause"
        private const val STOP = "stop"
    }
}

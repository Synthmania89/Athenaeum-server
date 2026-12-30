package io.github.synthmania89.athenaeum

import android.app.Notification
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.ServiceInfo
import android.media.AudioAttributes
import android.media.AudioFocusRequest
import android.media.AudioManager
import android.media.MediaDescription
import android.media.MediaMetadata
import android.media.MediaPlayer
import android.media.browse.MediaBrowser.MediaItem
import android.media.session.MediaSession
import android.media.session.PlaybackState
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.PowerManager
import android.os.SystemClock
import android.service.media.MediaBrowserService
import android.webkit.CookieManager
import org.json.JSONArray
import org.json.JSONException
import org.json.JSONObject
import java.io.IOException
import java.net.URLEncoder
import java.util.concurrent.Executors

/**
 * Audiobooks and podcasts in the car (Android Auto), with the phone in a pocket and no page open: a short list to choose from, big buttons, the voice. This one
 * plays the sound by itself, from the device when the book is kept there. When it begins, the page is quiet, and the other way round.
 */
class CarService : MediaBrowserService() {
    private lateinit var session: MediaSession
    private lateinit var audio: AudioManager
    private lateinit var focus: AudioFocusRequest
    private val main = Handler(Looper.getMainLooper())
    private val work = Executors.newFixedThreadPool(2)
    /** One after the other: a place never overtakes the next one. */
    private val saver = Executors.newSingleThreadExecutor()

    private var book: Book? = null
    private var player: MediaPlayer? = null
    private var track = 0
    /** The player has its file, and can say where it is. */
    private var ready = false
    /** Somebody wants to hear it, even while it is still on its way. */
    private var on = false
    private var resume = false
    private var error: String? = null
    private var turn = 0
    private var rate = 1f
    private var saved = 0.0
    private var spent = 0L
    private var since = 0L

    private val unplugged = object : BroadcastReceiver() { override fun onReceive(context: Context, intent: Intent) = pause() }
    private val tick = object : Runnable { override fun run() { save(); main.postDelayed(this, 15_000) } }
    private val giveUp = Runnable { stopForeground(STOP_FOREGROUND_REMOVE); stopSelf() }

    override fun onCreate() {
        super.onCreate(); running = this; Offline.init(this)
        if (Offline.ready.not()) House.server(this)?.let { Offline.use(it, null) }
        audio = getSystemService(AudioManager::class.java)
        rate = getSharedPreferences("car", MODE_PRIVATE).getFloat("rate", 1f)
        val sound = AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_SPEECH).build()
        focus = AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN).setAudioAttributes(sound).setWillPauseWhenDucked(true).setOnAudioFocusChangeListener({
            when (it) {
                AudioManager.AUDIOFOCUS_GAIN -> if (resume) { resume = false; play() }
                // Words that go on under other words are lost: a book waits, where music would only go down.
                AudioManager.AUDIOFOCUS_LOSS_TRANSIENT, AudioManager.AUDIOFOCUS_LOSS_TRANSIENT_CAN_DUCK -> { val was = on; pause(); resume = was }
                AudioManager.AUDIOFOCUS_LOSS -> pause()
            }
        }, main).build()
        session = MediaSession(this, "Athenaeum car").apply {
            setCallback(object : MediaSession.Callback() {
                override fun onPlay() { if (book == null) latest(true) else play() }
                override fun onPrepare() { if (book == null) latest(false) }
                override fun onPause() = pause()
                override fun onStop() { pause(); main.post(giveUp) }
                override fun onSeekTo(pos: Long) = seek(pos / 1000.0)
                override fun onFastForward() = seek(position() + 30)
                override fun onRewind() = seek(position() - 30)
                override fun onSkipToNext() = chapter(1)
                override fun onSkipToPrevious() = chapter(-1)
                override fun onPlayFromMediaId(mediaId: String, extras: Bundle?) { open(mediaId.substringAfter('/').toIntOrNull() ?: return, true) }
                override fun onPrepareFromMediaId(mediaId: String, extras: Bundle?) { open(mediaId.substringAfter('/').toIntOrNull() ?: return, false) }
                override fun onPlayFromSearch(query: String?, extras: Bundle?) = find(query)
                override fun onCustomAction(action: String, extras: Bundle?) { when (action) { BACK -> seek(position() - 30); FORWARD -> seek(position() + 30); SPEED -> faster() } }
            }, main)
            setSessionActivity(PendingIntent.getActivity(this@CarService, 0, Intent(this@CarService, MainActivity::class.java).setFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP), PendingIntent.FLAG_IMMUTABLE))
            isActive = true
        }
        sessionToken = session.sessionToken
        registerReceiver(unplugged, IntentFilter(AudioManager.ACTION_AUDIO_BECOMING_NOISY))
        show()
    }

    override fun onDestroy() {
        save(); running = null; main.removeCallbacksAndMessages(null)
        unregisterReceiver(unplugged); audio.abandonAudioFocusRequest(focus)
        player?.release(); session.release(); work.shutdown(); saver.shutdown()
        super.onDestroy()
    }

    // ------------------------------------------------------------------ what there is to choose from

    override fun onGetRoot(client: String, uid: Int, hints: Bundle?): BrowserRoot? {
        if (!House.trusts(this, client, uid)) return null
        // What the page plays is what one goes on with in the car.
        if (book == null) Playback.now?.let { open(it.id, false) }
        return BrowserRoot(ROOT, Bundle().apply {
            putBoolean("android.media.browse.CONTENT_STYLE_SUPPORTED", true)
            putInt("android.media.browse.CONTENT_STYLE_BROWSABLE_HINT", 1); putInt("android.media.browse.CONTENT_STYLE_PLAYABLE_HINT", 2)
        })
    }

    override fun onLoadChildren(parent: String, result: Result<MutableList<MediaItem>>) {
        result.detach()
        work.execute { val list = try { children(parent) } catch (_: IOException) { null } catch (_: JSONException) { null }; main.post { result.sendResult((list ?: emptyList()).toMutableList()) } }
    }
    override fun onLoadItem(itemId: String, result: Result<MediaItem>) {
        result.detach()
        work.execute { val b = try { House.book(this, itemId.substringAfter('/').toInt()) } catch (_: Exception) { null }; main.post { result.sendResult(b?.let { playable(it.id, it.title, it.author, it.cover, 0.0) }) } }
    }

    private fun children(parent: String): List<MediaItem> = when {
        parent == ROOT -> listOfNotNull(folder("now", R.string.car_now), folder("next", R.string.car_next), folder("all", R.string.car_all), if (keptBooks().isNotEmpty()) folder("kept", R.string.downloads) else null)
        parent == "kept" -> keptBooks()
        parent == "now" || parent == "next" -> try {
            val list = JSONObject(House.get(this, "api/home")).optJSONArray(if (parent == "now") "continueItems" else "upNext") ?: JSONArray()
            list.objects().filter { it.getJSONObject("item").optString("format") == "audio" }.take(30).map(::entry)
        } catch (e: IOException) { if (parent == "now") keptBooks() else throw e }
        parent == "all" -> JSONArray(House.get(this, "api/libraries")).objects().map { it.getJSONObject("library") }.filter { it.optString("kind") in listOf("audiobook", "podcast") }
            .map { MediaItem(MediaDescription.Builder().setMediaId("lib/${it.getInt("id")}").setTitle(it.optString("name")).build(), MediaItem.FLAG_BROWSABLE) }
        parent.startsWith("lib/") -> (1..4).asSequence().map { page -> JSONObject(House.get(this, "api/libraries/${parent.substringAfter('/').toInt()}/series?sort=name&page=$page&pageSize=100")).optJSONArray("items")?.objects() ?: emptyList() }.takeWhile { it.isNotEmpty() }.flatten()
            .map { s ->
                val cover = s.text("cover"); val one = s.optInt("itemId")
                if (one > 0) playable(one, s.optString("name"), s.text("authors") ?: "", cover, s.optDouble("readPercent", 0.0))
                else MediaItem(MediaDescription.Builder().setMediaId("series/${s.getInt("id")}").setTitle(s.optString("name")).setSubtitle(s.text("authors")).setIconUri(CoverProvider.of(this, cover)).build(), MediaItem.FLAG_BROWSABLE)
            }.toList()
        parent.startsWith("series/") -> JSONObject(House.get(this, "api/series/${parent.substringAfter('/').toInt()}")).let { s -> (s.optJSONArray("items") ?: JSONArray()).objects().filter { it.optString("format") == "audio" }.take(300).map { i -> card(i, s.optString("name"), s.text("cover")) } }
        else -> emptyList()
    }
    private fun keptBooks() = Offline.audio().map { (id, title, author, cover) -> playable(id, title, author, cover, 0.0) }
    private fun entry(e: JSONObject) = card(e.getJSONObject("item"), e.optString("seriesName"), e.text("seriesCover"), e.text("authors"))
    private fun card(i: JSONObject, series: String, seriesCover: String?, authors: String? = null): MediaItem {
        val p = i.optJSONObject("progress"); val title = i.text("title") ?: listOfNotNull(series, i.text("numberLabel")).joinToString(" ")
        return playable(i.getInt("id"), title, if (title == series) authors.orEmpty() else series, House.key(i, seriesCover), if (p == null) 0.0 else if (p.optBoolean("finished")) 1.0 else p.optDouble("percent", 0.0))
    }
    private fun folder(id: String, name: Int) = MediaItem(MediaDescription.Builder().setMediaId(id).setTitle(getString(name)).build(), MediaItem.FLAG_BROWSABLE)
    private fun playable(id: Int, title: String, by: String, cover: String?, done: Double) = MediaItem(MediaDescription.Builder().setMediaId("item/$id").setTitle(title).setSubtitle(by).setIconUri(CoverProvider.of(this, cover))
        .setExtras(Bundle().apply { putInt("android.media.extra.PLAYBACK_STATUS", if (done >= 0.985) 2 else if (done > 0) 1 else 0); putDouble("androidx.media.MediaItem.Extras.COMPLETION_PERCENTAGE", done.coerceIn(0.0, 1.0)) }).build(), MediaItem.FLAG_PLAYABLE)
    private fun JSONArray.objects() = (0 until length()).map { getJSONObject(it) }
    private fun JSONObject.text(k: String) = if (isNull(k)) null else optString(k).ifBlank { null }

    private fun search(q: String): List<MediaItem> {
        val r = JSONObject(House.get(this, "api/search?limit=20&q=${URLEncoder.encode(q, "UTF-8")}"))
        val series = (r.optJSONArray("series") ?: JSONArray()).objects().filter { it.optString("kind") in listOf("audiobook", "podcast") }.map { it.getJSONObject("card") }.filter { it.optInt("itemId") > 0 }.map { playable(it.getInt("itemId"), it.optString("name"), it.text("authors") ?: "", it.text("cover"), 0.0) }
        return series + (r.optJSONArray("items") ?: JSONArray()).objects().filter { it.getJSONObject("card").optString("format") == "audio" }.map { card(it.getJSONObject("card"), it.optString("seriesName"), null) }
    }
    /** "Play Alice in Wonderland on Athenaeum"; or only "play Athenaeum", which means the last one. */
    private fun find(q: String?) {
        if (q.isNullOrBlank()) return latest(true)
        busy(); work.execute { val id = try { search(q).firstOrNull()?.mediaId } catch (_: Exception) { null }; main.post { if (id == null) fail(getString(R.string.car_none, q)) else open(id.substringAfter('/').toInt(), true) } }
    }
    private fun latest(play: Boolean) {
        busy(); work.execute { val id = try { children("now").firstOrNull()?.mediaId } catch (_: Exception) { null }; main.post { if (id == null) fail(getString(R.string.car_open)) else open(id.substringAfter('/').toInt(), play) } }
    }

    // ------------------------------------------------------------------ playing

    private fun open(id: Int, play: Boolean) {
        if (book?.id == id) { if (play) play(); return }
        save(); player?.release(); player = null; ready = false; on = play; busy(); val mine = ++turn
        if (play) Playback.command?.invoke("pause", 0.0)
        work.execute {
            val b = try { House.book(this, id) } catch (_: Exception) { null }
            main.post { if (mine != turn) return@post; if (b == null || b.tracks.isEmpty()) { fail(getString(R.string.car_open)); return@post }; book = b; saved = b.position; load(b.position) }
        }
    }

    /** The file that holds this second, and the place in it. */
    private fun load(at: Double) {
        val b = book ?: return; val to = at.coerceIn(0.0, maxOf(0.0, b.duration - 1)); val n = b.tracks.indexOfLast { it.start <= to }.coerceAtLeast(0)
        if (n == track && ready) { player?.seekTo(((to - b.tracks[n].start) * 1000).toLong(), MediaPlayer.SEEK_CLOSEST); show(to); return }
        player?.release(); ready = false; track = n; b.position = to; val mine = ++turn; val address = "api/items/${b.id}/tracks/${b.tracks[n].index}"
        player = MediaPlayer().apply {
            setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_SPEECH).build()); setWakeMode(this@CarService, PowerManager.PARTIAL_WAKE_LOCK)
            setOnPreparedListener { if (mine != turn) return@setOnPreparedListener; ready = true; error = null; val s = (to - b.tracks[n].start) * 1000; if (s > 500) it.seekTo(s.toLong(), MediaPlayer.SEEK_CLOSEST); if (on) begin() else show(to) }
            setOnSeekCompleteListener { if (mine == turn && ready) show() }
            setOnCompletionListener { if (mine == turn) ended() }
            setOnErrorListener { _, _, _ -> if (mine == turn) { ready = false; fail(getString(R.string.car_open)) }; true }
            try {
                val here = Offline.file(address)
                if (here != null) setDataSource(here.path)
                else { val base = House.server(this@CarService) ?: throw IOException(); setDataSource(this@CarService, Uri.parse(base + address), CookieManager.getInstance().getCookie(base)?.let { mapOf("Cookie" to it) } ?: emptyMap()) }
                prepareAsync()
            } catch (_: IOException) { fail(getString(R.string.car_open)) }
        }
        busy()
    }

    private fun position(): Double { val b = book ?: return 0.0; return if (ready) b.tracks[track].start + (player?.currentPosition ?: 0) / 1000.0 else b.position }
    private fun play() { on = true; resume = false; error = null; if (book == null) return latest(true); if (ready) begin() else if (player == null) load(book!!.position) else busy() }
    private fun begin() {
        if (audio.requestAudioFocus(focus) != AudioManager.AUDIOFOCUS_REQUEST_GRANTED) { on = false; show(); return }
        Playback.command?.invoke("pause", 0.0)
        player?.run { start(); try { playbackParams = playbackParams.setSpeed(rate) } catch (_: IllegalArgumentException) { rate = 1f } }
        since = SystemClock.elapsedRealtime(); main.removeCallbacks(tick); main.postDelayed(tick, 15_000); main.removeCallbacks(giveUp); show()
    }
    internal fun pause() {
        resume = false; if (!on && player?.isPlaying != true) return; on = false
        if (ready && player?.isPlaying == true) player?.pause()
        main.removeCallbacks(tick); save(); show(); main.postDelayed(giveUp, 10 * 60_000L)
    }
    private fun seek(to: Double) { if (book == null) return; count(); load(to); save(to) }
    private fun chapter(way: Int) {
        val b = book ?: return; val at = position(); if (b.chapters.size < 2) return seek(at + way * 30); val c = b.chapterAt(at)
        // "Previous" first goes back to the start of the chapter, like any music player.
        val to = if (way > 0) c + 1 else if (at - b.chapters[c].second > 4) c else c - 1; if (to < b.chapters.size) seek(b.chapters[maxOf(0, to)].second)
    }
    private fun faster() {
        val steps = floatArrayOf(1f, 1.2f, 1.5f, 1.75f, 2f); rate = steps.firstOrNull { it > rate + 0.01f } ?: 1f; getSharedPreferences("car", MODE_PRIVATE).edit().putFloat("rate", rate).apply()
        if (ready && player?.isPlaying == true) { count(); player?.run { try { playbackParams = playbackParams.setSpeed(rate) } catch (_: IllegalArgumentException) { } } }; show()
    }
    private fun ended() { val b = book ?: return; count(); if (track + 1 < b.tracks.size) { ready = false; val next = b.tracks[track + 1].start; load(next + 0.01) } else { on = false; main.removeCallbacks(tick); save(b.duration); b.position = 0.0; show(b.duration); main.postDelayed(giveUp, 60_000) } }

    /** The seconds that were heard, for the person's own history. */
    private fun count() { if (since > 0) { spent += SystemClock.elapsedRealtime() - since; since = if (on) SystemClock.elapsedRealtime() else 0 } }
    private fun save(at: Double = position()) {
        val b = book ?: return; count(); if (!on) since = 0; if (kotlin.math.abs(at - saved) < 1 && spent < 1000) return
        saved = at; if (ready) b.position = at; val s = (spent / 1000).toInt(); spent = 0; val context = applicationContext; saver.execute { House.place(context, b.id, at, b.duration, s) }
    }

    // ------------------------------------------------------------------ what is shown

    private fun busy() { error = null; state(PlaybackState.STATE_BUFFERING, book?.position ?: 0.0) }
    private fun fail(why: String) { on = false; error = why; state(PlaybackState.STATE_ERROR, 0.0) }
    private fun state(what: Int, at: Double) {
        val b = book; val playing = what == PlaybackState.STATE_PLAYING
        session.setPlaybackState(PlaybackState.Builder().setState(what, (at * 1000).toLong(), if (playing) rate else 0f)
            .setActions(PlaybackState.ACTION_PLAY or PlaybackState.ACTION_PAUSE or PlaybackState.ACTION_PLAY_PAUSE or PlaybackState.ACTION_STOP or PlaybackState.ACTION_SEEK_TO or PlaybackState.ACTION_FAST_FORWARD or PlaybackState.ACTION_REWIND or PlaybackState.ACTION_PREPARE or
                PlaybackState.ACTION_PLAY_FROM_MEDIA_ID or PlaybackState.ACTION_PLAY_FROM_SEARCH or PlaybackState.ACTION_PREPARE_FROM_MEDIA_ID or (if ((b?.chapters?.size ?: 0) > 1) PlaybackState.ACTION_SKIP_TO_NEXT or PlaybackState.ACTION_SKIP_TO_PREVIOUS else 0))
            .addCustomAction(BACK, getString(R.string.back30), R.drawable.ic_back30).addCustomAction(FORWARD, getString(R.string.forward30), R.drawable.ic_forward30)
            .addCustomAction(SPEED, getString(R.string.car_speed, (if (rate == rate.toInt().toFloat()) rate.toInt().toString() else rate.toString())), R.drawable.ic_speed).apply { error?.let { setErrorMessage(it) } }.build())
    }
    private fun show(at: Double = position()) {
        val b = book ?: return state(PlaybackState.STATE_NONE, 0.0); val playing = on && ready; val c = b.chapters.getOrNull(b.chapterAt(at))?.first
        if (shown != "${b.id}/$c") {
            shown = "${b.id}/$c"; describe(b, c, null)
            work.execute { val p = House.picture(this, b.cover, 400); if (p != null) main.post { if (book === b && shown == "${b.id}/$c") describe(b, c, p) } }
        }
        state(if (playing) PlaybackState.STATE_PLAYING else PlaybackState.STATE_PAUSED, at)
        if (playing) front(b, c, true) else if (inFront) front(b, c, false)
        main.removeCallbacks(turnPage); if (playing) b.chapters.getOrNull(b.chapterAt(at) + 1)?.let { main.postDelayed(turnPage, ((it.second - at) / rate * 1000).toLong() + 600) }
    }
    private var shown = ""
    private var inFront = false
    private val turnPage = Runnable { show() }
    private fun describe(b: Book, chapter: String?, cover: android.graphics.Bitmap?) = session.setMetadata(MediaMetadata.Builder().putString(MediaMetadata.METADATA_KEY_MEDIA_ID, "item/${b.id}")
        .putString(MediaMetadata.METADATA_KEY_TITLE, if (b.chapters.size > 1) chapter ?: b.title else b.title).putString(MediaMetadata.METADATA_KEY_ARTIST, if (b.chapters.size > 1) b.title else b.author).putString(MediaMetadata.METADATA_KEY_ALBUM, b.series)
        .putLong(MediaMetadata.METADATA_KEY_DURATION, (b.duration * 1000).toLong()).apply { cover?.let { putBitmap(MediaMetadata.METADATA_KEY_ALBUM_ART, it) } }.build())

    private fun front(b: Book, chapter: String?, playing: Boolean) {
        val n = Notification.Builder(this, PlaybackService.CHANNEL).setSmallIcon(R.drawable.ic_owl).setContentTitle(b.title).setContentText(chapter ?: b.author).setVisibility(Notification.VISIBILITY_PUBLIC).setOngoing(playing).setShowWhen(false)
            .setContentIntent(session.controller.sessionActivity).setStyle(Notification.MediaStyle().setMediaSession(session.sessionToken)).build()
        try {
            if (playing && !inFront) startService(Intent(this, CarService::class.java))
            if (Build.VERSION.SDK_INT >= 29) startForeground(3, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK) else startForeground(3, n); inFront = true
        } catch (_: IllegalStateException) { }
    }
    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int) = START_NOT_STICKY

    companion object {
        private const val ROOT = "root"
        private const val BACK = "back30"
        private const val FORWARD = "forward30"
        private const val SPEED = "speed"
        private var running: CarService? = null
        /** The page begins to play: the car is quiet. */
        fun quiet() { running?.pause() }
    }
}

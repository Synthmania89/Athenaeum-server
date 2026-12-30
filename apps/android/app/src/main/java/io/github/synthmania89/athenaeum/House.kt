package io.github.synthmania89.athenaeum

import android.content.Context
import android.content.pm.ApplicationInfo
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.os.Process
import android.webkit.CookieManager
import org.json.JSONArray
import org.json.JSONException
import org.json.JSONObject
import java.io.File
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL

/** An audiobook as the server describes it, with what is needed to play it without the page. Times in seconds. */
class Book(val id: Int, val title: String, val author: String, val series: String, val cover: String?, val tracks: List<Track>, val chapters: List<Pair<String, Double>>, var position: Double) {
    class Track(val index: Int, val start: Double, val duration: Double)
    val duration = tracks.sumOf { it.duration }
    fun chapterAt(s: Double) = chapters.indexOfLast { it.second <= s + 0.5 }.coerceAtLeast(0)
}

/**
 * The server, asked in the name of whoever signed in on the page: with its cookie. For what lives outside of the page: the car, the widgets. What is kept on
 * the device answers first.
 */
object House {
    class Refused(val code: Int) : IOException("HTTP $code")

    fun server(context: Context) = Store(context).current

    private fun open(context: Context, path: String): HttpURLConnection {
        val base = server(context) ?: throw IOException("no server")
        return (URL(base + path).openConnection() as HttpURLConnection).apply {
            connectTimeout = 10_000; readTimeout = 20_000
            CookieManager.getInstance().getCookie(base)?.let { setRequestProperty("Cookie", it) }
        }
    }
    fun get(context: Context, path: String): String = open(context, path).run {
        try { if (responseCode != 200) throw Refused(responseCode); inputStream.bufferedReader().use { it.readText() } } finally { disconnect() }
    }
    fun put(context: Context, path: String, body: JSONObject) = open(context, path).run {
        try {
            requestMethod = "PUT"; doOutput = true; setRequestProperty("Content-Type", "application/json")
            outputStream.use { it.write(body.toString().toByteArray()) }
            if (responseCode !in 200..299) throw Refused(responseCode)
        } finally { disconnect() }
    }

    /** A cover, kept in the cache of the app: Android empties it when it needs the room. */
    fun cover(context: Context, key: String): File? {
        if (!key.matches(Regex("[0-9A-Za-z_-]{6,64}"))) return null
        Offline.file("img/$key/400")?.let { return it }
        val file = File(File(context.cacheDir, "covers").apply { mkdirs() }, key)
        if (file.length() > 0) return file
        return try {
            val part = File(file.path + ".part")
            open(context, "img/$key/400").run { try { if (responseCode != 200) return null; inputStream.use { i -> part.outputStream().use { i.copyTo(it) } } } finally { disconnect() } }
            if (part.renameTo(file)) file else null
        } catch (_: IOException) { null }
    }
    /** No bigger than [size]: what goes to another program goes through a narrow door. */
    fun picture(context: Context, key: String?, size: Int): Bitmap? {
        val file = key?.let { cover(context, it) } ?: return null
        val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }; BitmapFactory.decodeFile(file.path, bounds)
        return BitmapFactory.decodeFile(file.path, BitmapFactory.Options().apply { inSampleSize = maxOf(1, minOf(bounds.outWidth, bounds.outHeight) / size) })
    }

    // ------------------------------------------------------------------ places that wait for the server

    private fun waiting(context: Context) = context.getSharedPreferences("places", Context.MODE_PRIVATE)

    fun book(context: Context, id: Int): Book {
        val text = try { get(context, "api/items/$id") } catch (e: IOException) { Offline.file("api/items/$id")?.readText() ?: throw e }
        val d = JSONObject(text); val card = d.getJSONObject("card"); var at = 0.0
        val list = d.optJSONArray("tracks") ?: JSONArray()
        val tracks = (0 until list.length()).map { list.getJSONObject(it) }.map { t -> Book.Track(t.getInt("index"), at, t.getDouble("duration")).also { at += it.duration } }
        val marks = d.optJSONArray("chapters") ?: JSONArray(); val place = card.optJSONObject("progress")
        val here = waiting(context).getString("$id", null)?.let { JSONObject(it) }
        val from = here?.optDouble("position") ?: if (place == null || place.optBoolean("finished")) 0.0 else place.optDouble("position", 0.0)
        val series = d.optString("seriesName"); val title = if (card.isNull("title")) null else card.optString("title").ifBlank { null }
        return Book(id, title ?: series, if (d.isNull("authors")) "" else d.optString("authors"), series, key(card, d.takeIf { !it.isNull("seriesCover") }?.optString("seriesCover")), tracks,
            (0 until marks.length()).map { marks.getJSONObject(it) }.map { it.optString("title") to it.optDouble("start", 0.0) }, from)
    }
    fun key(card: JSONObject, series: String?) = if (!card.isNull("cover")) card.optString("cover").ifBlank { null } else series?.ifBlank { null }

    /** The place is said to the server; when it does not hear, it waits here and is said the next time. */
    fun place(context: Context, id: Int, position: Double, duration: Double, spent: Int) {
        val body = JSONObject().put("position", position).put("percent", if (duration > 0) minOf(1.0, position / duration) else 0.0).apply { if (spent > 0) put("spent", spent) }
        try { put(context, "api/items/$id/progress", body); waiting(context).edit().remove("$id").apply() }
        catch (e: IOException) { if (e !is Refused || e.code >= 500) waiting(context).edit().putString("$id", body.toString()).apply() }
        if (waiting(context).all.isNotEmpty()) flush(context)
    }
    fun flush(context: Context) {
        for ((id, v) in waiting(context).all) try { put(context, "api/items/$id/progress", JSONObject(v as String)); waiting(context).edit().remove(id).apply() }
        catch (e: Refused) { if (e.code < 500) waiting(context).edit().remove(id).apply() else return } catch (_: IOException) { return } catch (_: JSONException) { waiting(context).edit().remove(id).apply() }
    }

    // ------------------------------------------------------------------ who may ask

    private val known = setOf("com.google.android.projection.gearhead", "com.google.android.carassistant", "com.google.android.googlequicksearchbox", "com.google.android.wearable.app", "com.android.bluetooth", "com.android.car.media", "com.android.systemui")
    /** The car, the watch, the voice of the phone; not whatever program would like to know what somebody listens to. A name alone proves nothing: it came with the phone, or from its shop. */
    fun trusts(context: Context, name: String, uid: Int): Boolean {
        if (uid == Process.myUid() || uid == Process.SYSTEM_UID) return true
        if (name !in known || context.packageManager.getPackagesForUid(uid)?.contains(name) != true) return false
        return try {
            context.packageManager.getApplicationInfo(name, 0).flags and (ApplicationInfo.FLAG_SYSTEM or ApplicationInfo.FLAG_UPDATED_SYSTEM_APP) != 0 ||
                @Suppress("DEPRECATION") context.packageManager.getInstallerPackageName(name) == "com.android.vending"
        } catch (_: PackageManager.NameNotFoundException) { false }
    }
}

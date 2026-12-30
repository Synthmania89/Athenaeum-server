package io.github.synthmania89.athenaeum

import android.content.Context
import android.content.Intent
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.webkit.CookieManager
import android.webkit.WebResourceResponse
import org.json.JSONArray
import org.json.JSONException
import org.json.JSONObject
import java.io.ByteArrayInputStream
import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.io.IOException
import java.io.InputStream
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest
import java.util.concurrent.Callable
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.ExecutionException
import java.util.concurrent.Executors
import kotlin.concurrent.thread

/**
 * Books kept on the device, to read and listen without the server. The page says which addresses make up a book; they are downloaded once,
 * and given back to the page as if the server had answered. The interface itself is kept the same way, under the name "shell".
 *
 * On disk: offline/<server and person>/<number>/entry.json, and one file per address, named after its rank and its type.
 */
object Offline {
    const val SHELL = "shell"
    private const val RESERVE = 200L * 1024 * 1024

    private class Part(val key: String, val address: String, val size: Long, val text: String?)
    /** The start of a file. */
    private class UpTo(private val file: FileInputStream, private val end: Long) : InputStream() {
        private var at = 0L
        override fun available() = minOf(end - at, Int.MAX_VALUE.toLong()).toInt()
        override fun read(): Int = if (at >= end) -1 else file.read().also { if (it >= 0) at++ }
        override fun read(b: ByteArray, off: Int, len: Int): Int { if (at >= end) return -1; val n = file.read(b, off, minOf(len.toLong(), end - at).toInt()); if (n > 0) at += n; return n }
        override fun skip(n: Long): Long { val k = file.skip(minOf(n, end - at)); at += k; return k }
        override fun close() = file.close()
    }
    private class Saved(val file: File, val type: String)

    private class Entry(val dir: File, val meta: JSONObject) {
        val id: String = meta.optString("id")
        val version: String = meta.optString("version")
        val parts: List<Part> = meta.optJSONArray("files").let { a -> (0 until (a?.length() ?: 0)).map { a!!.getJSONObject(it) } }.map { Part(it.getString("key"), it.getString("url"), it.optLong("size"), if (it.has("text")) it.getString("text") else null) }
        /** By rank of the part. */
        val files = ConcurrentHashMap<Int, Saved>()
        @Volatile var error: String? = null
        @Volatile var gone = false
        /** Bytes of the parts being downloaded, by rank. */
        val partial = ConcurrentHashMap<Int, Long>()
        val done get() = files.size >= parts.size
        val total = parts.sumOf { maxOf(1L, it.size) }

        fun load() {
            for (f in dir.listFiles() ?: return) {
                val name = f.name
                if (name.endsWith(".part") || '_' !in name) continue
                files[name.substringBefore('_').toIntOrNull() ?: continue] = Saved(f, name.substringAfter('_').replace('~', '/'))
            }
        }

        /** Between 0 and 1. Sizes said by the page are only estimates for the pictures. */
        fun share(): Double = if (done) 1.0 else minOf(0.999, parts.indices.sumOf { i -> maxOf(1L, parts[i].size).let { s -> if (files.containsKey(i)) s else minOf(s, partial[i] ?: 0L) } } / total.toDouble())
        fun bytes() = files.values.sumOf { it.file.length() } + partial.values.sum()

        fun json(whole: Boolean): JSONObject {
            val state = when { done -> "done"; error != null -> "error"; this === running -> "running"; else -> "waiting" }
            return JSONObject().put("id", id).put("state", state).put("share", share()).put("bytes", bytes()).apply {
                if (error != null) put("error", error)
                if (whole) put("version", version).put("at", meta.optLong("at")).put("info", meta.opt("info") ?: JSONObject.NULL)
            }
        }
    }

    private lateinit var app: Context
    private val main = Handler(Looper.getMainLooper())
    private val prefs get() = app.getSharedPreferences("offline", Context.MODE_PRIVATE)

    @Volatile private var server: String? = null
    @Volatile private var folder: File? = null
    /** Complete ones, and the ones on their way (a new copy of the interface is made next to the old one). */
    private val kept = LinkedHashMap<String, Entry>()
    private val coming = LinkedHashMap<String, Entry>()
    /** What can be given back, by address. */
    private val served = ConcurrentHashMap<String, Saved>()

    @Volatile private var running: Entry? = null
    @Volatile private var worker: Thread? = null
    /** Why nothing moves: "wifi", "network" or null. */
    @Volatile var waiting: String? = null
        private set

    /** Told on the main thread, with what the page has to know. */
    var tell: ((JSONObject) -> Unit)? = null

    fun init(context: Context) { app = context.applicationContext }

    var wifiOnly: Boolean
        get() = prefs.getBoolean("wifiOnly", true)
        set(value) { prefs.edit().putBoolean("wifiOnly", value).apply(); go() }

    /** Enough to open without the server: the interface, and one book. */
    val ready: Boolean get() = synchronized(this) { kept.containsKey(SHELL) && kept.size > 1 }

    // ------------------------------------------------------------------ whose books

    /** The shelf of one person on one server; without a person, of whoever used it last. */
    fun use(url: String, person: String?) {
        val who = person ?: prefs.getString("who $url", null)
        if (person != null) prefs.edit().putString("who $url", person).apply()
        val next = who?.let { File(File(root(), digest(url)), digest(it)) }
        synchronized(this) {
            if (server == url && folder == next) return
            server = url; folder = next
            kept.clear(); coming.clear(); served.clear(); running = null
            for (dir in next?.listFiles()?.sortedBy { it.name.toLongOrNull() ?: 0 } ?: emptyList()) {
                val e = try { Entry(dir, JSONObject(File(dir, "entry.json").readText())) } catch (_: IOException) { dir.deleteRecursively(); continue } catch (_: JSONException) { dir.deleteRecursively(); continue }
                e.load()
                if (e.done) { kept.put(e.id, e)?.dir?.deleteRecursively(); index(e) } else coming.put(e.id, e)?.dir?.deleteRecursively()
            }
        }
        go()
    }

    /** The server was taken off the list. */
    fun forget(url: String) {
        if (server == url) synchronized(this) { server = null; folder = null; kept.clear(); coming.clear(); served.clear(); running?.gone = true }
        thread { File(root(), digest(url)).deleteRecursively() }
    }

    private fun root() = File(app.filesDir, "offline")
    private fun digest(s: String) = MessageDigest.getInstance("SHA-256").digest(s.toByteArray()).take(8).joinToString("") { "%02x".format(it) }

    private fun index(e: Entry) { for ((i, p) in e.parts.withIndex()) e.files[i]?.let { served[p.key] = it } }

    /** The audiobooks and the episodes that are here whole, for the car. */
    data class Sound(val id: Int, val title: String, val author: String, val cover: String?)
    fun audio(): List<Sound> = synchronized(this) { kept.values.toList() }.mapNotNull { e ->
        val info = e.meta.optJSONObject("info") ?: return@mapNotNull null; val item = info.optJSONObject("item") ?: return@mapNotNull null; val card = item.optJSONObject("card") ?: return@mapNotNull null
        if (card.optString("format") != "audio") null else Sound(card.optInt("id"), info.optString("title"), if (item.isNull("authors")) "" else item.optString("authors"), House.key(card, if (item.isNull("seriesCover")) null else item.optString("seriesCover")))
    }

    // ------------------------------------------------------------------ what the page asks

    fun save(id: String, version: String, info: Any?, files: JSONArray) {
        val dir = synchronized(this) {
            val place = folder ?: return
            coming.remove(id)?.let { it.gone = true; it.dir.deleteRecursively() }
            var n = System.currentTimeMillis()
            while (File(place, "$n").exists()) n++
            File(place, "$n").apply { mkdirs() }
        }
        val list = JSONArray()
        for (i in 0 until files.length()) files.getJSONObject(i).let { list.put(it.put("key", keyOf(it.getString("url")))) }
        val meta = JSONObject().put("id", id).put("version", version).put("info", info ?: JSONObject.NULL).put("files", list).put("at", System.currentTimeMillis())
        File(dir, "entry.json").writeText(meta.toString())
        synchronized(this) { coming[id] = Entry(dir, meta) }
        state()
        go()
    }

    fun remove(id: String) {
        synchronized(this) {
            for (map in listOf(kept, coming)) map.remove(id)?.let { e ->
                e.gone = true
                for (p in e.parts) if (served[p.key]?.file?.parentFile == e.dir) served.remove(p.key)
                thread { e.dir.deleteRecursively() }
            }
        }
        state()
    }

    /** After an error, or to start now. */
    fun retry() { synchronized(this) { coming.values.forEach { it.error = null } }; go(); state() }

    /** Everything, for a page that opens; [offline] is known by the activity. */
    var offline = false
    fun state() {
        val o = synchronized(this) {
            JSONObject().put("offline", offline).put("wifiOnly", wifiOnly).put("waiting", waiting ?: JSONObject.NULL).put("free", maxOf(0, app.filesDir.usableSpace - RESERVE)).put("shell", kept[SHELL]?.version ?: "")
                .put("items", JSONArray((kept.values.filter { it.id !in coming } + coming.values).filter { it.id != SHELL }.map { it.json(true) }))
        }
        main.post { tell?.invoke(o) }
    }

    private fun step(e: Entry) { if (e.id == SHELL) return; val o = JSONObject().put("one", e.json(false)).put("waiting", waiting ?: JSONObject.NULL); main.post { tell?.invoke(o) } }

    // ------------------------------------------------------------------ giving back

    /** The part of an address that says what it is: no server, no version, no width of picture. */
    fun keyOf(address: String): String? {
        val base = server ?: return null
        val path = (if ("://" in address) address.removePrefix(base).also { if (it == address) return null } else address).substringBefore('?').substringBefore('#')
        return Regex("^(img/[^/]+)/\\d+$").find(path)?.groupValues?.get(1) ?: path
    }

    /** Heavy, and never changes for a copy: given from the device even when the server is there. */
    fun heavy(key: String) = Regex("^api/items/\\d+/(pages/|tracks/|file$)").containsMatchIn(key)

    fun file(address: String?): File? = address?.let { keyOf(it) }?.let { served[it]?.file }

    fun answer(key: String, range: String?): WebResourceResponse? {
        val s = served[key] ?: return null
        val type = s.type.substringBefore(';').trim()
        val charset = if (type.startsWith("text/") || type.endsWith("json") || type.endsWith("javascript")) "utf-8" else null
        val size = s.file.length()
        val headers = hashMapOf("Accept-Ranges" to "bytes", "Cache-Control" to "no-store")
        return try {
            val m = range?.let { Regex("bytes=(\\d+)-(\\d*)").matchEntire(it.trim()) }
            if (m == null) WebResourceResponse(type, charset, 200, "OK", headers, FileInputStream(s.file))
            else {
                val from = m.groupValues[1].toLong()
                val to = minOf(m.groupValues[2].toLongOrNull() ?: Long.MAX_VALUE, size - 1)
                if (from > to) return WebResourceResponse(type, null, 416, "Range Not Satisfiable", mapOf("Content-Range" to "bytes */$size"), ByteArrayInputStream(ByteArray(0)))
                headers["Content-Range"] = "bytes $from-$to/$size"
                // The web view goes to the start of the range by itself: it is given the file from its start, up to the end of the range.
                WebResourceResponse(type, charset, 206, "Partial Content", headers, UpTo(FileInputStream(s.file), to + 1))
            }
        } catch (_: IOException) { null }
    }

    /** What the server would say if it were there: nothing. The page knows this answer. */
    fun nothing() = WebResourceResponse("application/json", "utf-8", 503, "Offline", mapOf("Cache-Control" to "no-store", "X-Offline" to "1"), ByteArrayInputStream("{\"error\":\"offline\"}".toByteArray()))

    // ------------------------------------------------------------------ downloading

    private fun network(): String? {
        val cm = app.getSystemService(ConnectivityManager::class.java)
        val c = cm.activeNetwork?.let { cm.getNetworkCapabilities(it) } ?: return "network"
        return if (wifiOnly && !c.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_METERED)) "wifi" else null
    }

    fun go() {
        synchronized(this) {
            if (worker != null || coming.values.none { it.error == null && !it.done }) return
            waiting = network()
            if (waiting != null) { state(); return }
            worker = thread(name = "downloads") { try { work() } finally { synchronized(this) { worker = null; running = null }; state(); DownloadService.done(app) } }
        }
        // From the open app only: Android refuses it otherwise, and the download goes on for as long as it lives.
        try { app.startForegroundService(Intent(app, DownloadService::class.java)) } catch (_: IllegalStateException) { }
    }

    private fun work() {
        var failures = 0
        while (true) {
            // The interface first: without it, no book opens.
            val e = synchronized(this) { (listOfNotNull(coming[SHELL]) + coming.values).firstOrNull { it.error == null && !it.done }.also { running = it } } ?: return
            waiting = network()
            if (waiting != null) return
            step(e)
            DownloadService.show(app, title(e), e.share())
            try {
                fetch(e)
                if (e.gone) continue
                synchronized(this) {
                    if (coming[e.id] === e) { coming.remove(e.id); val old = kept.put(e.id, e); index(e); if (old != null) { old.gone = true; thread { old.dir.deleteRecursively() } } }
                }
                failures = 0
                state()
            } catch (x: Refused) { e.error = x.code; state()
            } catch (_: IOException) {
                if (e.gone) continue
                if (app.filesDir.usableSpace < RESERVE / 4) { e.error = "space"; state(); continue }
                waiting = network() ?: if (++failures > 4) "network" else null
                if (waiting != null) return
                Thread.sleep(2000L * failures * failures)
            }
        }
    }

    private fun title(e: Entry) = (e.meta.optJSONObject("info")?.optString("title")).orEmpty()

    private class Refused(val code: String) : Exception(code)

    private fun fetch(e: Entry) {
        val missing = e.parts.indices.filter { !e.files.containsKey(it) }
        val left = missing.sumOf { e.parts[it].size }
        if (left + RESERVE > app.filesDir.usableSpace) throw Refused("space")
        var last = 0L
        val moved = {
            val now = SystemClock.elapsedRealtime()
            if (now - last > 700) { last = now; step(e); DownloadService.show(app, title(e), e.share()) }
        }
        val pool = Executors.newFixedThreadPool(3)
        try {
            val jobs = missing.map { i -> pool.submit(Callable { if (!e.gone) one(e, i, moved) }) }
            for (j in jobs) try { j.get() } catch (x: ExecutionException) { throw x.cause ?: x }
        } finally { pool.shutdownNow(); e.partial.clear() }
    }

    private fun one(e: Entry, i: Int, moved: () -> Unit) {
        val part = e.parts[i]
        val temp = File(e.dir, "$i.part")
        fun keep(type: String) {
            val f = File(e.dir, "${i}_${type.substringBefore(';').trim().ifEmpty { "application/octet-stream" }.replace('/', '~')}")
            if (!temp.renameTo(f)) throw IOException("rename")
            e.files[i] = Saved(f, f.name.substringAfter('_').replace('~', '/'))
            e.partial.remove(i)
        }
        if (part.text != null) { temp.writeText(part.text); keep("application/json"); return }
        // Files whose name changes with their content: the copy of the last version will do.
        if (part.key.startsWith("assets/")) served[part.key]?.let { old -> try { old.file.copyTo(temp, true); keep(old.type); return } catch (_: IOException) { } }

        var have = if (temp.exists()) temp.length() else 0L
        val c = URL((server ?: throw IOException("closed")) + part.address).openConnection() as HttpURLConnection
        try {
            c.connectTimeout = 15000; c.readTimeout = 30000
            c.setRequestProperty("Accept-Encoding", "identity")
            c.setRequestProperty("Accept", if (part.key.isEmpty()) "text/html" else "*/*")
            CookieManager.getInstance().getCookie(server)?.let { c.setRequestProperty("Cookie", it) }
            if (have > 0) c.setRequestProperty("Range", "bytes=$have-")
            val code = c.responseCode
            if (code == 416) { temp.delete(); throw IOException("range") }
            if (code == 401 || code == 403) throw Refused("signin")
            // A picture that does not exist is no reason to lose the book.
            if (code == 404 && !heavy(part.key) && part.key.isNotEmpty()) { temp.delete(); temp.createNewFile(); keep("application/x-missing"); return }
            if (code == 404) throw Refused("missing")
            if (code != 200 && code != 206) throw IOException("HTTP $code")
            if (code == 200) have = 0
            val announced = c.contentLengthLong
            FileOutputStream(temp, have > 0).use { out ->
                val buffer = ByteArray(64 * 1024)
                c.inputStream.use { input ->
                    while (true) {
                        val n = input.read(buffer)
                        if (n < 0) break
                        if (e.gone) return
                        out.write(buffer, 0, n)
                        have += n
                        e.partial[i] = have
                        moved()
                    }
                }
            }
            if (announced >= 0 && code == 200 && have != announced) throw IOException("cut")
            keep(c.contentType ?: "application/octet-stream")
        } finally { c.disconnect() }
    }
}

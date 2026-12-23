package io.github.synthmania89.athenaeum

import android.content.Context
import android.net.ConnectivityManager
import android.net.Uri
import org.json.JSONArray
import org.json.JSONException
import org.json.JSONObject
import java.io.IOException
import java.net.HttpURLConnection
import java.net.Inet4Address
import java.net.InetSocketAddress
import java.net.Socket
import java.net.SocketTimeoutException
import java.net.URI
import java.net.URL
import java.util.Collections
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit
import javax.net.ssl.SSLException

/** A server of the list. [url] always ends with "/" (and keeps a Base URL such as "/srv/"). */
data class Server(val url: String, val name: String) {
    fun json(): JSONObject = JSONObject().put("url", url).put("name", name)
}

/** What went wrong, in the codes of the "which server?" page. */
class ServerProblem(val code: String) : Exception(code)

/** The servers used on this device, latest first, and the app's own settings. */
class Store(context: Context) {
    private val prefs = context.getSharedPreferences("athenaeum", Context.MODE_PRIVATE)

    val servers: List<Server>
        get() = try {
            val list = JSONArray(prefs.getString("servers", "[]"))
            (0 until list.length()).map { list.getJSONObject(it) }.map { Server(it.getString("url"), it.optString("name", "Athenaeum")) }
        } catch (_: JSONException) { emptyList() }

    /** The server opened at start; null = ask. */
    var current: String?
        get() = prefs.getString("current", null)
        set(value) = prefs.edit().putString("current", value).apply()

    /** Host of the portal that signs people in to this server, if it has one: its pages open in the app too. */
    var portal: String?
        get() = prefs.getString("portal", null)
        set(value) = prefs.edit().putString("portal", value).apply()

    fun remember(server: Server) {
        save(listOf(server) + servers.filter { it.url != server.url })
        current = server.url
    }

    fun forget(url: String) {
        save(servers.filter { it.url != url })
        if (current == url) current = null
    }

    private fun save(list: List<Server>) = prefs.edit().putString("servers", JSONArray(list.take(12).map { it.json() }).toString()).apply()

    var keepAwake: Boolean
        get() = prefs.getBoolean("keepAwake", true)
        set(value) = prefs.edit().putBoolean("keepAwake", value).apply()
    var fullScreen: Boolean
        get() = prefs.getBoolean("fullScreen", true)
        set(value) = prefs.edit().putBoolean("fullScreen", value).apply()
    var volumePages: Boolean
        get() = prefs.getBoolean("volumePages", false)
        set(value) = prefs.edit().putBoolean("volumePages", value).apply()
}

/** Finding and recognising Athenaeum servers. Everything here blocks: call it from a background thread. */
object Finder {
    private const val PORT = 8100
    private val local = Regex("""^(localhost|[^.]+|.+\.(local|lan|home|internal)|\d{1,3}(\.\d{1,3}){3}|\[.*])$""", RegexOption.IGNORE_CASE)

    /** What the person typed, as the addresses it can mean, most likely first. */
    fun candidates(typed: String): List<String> {
        val text = typed.trim().trimEnd('/')
        if (text.isEmpty() || text.endsWith(":") || text.any { it.isWhitespace() }) throw ServerProblem("invalid")
        val given = Regex("^(https?)://(.*)$", RegexOption.IGNORE_CASE).find(text)
        if (given == null && "://" in text) throw ServerProblem("invalid")
        val rest = given?.groupValues?.get(2) ?: text
        val authority = rest.substringBefore('/').substringBefore('?').substringBefore('#')
        val path = rest.substring(authority.length).substringBefore('?').substringBefore('#').trimEnd('/')
        val hasPort = Regex(""":\d{1,5}$""").containsMatchIn(authority)
        val host = authority.replace(Regex(""":\d{1,5}$"""), "")
        if (host.isEmpty() || '@' in host) throw ServerProblem("invalid")
        val roots = when {
            given != null && !hasPort && given.groupValues[1].equals("http", true) && local.matches(host) -> listOf("http://$host", "http://$host:$PORT")
            given != null -> listOf("${given.groupValues[1].lowercase()}://$authority")
            hasPort -> if (local.matches(host)) listOf("http://$authority", "https://$authority") else listOf("https://$authority", "http://$authority")
            local.matches(host) -> listOf("http://$host:$PORT", "http://$host", "https://$host")
            else -> listOf("https://$host", "http://$host", "http://$host:$PORT")
        }
        // A page copied from the browser ("…/library/3") is fine: the server is at one of the folders above.
        val folders = generateSequence(path) { if (it.isEmpty()) null else it.substringBeforeLast('/') }.toList()
        return roots.flatMap { root -> folders.map { "$root$it/" } }
    }

    /** The server behind an address; throws [ServerProblem]. */
    fun check(typed: String): Server {
        var worst = "unreachable"
        val dead = HashSet<String>()
        for (url in candidates(typed)) {
            val origin = url.split('/').take(3).joinToString("/")
            if (origin in dead) continue
            try { return ask(url, 7000) } catch (e: ServerProblem) {
                if (e.code == "unreachable" || e.code == "timeout" || e.code == "tls") dead += origin
                // The most telling answer wins: a wrong site, then a bad certificate, then a slow one.
                if (rank(e.code) > rank(worst)) worst = e.code
            }
        }
        throw ServerProblem(worst)
    }

    private fun rank(code: String) = listOf("invalid", "unreachable", "timeout", "tls", "notathenaeum").indexOf(code)

    private fun ask(url: String, timeout: Int): Server {
        val (body, end) = get("${url}api/health", timeout)
        val health = try { JSONObject(body) } catch (_: JSONException) { throw ServerProblem("notathenaeum") }
        if (health.optString("name") != "Athenaeum Server") throw ServerProblem("notathenaeum")
        // Redirected (http to https): keep where it led.
        val base = end.removeSuffix("api/health")
        val name = try { JSONObject(get("${base}api/auth/state", timeout).first).optString("siteName") } catch (_: Exception) { "" }
        return Server(base, name.ifBlank { "Athenaeum" })
    }

    /** Does this very server answer, now? */
    fun alive(url: String, timeout: Int = 5000): Boolean = try { JSONObject(get("${url}api/health", timeout).first).optString("name") == "Athenaeum Server" } catch (_: Exception) { false }

    /** Host of the sign-in portal of this server, or null. */
    fun portalHost(url: String): String? = try {
        JSONObject(get("${url}api/auth/state", 7000).first).optJSONObject("portal")?.optString("url")?.let { Uri.parse(it).host }
    } catch (_: Exception) { null }

    /** Body and final address. Follows http to https, which HttpURLConnection does not. */
    private fun get(address: String, timeout: Int): Pair<String, String> {
        var url = address
        repeat(6) {
            val c = try { URL(url).openConnection() as HttpURLConnection } catch (_: Exception) { throw ServerProblem("invalid") }
            try {
                c.connectTimeout = timeout; c.readTimeout = timeout; c.instanceFollowRedirects = false
                c.setRequestProperty("Accept", "application/json")
                val code = c.responseCode
                if (code in 300..399) {
                    val next = c.getHeaderField("Location") ?: throw ServerProblem("notathenaeum")
                    url = URI(url).resolve(next).toString()
                    if (!url.endsWith(address.substringAfterLast("/api/", ""))) throw ServerProblem("notathenaeum")
                    return@repeat
                }
                // The address answers but the server behind it does not (a proxy whose server is stopped).
                if (code in 502..504 || code in 520..530) throw ServerProblem("unreachable")
                if (code != 200) throw ServerProblem("notathenaeum")
                return c.inputStream.bufferedReader().use { r -> val buffer = CharArray(65536); val n = r.read(buffer); String(buffer, 0, maxOf(0, n)) } to url
            } catch (e: ServerProblem) { throw e
            } catch (_: SocketTimeoutException) { throw ServerProblem("timeout")
            } catch (_: SSLException) { throw ServerProblem("tls")
            } catch (_: IOException) { throw ServerProblem("unreachable")
            } catch (_: Exception) { throw ServerProblem("invalid")
            } finally { c.disconnect() }
        }
        throw ServerProblem("notathenaeum")
    }

    /** Servers of the local network on the usual port: every address of the /24 around this device is tried. */
    fun scan(context: Context): List<Server> {
        val cm = context.getSystemService(ConnectivityManager::class.java)
        val mine = cm.allNetworks.mapNotNull { cm.getLinkProperties(it) }.flatMap { it.linkAddresses }.map { it.address }
            .filterIsInstance<Inet4Address>().filter { it.isSiteLocalAddress }.map { it.address }.distinctBy { it.take(3) }.take(3)
        val found = Collections.synchronizedList(ArrayList<Server>())
        val pool = Executors.newFixedThreadPool(48)
        for (net in mine) for (last in 1..254) pool.execute {
            val ip = "${net[0].toInt() and 255}.${net[1].toInt() and 255}.${net[2].toInt() and 255}.$last"
            try {
                Socket().use { it.connect(InetSocketAddress(ip, PORT), 700) }
                found += ask("http://$ip:$PORT/", 3000)
            } catch (_: Exception) { }
        }
        pool.shutdown()
        pool.awaitTermination(15, TimeUnit.SECONDS)
        pool.shutdownNow()
        return synchronized(found) { found.sortedBy { it.url } }
    }
}

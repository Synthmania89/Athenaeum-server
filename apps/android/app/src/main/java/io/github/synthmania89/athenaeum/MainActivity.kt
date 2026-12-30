package io.github.synthmania89.athenaeum

import android.Manifest
import android.annotation.SuppressLint
import android.app.AlertDialog
import android.app.DownloadManager
import android.content.ActivityNotFoundException
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.Color
import android.net.ConnectivityManager
import android.net.Network
import android.net.Uri
import android.net.http.SslError
import android.os.Build
import android.os.Bundle
import android.os.Environment
import android.os.Handler
import android.os.Looper
import android.os.Message
import android.text.SpannableStringBuilder
import android.text.Spanned
import android.text.style.RelativeSizeSpan
import android.view.KeyEvent
import android.view.View
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.WindowManager
import android.provider.MediaStore
import android.webkit.CookieManager
import android.webkit.PermissionRequest
import android.webkit.RenderProcessGoneDetail
import android.webkit.SslErrorHandler
import android.webkit.URLUtil
import android.webkit.ValueCallback
import android.webkit.WebChromeClient
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import android.webkit.WebSettings
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.FrameLayout
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.OnBackPressedCallback
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.core.content.FileProvider
import androidx.core.splashscreen.SplashScreen.Companion.installSplashScreen
import androidx.core.view.ViewCompat
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.webkit.JavaScriptReplyProxy
import androidx.webkit.ScriptHandler
import androidx.webkit.WebViewAssetLoader
import androidx.webkit.WebViewCompat
import androidx.webkit.WebViewFeature
import org.json.JSONArray
import org.json.JSONException
import org.json.JSONObject
import java.io.File
import java.util.Locale
import kotlin.concurrent.thread

/**
 * The whole app: Athenaeum's own web interface, plus the "which server?" page (assets/connect, shared with the
 * Windows and Linux apps). Two scripts talk to it, both through one channel that Android only opens to those two
 * addresses: connect.js and page.js.
 */
class MainActivity : ComponentActivity() {
    private lateinit var store: Store
    private lateinit var root: FrameLayout
    private lateinit var web: WebView
    private val main = Handler(Looper.getMainLooper())
    private val assets by lazy { WebViewAssetLoader.Builder().addPathHandler("/", WebViewAssetLoader.AssetsPathHandler(this)).build() }

    /** The server shown, or null on the "which server?" page. */
    private var server: String? = null
    private var problem: JSONObject? = null
    private var script: ScriptHandler? = null
    private var clearHistory = false
    private var loaded = false
    /** The server is out of reach: its pages and the books kept here come from the device. */
    @Volatile private var offline = false
    /** A page of the server is on screen. */
    private var shown = false
    private var tries = 0

    private var reading = false
    private var fullView: View? = null
    private var leaveFullView: WebChromeClient.CustomViewCallback? = null
    private var insets: WindowInsetsCompat? = null
    private var barColour = Color.rgb(0x11, 0x18, 0x27)

    private var choosing: ValueCallback<Array<Uri>>? = null
    private val chooser = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        choosing?.onReceiveValue(WebChromeClient.FileChooserParams.parseResult(it.resultCode, it.data))
        choosing = null
    }
    private val askNotifications = registerForActivityResult(ActivityResultContracts.RequestPermission()) { }

    // The camera: for the bars of a book, and for a page of paper. Asked for when it is needed, and not before.
    private var forCamera: ((Boolean) -> Unit)? = null
    private val askCamera = registerForActivityResult(ActivityResultContracts.RequestPermission()) { ok -> forCamera?.invoke(ok); forCamera = null }
    private fun withCamera(then: (Boolean) -> Unit) {
        if (checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) return then(true)
        forCamera?.invoke(false); forCamera = then; askCamera.launch(Manifest.permission.CAMERA)
    }
    private val photo by lazy { File(File(cacheDir, "photos").apply { mkdirs() }, "page.jpg") }
    private val shooter = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        choosing?.onReceiveValue(if (it.resultCode == RESULT_OK && photo.length() > 0) arrayOf(FileProvider.getUriForFile(this, "$packageName.files", photo)) else null)
        choosing = null
    }
    private fun shoot() {
        photo.delete()
        val to = FileProvider.getUriForFile(this, "$packageName.files", photo)
        try { shooter.launch(Intent(MediaStore.ACTION_IMAGE_CAPTURE).putExtra(MediaStore.EXTRA_OUTPUT, to).addFlags(Intent.FLAG_GRANT_WRITE_URI_PERMISSION)) }
        catch (_: ActivityNotFoundException) { choosing?.onReceiveValue(null); choosing = null }
    }

    private val voice = Voice(this) { o -> if (server != null) web.evaluateJavascript("window.__athVoice&&__athVoice($o)", null) }
    /** A widget was pressed: this book, once the page is there. */
    private var later: String? = null

    override fun onCreate(state: Bundle?) {
        installSplashScreen().setKeepOnScreenCondition { !loaded }
        enableEdgeToEdge()
        super.onCreate(state)
        store = Store(this)
        root = FrameLayout(this)
        root.setBackgroundColor(barColour)
        setContentView(root)
        ViewCompat.setOnApplyWindowInsetsListener(root) { _, i -> insets = i; layout(); WindowInsetsCompat.CONSUMED }
        if (!WebViewFeature.isFeatureSupported(WebViewFeature.WEB_MESSAGE_LISTENER)) {
            loaded = true
            AlertDialog.Builder(this).setMessage(R.string.old_webview).setPositiveButton(R.string.close) { _, _ -> finish() }.setOnDismissListener { finish() }.show()
            return
        }
        // Never a blank wait: the splash gives way after four seconds whatever the server does.
        main.postDelayed({ loaded = true }, 4000)
        makeWebView()
        wanted(intent)
        store.current?.let { open(it) } ?: connect(null)

        onBackPressedDispatcher.addCallback(this, object : OnBackPressedCallback(true) { override fun handleOnBackPressed() = back() })
        Offline.tell = { o -> if (server != null) web.evaluateJavascript("window.__athOffline&&__athOffline($o)", null) }
        getSystemService(ConnectivityManager::class.java).registerDefaultNetworkCallback(network)
        Playback.command = { name, value -> main.post { run(name, value) } }
    }

    override fun onNewIntent(intent: Intent) { super.onNewIntent(intent); wanted(intent) }
    /** "athenaeum:read/12", from a widget. Anybody may send one: it opens a page of the interface, by its number, and nothing else. */
    private fun wanted(intent: Intent?) {
        val what = intent?.data?.takeIf { it.scheme == "athenaeum" }?.schemeSpecificPart ?: return
        if (!what.matches(Regex("(item|read|listen)/\\d{1,9}"))) return
        later = what; if (shown) go()
    }
    private fun go() { val what = later ?: return; later = null; web.evaluateJavascript("window.__athApp&&__athApp('go','$what')", null) }

    // ------------------------------------------------------------------ the page

    @SuppressLint("SetJavaScriptEnabled")
    private fun makeWebView() {
        web = WebView(this)
        web.setBackgroundColor(barColour)
        web.overScrollMode = View.OVER_SCROLL_NEVER
        root.addView(web, 0, FrameLayout.LayoutParams(MATCH_PARENT, MATCH_PARENT))
        web.settings.apply {
            javaScriptEnabled = true
            domStorageEnabled = true
            mediaPlaybackRequiresUserGesture = false
            allowFileAccess = false
            allowContentAccess = false
            mixedContentMode = WebSettings.MIXED_CONTENT_NEVER_ALLOW
            setSupportMultipleWindows(true)
            userAgentString = "$userAgentString AthenaeumAndroid/${BuildConfig.VERSION_NAME}"
        }
        CookieManager.getInstance().setAcceptCookie(true)
        // Keep the page alive while it plays with the screen off.
        web.setRendererPriorityPolicy(WebView.RENDERER_PRIORITY_IMPORTANT, false)
        web.webViewClient = Client()
        web.webChromeClient = Chrome()
        web.setDownloadListener { url, agent, disposition, type, _ -> download(url, agent, disposition, type) }
    }

    /** Opens the channel to one address only, and puts page.js in front of that address's pages. */
    private fun allow(origin: String, withPage: Boolean) {
        WebViewCompat.removeWebMessageListener(web, CHANNEL)
        script?.remove(); script = null
        WebViewCompat.addWebMessageListener(web, CHANNEL, setOf(origin)) { _, message, _, isMainFrame, reply -> if (isMainFrame) heard(message.data ?: "", reply) }
        if (withPage && WebViewFeature.isFeatureSupported(WebViewFeature.DOCUMENT_START_SCRIPT)) script = WebViewCompat.addDocumentStartJavaScript(web, pageScript, setOf(origin))
    }

    private val pageScript by lazy {
        "(()=>{const APP={platform:'android',version:'${BuildConfig.VERSION_NAME}',post:(type,data)=>$CHANNEL.postMessage(JSON.stringify({type,...data}))};\n" +
            getAssets().open("page.js").bufferedReader().use { it.readText() } + "\n})()"
    }

    private fun open(url: String) {
        server = url
        problem = null
        clearHistory = true
        shown = false
        allow(originOf(url), true)
        Offline.use(url, null)
        setOffline(Offline.ready && getSystemService(ConnectivityManager::class.java).activeNetwork == null)
        web.loadUrl(url)
        if (offline) return
        thread { store.portal = Finder.portalHost(url) ?: return@thread }
        // Away from home, a server can take minutes to not answer: the books kept here do not wait for it.
        if (Offline.ready) thread { if (!Finder.alive(url)) main.post { if (server == url && !shown && !offline) leave() } }
    }

    // ------------------------------------------------------------------ without the server

    private val network = object : ConnectivityManager.NetworkCallback() {
        override fun onAvailable(network: Network) { Offline.go(); main.postDelayed(look, 1500) }
        override fun onLost(network: Network) { main.post { if (server != null && shown && Offline.ready) setOffline(true) } }
    }

    /** Out of reach: ask again from time to time. */
    private val look = object : Runnable {
        override fun run() {
            main.removeCallbacks(this)
            val url = server ?: return
            if (!offline) return
            thread { val back = Finder.alive(url); main.post { if (server == url && offline) { if (back) { setOffline(false); Offline.go() } else main.postDelayed(this, 45_000) } } }
        }
    }

    private fun setOffline(on: Boolean) {
        val change = offline != on
        offline = on
        Offline.offline = on
        main.removeCallbacks(look)
        if (on) main.postDelayed(look, 45_000)
        if (change) Offline.state()
    }

    /** The page did not come: the one kept on the device instead. */
    private fun leave() {
        android.util.Log.i("Athenaeum", "The server does not answer: the books kept here")
        tries = 0
        setOffline(true)
        main.post { web.loadUrl(server ?: return@post) }
    }

    /** What the page asks about the books kept here. */
    private fun kept(m: JSONObject) {
        val args = m.optJSONObject("args") ?: JSONObject()
        when (m.optString("method")) {
            "hello" -> { Offline.use(server ?: return, args.optString("user")); Offline.state() }
            "save" -> {
                if (args.optString("id") != Offline.SHELL) mayNotify()
                thread { Offline.save(args.optString("id"), args.optString("version"), args.opt("info"), args.optJSONArray("files") ?: JSONArray()) }
            }
            "remove" -> Offline.remove(args.optString("id"))
            "retry" -> Offline.retry()
            "wifiOnly" -> { Offline.wifiOnly = args.optBoolean("on"); Offline.state() }
            // A request of the page failed: is it the server, or the page?
            "lost" -> { val url = server ?: return; if (!offline && Offline.ready) thread { if (!Finder.alive(url)) main.post { if (server == url) setOffline(true) } } }
        }
    }

    private fun mayNotify() {
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) askNotifications.launch(Manifest.permission.POST_NOTIFICATIONS)
    }

    private fun connect(because: JSONObject?) {
        server = null
        problem = because
        clearHistory = true
        setReading(false)
        Playback.update(this, null)
        allow(HOME, false)
        web.loadUrl("$HOME/connect/index.html")
    }

    private fun failed(url: String, code: String) {
        if (server == null) return
        if (Offline.ready) {
            // The load that was given up can still report its end: that is not a failure of the pages kept here.
            if (!offline) leave() else if (!shown && ++tries < 4) main.postDelayed({ if (server != null && offline && !shown) web.loadUrl(server!!) }, 400)
            return
        }
        connect(JSONObject().put("url", server ?: url).put("code", code))
    }

    private fun originOf(url: String) = Uri.parse(url).let { "${it.scheme}://${it.encodedAuthority}" }
    private fun isHere(uri: Uri): Boolean = server?.let { originOf(it) == "${uri.scheme}://${uri.encodedAuthority}" || uri.host == Uri.parse(it).host } == true
    private fun isPortal(uri: Uri) = uri.host != null && uri.host == store.portal && uri.scheme == "https"

    private inner class Client : WebViewClient() {
        override fun shouldInterceptRequest(view: WebView, request: WebResourceRequest): WebResourceResponse? =
            if (request.url.host == Uri.parse(HOME).host) assets.shouldInterceptRequest(request.url) else fromHere(request)

        /** Called off the main thread. Null: ask the server. */
        private fun fromHere(request: WebResourceRequest): WebResourceResponse? {
            val key = Offline.keyOf(request.url.toString()) ?: return null
            if (request.method != "GET") return if (offline) Offline.nothing() else null
            // Every page of the interface is the same document.
            if (request.isForMainFrame) return if (offline) Offline.answer("", null) else null
            val range = request.requestHeaders.entries.firstOrNull { it.key.equals("Range", true) }?.value
            if (offline) return Offline.answer(key, range) ?: Offline.nothing()
            return if (Offline.heavy(key)) Offline.answer(key, range) else null
        }

        override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest): Boolean {
            if (!request.isForMainFrame || isHere(request.url) || isPortal(request.url)) return false
            outside(request.url)
            return true
        }

        override fun onPageCommitVisible(view: WebView, url: String) { loaded = true; if (server != null && isHere(Uri.parse(url))) shown = true }

        override fun onPageStarted(view: WebView, url: String, favicon: Bitmap?) {
            if (clearHistory) { clearHistory = false; main.postDelayed({ view.clearHistory() }, 300) }
        }

        override fun onPageFinished(view: WebView, url: String) {
            loaded = true
            if (clearHistory) { clearHistory = false; view.clearHistory() }
            if (server != null && script == null && isHere(Uri.parse(url))) view.evaluateJavascript(pageScript, null)
            CookieManager.getInstance().flush()
        }

        override fun onReceivedError(view: WebView, request: WebResourceRequest, error: WebResourceError) {
            if (!request.isForMainFrame) return
            loaded = true
            failed(request.url.toString(), when (error.errorCode) { ERROR_TIMEOUT -> "timeout"; ERROR_FAILED_SSL_HANDSHAKE -> "tls"; else -> "unreachable" })
        }

        // A proxy that answers for a stopped server.
        override fun onReceivedHttpError(view: WebView, request: WebResourceRequest, response: WebResourceResponse) {
            if (request.isForMainFrame && isHere(request.url) && (response.statusCode in 502..504 || response.statusCode in 520..530)) failed(request.url.toString(), "unreachable")
        }

        @SuppressLint("WebViewClientOnReceivedSslError")
        override fun onReceivedSslError(view: WebView, handler: SslErrorHandler, error: SslError) {
            handler.cancel()
            if (isHere(Uri.parse(error.url))) failed(error.url, "tls")
        }

        override fun onRenderProcessGone(view: WebView, detail: RenderProcessGoneDetail): Boolean {
            // Android took the page's memory back: start it again rather than closing the app.
            root.removeView(web)
            web.destroy()
            script = null
            Playback.update(this@MainActivity, null)
            makeWebView()
            server?.let { open(it) } ?: connect(problem)
            return true
        }
    }

    private inner class Chrome : WebChromeClient() {
        override fun onShowFileChooser(view: WebView, callback: ValueCallback<Array<Uri>>, params: FileChooserParams): Boolean {
            choosing?.onReceiveValue(null)
            choosing = callback
            if (params.isCaptureEnabled && params.acceptTypes.any { it.startsWith("image") }) { withCamera { if (it) shoot() else { choosing?.onReceiveValue(null); choosing = null } }; return true }
            return try { chooser.launch(params.createIntent()); true } catch (_: ActivityNotFoundException) { choosing = null; false }
        }

        // Only the camera, and only for the server that is open.
        override fun onPermissionRequest(request: PermissionRequest) {
            if (!isHere(request.origin) || request.resources.none { it == PermissionRequest.RESOURCE_VIDEO_CAPTURE }) return request.deny()
            withCamera { if (it) request.grant(arrayOf(PermissionRequest.RESOURCE_VIDEO_CAPTURE)) else request.deny() }
        }

        // Links that open a new tab (Goodreads, sources): the phone's browser.
        override fun onCreateWindow(view: WebView, isDialog: Boolean, isUserGesture: Boolean, result: Message): Boolean {
            val catcher = WebView(this@MainActivity)
            catcher.webViewClient = object : WebViewClient() {
                override fun shouldOverrideUrlLoading(v: WebView, request: WebResourceRequest): Boolean { outside(request.url); v.post { v.destroy() }; return true }
            }
            (result.obj as WebView.WebViewTransport).webView = catcher
            result.sendToTarget()
            return true
        }

        override fun onShowCustomView(view: View, callback: CustomViewCallback) {
            leaveFullView?.onCustomViewHidden()
            fullView?.let { root.removeView(it) }
            fullView = view; leaveFullView = callback
            view.setBackgroundColor(Color.BLACK)
            root.addView(view, FrameLayout.LayoutParams(MATCH_PARENT, MATCH_PARENT))
            layout()
        }

        override fun onHideCustomView() {
            fullView?.let { root.removeView(it) }
            fullView = null; leaveFullView = null
            layout()
        }
    }

    private fun outside(uri: Uri) {
        if (uri.scheme !in listOf("http", "https", "mailto")) return
        try { startActivity(Intent(Intent.ACTION_VIEW, uri).addCategory(Intent.CATEGORY_BROWSABLE)) } catch (_: ActivityNotFoundException) { }
    }

    private fun download(url: String, agent: String, disposition: String?, type: String?) {
        if (!url.startsWith("http")) return
        val name = URLUtil.guessFileName(url, disposition, type)
        val request = DownloadManager.Request(Uri.parse(url)).setMimeType(type).setTitle(name).addRequestHeader("User-Agent", agent)
            .setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE_NOTIFY_COMPLETED)
        CookieManager.getInstance().getCookie(url)?.let { request.addRequestHeader("Cookie", it) }
        // Android 10 and later write to Downloads without asking; before, the app's own folder.
        if (Build.VERSION.SDK_INT >= 29) request.setDestinationInExternalPublicDir(Environment.DIRECTORY_DOWNLOADS, name)
        else request.setDestinationInExternalFilesDir(this, Environment.DIRECTORY_DOWNLOADS, name)
        getSystemService(DownloadManager::class.java).enqueue(request)
        Toast.makeText(this, getString(R.string.downloading, name), Toast.LENGTH_SHORT).show()
    }

    // ------------------------------------------------------------------ what the pages say

    private fun heard(text: String, reply: JavaScriptReplyProxy) {
        val m = try { JSONObject(text) } catch (_: JSONException) { return }
        if (server == null) { asked(m, reply); return }
        when (m.optString("type")) {
            "player" -> playing(m.optJSONObject("now"))
            "reader" -> setReading(m.optBoolean("open"))
            "theme" -> colour(m.optString("background"))
            "server" -> connect(null)
            "settings" -> settings()
            "offline" -> kept(m)
            "voice" -> voice.heard(m)
            "ready" -> go()
        }
    }

    private fun playing(o: JSONObject?) {
        val now = o?.let {
            fun text(k: String) = if (it.isNull(k)) null else it.optString(k)
            NowPlaying(it.optInt("id"), text("title").orEmpty(), text("author").orEmpty(), text("album").orEmpty(), text("cover")?.takeIf { c -> isHere(Uri.parse(c)) }, it.optBoolean("playing"),
                it.optDouble("position", 0.0), it.optDouble("duration", 0.0), it.optDouble("rate", 1.0).toFloat(), text("chapter")?.ifBlank { null }, it.optBoolean("chapters"))
        }
        if (now?.playing == true && Playback.now == null) mayNotify()
        Playback.update(this, now)
    }

    /** Questions of the "which server?" page (connect.js). */
    private fun asked(m: JSONObject, reply: JavaScriptReplyProxy) {
        val id = m.optInt("id")
        val args = m.optJSONObject("args") ?: JSONObject()
        fun answer(result: Any?) = main.post { try { reply.postMessage(JSONObject().put("id", id).put("result", result ?: JSONObject.NULL).toString()) } catch (_: Exception) { } }
        fun refuse(code: String) = main.post { try { reply.postMessage(JSONObject().put("id", id).put("error", code).toString()) } catch (_: Exception) { } }
        when (m.optString("method")) {
            "state" -> answer(JSONObject().put("servers", JSONArray(store.servers.map { it.json() })).put("version", BuildConfig.VERSION_NAME).put("lang", Locale.getDefault().language).put("problem", problem ?: JSONObject.NULL))
            "check" -> thread { try { answer(Finder.check(args.optString("address")).json()) } catch (e: ServerProblem) { refuse(e.code) } }
            "scan" -> thread { answer(JSONArray(Finder.scan(this).map { it.json() })) }
            "open" -> { val s = Server(args.optString("url"), args.optString("name", "Athenaeum")); store.remember(s); answer(null); open(s.url) }
            "forget" -> { store.forget(args.optString("url")); Offline.forget(args.optString("url")); answer(null) }
            else -> refuse("invalid")
        }
    }

    private fun run(name: String, value: Double = 0.0) { if (server != null) web.evaluateJavascript("window.__athApp&&__athApp('$name',$value)", null) }

    // ------------------------------------------------------------------ screen

    private fun setReading(on: Boolean) {
        reading = on
        if (on && store.keepAwake) window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON) else window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        layout()
    }

    /** Page inside the bars, or all the screen when reading. */
    private fun layout() {
        val whole = fullView != null || reading && store.fullScreen
        val bars = WindowCompat.getInsetsController(window, root)
        bars.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        if (whole) bars.hide(WindowInsetsCompat.Type.systemBars()) else bars.show(WindowInsetsCompat.Type.systemBars())
        val i = insets ?: return
        val edge = i.getInsets(if (whole) WindowInsetsCompat.Type.displayCutout() else WindowInsetsCompat.Type.systemBars() or WindowInsetsCompat.Type.displayCutout())
        val keyboard = i.getInsets(WindowInsetsCompat.Type.ime())
        root.setPadding(edge.left, edge.top, edge.right, maxOf(edge.bottom, keyboard.bottom))
    }

    /** The bars take the colour of the theme chosen in Athenaeum. */
    private fun colour(css: String) {
        val c = try {
            val rgb = Regex("""rgba?\((\d+)[, ]+(\d+)[, ]+(\d+)""").find(css)
            if (rgb != null) rgb.groupValues.let { Color.rgb(it[1].toInt(), it[2].toInt(), it[3].toInt()) }
            else Color.parseColor(if (css.length == 4) css.replace(Regex("([0-9a-fA-F])"), "$1$1") else css)
        } catch (_: IllegalArgumentException) { return }
        barColour = c
        root.setBackgroundColor(c)
        web.setBackgroundColor(c)
        val light = Color.luminance(c) > 0.5f
        WindowCompat.getInsetsController(window, root).apply { isAppearanceLightStatusBars = light; isAppearanceLightNavigationBars = light }
    }

    private fun settings() {
        val labels = arrayOf(getString(R.string.keep_awake), getString(R.string.full_screen), getString(R.string.volume_pages))
        val on = booleanArrayOf(store.keepAwake, store.fullScreen, store.volumePages)
        val title = SpannableStringBuilder("Athenaeum ${BuildConfig.VERSION_NAME}\n").append(getString(R.string.credit), RelativeSizeSpan(0.62f), Spanned.SPAN_EXCLUSIVE_EXCLUSIVE)
        AlertDialog.Builder(this).setTitle(title)
            .setMultiChoiceItems(labels, on) { _, which, checked -> when (which) { 0 -> store.keepAwake = checked; 1 -> store.fullScreen = checked; else -> store.volumePages = checked }; setReading(reading) }
            .setPositiveButton(R.string.close, null)
            .setNeutralButton(R.string.change_server) { _, _ -> connect(null) }
            .setNegativeButton(R.string.reload) { _, _ -> web.reload() }.show()
    }

    // ------------------------------------------------------------------ keys

    private fun back() {
        if (leaveFullView != null) { leaveFullView?.onCustomViewHidden(); return }
        if (server == null) {
            // "Change server" was a mistake: back to the one that was open.
            val usual = store.current
            if (usual != null && problem == null) open(usual) else moveTaskToBack(true)
            return
        }
        web.evaluateJavascript("window.__athApp&&__athApp('back',0)") { closed ->
            if (closed == "true") return@evaluateJavascript
            if (web.canGoBack()) web.goBack() else moveTaskToBack(true)
        }
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        val way = when (event.keyCode) { KeyEvent.KEYCODE_VOLUME_DOWN -> 1.0; KeyEvent.KEYCODE_VOLUME_UP -> -1.0; else -> 0.0 }
        // While a book is read aloud, these keys are for the volume.
        if (way != 0.0 && reading && store.volumePages && Playback.now?.playing != true) {
            if (event.action == KeyEvent.ACTION_DOWN && event.repeatCount == 0) run("page", way)
            return true
        }
        return super.dispatchKeyEvent(event)
    }

    // The page is never paused: it saves the place in the book and keeps playing by itself.
    override fun onStop() { CookieManager.getInstance().flush(); BookWidget.tell(this); super.onStop() }

    override fun onStart() { super.onStart(); main.postDelayed(look, 500); Offline.go() }

    override fun onDestroy() {
        try { getSystemService(ConnectivityManager::class.java).unregisterNetworkCallback(network) } catch (_: IllegalArgumentException) { }
        main.removeCallbacks(look)
        Offline.tell = null
        voice.close()
        if (isFinishing) { Playback.command = null; Playback.update(this, null) }
        if (::web.isInitialized) { root.removeView(web); web.destroy() }
        super.onDestroy()
    }

    private companion object {
        const val CHANNEL = "AthNative"
        const val HOME = "https://appassets.androidplatform.net"
    }
}

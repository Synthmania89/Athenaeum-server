package io.github.synthmania89.athenaeum

import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.BitmapShader
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.RectF
import android.graphics.Shader
import android.net.Uri
import android.os.Bundle
import android.view.View
import android.widget.RemoteViews
import org.json.JSONException
import org.json.JSONObject
import java.io.IOException
import kotlin.concurrent.thread

/** One book of the home page, as a widget shows it. */
private class Seen(val id: Int, val title: String, val by: String, val cover: String?, val done: Double, val audio: Boolean)

/** What the person is in the middle of, kept between two visits so that a widget is never empty while the server is away. */
private object Shelf {
    fun read(context: Context): List<Seen> {
        val prefs = context.getSharedPreferences("widgets", Context.MODE_PRIVATE)
        val text = try { House.get(context, "api/home").also { prefs.edit().putString("home", slim(it)).apply() } } catch (e: IOException) {
            // Signed out: nothing of that person stays on the first screen of the phone.
            if (e is House.Refused && e.code == 401 || House.server(context) == null) { prefs.edit().clear().apply(); return emptyList() }
            prefs.getString("home", null) ?: return emptyList()
        } catch (_: JSONException) { return emptyList() }
        return try { val h = JSONObject(text); (list(h, "continueItems") + list(h, "upNext")).distinctBy { it.id } } catch (_: JSONException) { emptyList() }
    }
    private fun slim(home: String) = JSONObject(home).let { h -> JSONObject().put("continueItems", h.optJSONArray("continueItems")).put("upNext", h.optJSONArray("upNext")).toString() }
    private fun list(h: JSONObject, name: String): List<Seen> = h.optJSONArray(name)?.let { a -> (0 until minOf(a.length(), 8)).map { a.getJSONObject(it) } }.orEmpty().map { e ->
        val i = e.getJSONObject("item"); val series = e.optString("seriesName"); val p = i.optJSONObject("progress")
        val title = (if (i.isNull("title")) null else i.optString("title").ifBlank { null }) ?: listOfNotNull(series, if (i.isNull("numberLabel")) null else i.optString("numberLabel")).joinToString(" ")
        Seen(i.getInt("id"), title, if (!e.isNull("authors")) e.optString("authors").substringBefore(',') else if (title == series) "" else series, House.key(i, if (e.isNull("seriesCover")) null else e.optString("seriesCover")), p?.optDouble("percent", 0.0) ?: 0.0, i.optString("format") == "audio")
    }
}

abstract class BookWidget : AppWidgetProvider() {
    abstract fun draw(context: Context, books: List<Any>, options: Bundle): RemoteViews

    override fun onUpdate(context: Context, manager: AppWidgetManager, ids: IntArray) = refresh(context, manager, ids)
    override fun onAppWidgetOptionsChanged(context: Context, manager: AppWidgetManager, id: Int, options: Bundle) = refresh(context, manager, intArrayOf(id))
    private fun refresh(context: Context, manager: AppWidgetManager, ids: IntArray) {
        if (ids.isEmpty()) return
        val wait = goAsync()
        thread { try { val books = Shelf.read(context); for (id in ids) manager.updateAppWidget(id, draw(context, books, manager.getAppWidgetOptions(id))) } finally { wait.finish() } }
    }

    companion object {
        private var last = 0L
        /** The page saved a place, or was left: not more than once a minute. */
        fun tell(context: Context, now: Boolean = false) {
            val t = System.currentTimeMillis(); if (!now && t - last < 60_000) return; last = t
            val manager = AppWidgetManager.getInstance(context) ?: return
            for (kind in listOf(ContinueWidget::class.java, ShelfWidget::class.java)) {
                val ids = manager.getAppWidgetIds(ComponentName(context, kind)); if (ids.isNotEmpty()) context.sendBroadcast(Intent(context, kind).setAction(AppWidgetManager.ACTION_APPWIDGET_UPDATE).putExtra(AppWidgetManager.EXTRA_APPWIDGET_IDS, ids))
            }
        }
        internal fun open(context: Context, what: String, id: Int): PendingIntent =
            PendingIntent.getActivity(context, 0, Intent(context, MainActivity::class.java).setAction(Intent.ACTION_VIEW).setData(Uri.parse("athenaeum:$what/$id")).setFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP), PendingIntent.FLAG_IMMUTABLE)
        /** Rounded, as the covers of the interface are. */
        internal fun cover(context: Context, key: String?, height: Int): Bitmap? {
            val p = House.picture(context, key, height) ?: return null; val w = (height * p.width / p.height.toFloat()).toInt().coerceIn(1, height); val out = Bitmap.createBitmap(w, height, Bitmap.Config.ARGB_8888)
            val shader = BitmapShader(Bitmap.createScaledBitmap(p, w, height, true), Shader.TileMode.CLAMP, Shader.TileMode.CLAMP); Canvas(out).drawRoundRect(RectF(0f, 0f, w.toFloat(), height.toFloat()), height / 22f, height / 22f, Paint(Paint.ANTI_ALIAS_FLAG).apply { this.shader = shader }); return out
        }
    }
}

/** The book that is open: its cover, how far, and one press to go on. */
class ContinueWidget : BookWidget() {
    override fun draw(context: Context, books: List<Any>, options: Bundle): RemoteViews {
        val v = RemoteViews(context.packageName, R.layout.widget_continue); val b = books.firstOrNull() as Seen?
        v.setViewVisibility(R.id.w_book, if (b != null) View.VISIBLE else View.GONE); v.setViewVisibility(R.id.w_empty, if (b == null) View.VISIBLE else View.GONE)
        if (b == null) { v.setOnClickPendingIntent(R.id.w_root, open(context, "home", 0)); return v }
        v.setTextViewText(R.id.w_title, b.title); v.setTextViewText(R.id.w_by, b.by); v.setProgressBar(R.id.w_bar, 1000, (b.done * 1000).toInt(), false); v.setTextViewText(R.id.w_done, "${(b.done * 100).toInt()} %")
        cover(context, b.cover, 300)?.let { v.setImageViewBitmap(R.id.w_cover, it) } ?: v.setImageViewResource(R.id.w_cover, R.drawable.ic_owl)
        v.setImageViewResource(R.id.w_go, if (b.audio) R.drawable.ic_play else R.drawable.ic_book); v.setContentDescription(R.id.w_go, context.getString(if (b.audio) R.string.play else R.string.w_read))
        v.setOnClickPendingIntent(R.id.w_root, open(context, "item", b.id)); v.setOnClickPendingIntent(R.id.w_go, open(context, if (b.audio) "listen" else "read", b.id)); return v
    }
}

/** A plank with the covers of what is open and of what comes next. */
class ShelfWidget : BookWidget() {
    override fun draw(context: Context, books: List<Any>, options: Bundle): RemoteViews {
        val v = RemoteViews(context.packageName, R.layout.widget_shelf); v.removeAllViews(R.id.w_row)
        val room = options.getInt(AppWidgetManager.OPTION_APPWIDGET_MIN_WIDTH, 300); val most = (room / 78).coerceIn(2, 7)
        v.setViewVisibility(R.id.w_empty, if (books.isEmpty()) View.VISIBLE else View.GONE); if (books.isEmpty()) v.setOnClickPendingIntent(R.id.w_root, open(context, "home", 0))
        for (b in books.take(most)) {
            b as Seen; val one = RemoteViews(context.packageName, R.layout.widget_cover)
            cover(context, b.cover, 260)?.let { one.setImageViewBitmap(R.id.w_cover, it) } ?: one.setImageViewResource(R.id.w_cover, R.drawable.ic_owl)
            one.setContentDescription(R.id.w_cover, b.title); one.setProgressBar(R.id.w_bar, 1000, (b.done * 1000).toInt(), false); one.setViewVisibility(R.id.w_bar, if (b.done > 0) View.VISIBLE else View.INVISIBLE)
            one.setOnClickPendingIntent(R.id.w_one, open(context, "item", b.id)); v.addView(R.id.w_row, one)
        }
        return v
    }
}

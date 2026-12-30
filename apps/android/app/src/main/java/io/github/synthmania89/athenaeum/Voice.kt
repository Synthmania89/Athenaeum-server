package io.github.synthmania89.athenaeum

import android.content.Context
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.speech.tts.TextToSpeech
import android.speech.tts.UtteranceProgressListener
import org.json.JSONArray
import org.json.JSONObject
import java.util.Locale

/** The voice of the phone, lent to the page: a page inside an app has none of its own. It is woken up the first time that a book asks for it. */
class Voice(private val context: Context, private val tell: (JSONObject) -> Unit) {
    private val main = Handler(Looper.getMainLooper())
    private var tts: TextToSpeech? = null
    private var ready = false
    private var next: JSONObject? = null

    fun heard(args: JSONObject) { when (args.optString("do")) { "wake" -> wake(); "speak" -> speak(args); "stop" -> { next = null; tts?.stop() } } }

    private fun wake() {
        if (tts != null) { if (ready) voices(); return }
        tts = TextToSpeech(context) { status -> main.post {
            ready = status == TextToSpeech.SUCCESS
            if (!ready) { next?.let { spoken(it.optString("id"), false) }; next = null; tts?.shutdown(); tts = null; return@post }
            tts?.setOnUtteranceProgressListener(object : UtteranceProgressListener() {
                override fun onStart(id: String) {}
                override fun onDone(id: String) = spoken(id, true)
                @Deprecated("Deprecated in Java") override fun onError(id: String) = spoken(id, false)
                override fun onError(id: String, code: Int) = spoken(id, false)
            })
            voices(); next?.let { next = null; speak(it) }
        } }
    }
    private fun voices() {
        val list = try { tts?.voices.orEmpty().filter { !it.features.orEmpty().contains(TextToSpeech.Engine.KEY_FEATURE_NOT_INSTALLED) } } catch (_: Exception) { emptyList() }
        // The engines give their voices names for machines: the language says more, and a number for the second one.
        val seen = HashMap<String, Int>(); val out = JSONArray()
        for (v in list.sortedWith(compareBy({ it.isNetworkConnectionRequired }, { -it.quality }))) { val name = v.locale.getDisplayName(Locale.getDefault()); val n = (seen[name] ?: 0) + 1; seen[name] = n; out.put(JSONObject().put("id", v.name).put("name", if (n > 1) "$name $n" else name).put("lang", v.locale.toLanguageTag()).put("here", !v.isNetworkConnectionRequired)) }
        tell(JSONObject().put("voices", out))
    }
    private fun speak(o: JSONObject) {
        val t = tts; if (t == null || !ready) { next = o; wake(); return }
        val name = o.optString("voice"); val voice = try { t.voices?.firstOrNull { it.name == name } } catch (_: Exception) { null }
        if (voice != null) t.voice = voice else if (o.optString("lang").isNotEmpty()) t.language = Locale.forLanguageTag(o.optString("lang"))
        t.setSpeechRate(o.optDouble("rate", 1.0).toFloat().coerceIn(.3f, 4f)); val id = o.optString("id")
        if (t.speak(o.optString("text").take(TextToSpeech.getMaxSpeechInputLength() - 1), TextToSpeech.QUEUE_FLUSH, Bundle(), id) != TextToSpeech.SUCCESS) spoken(id, false)
    }
    private fun spoken(id: String, ok: Boolean) { main.post { tell(JSONObject().put("spoken", id).put("ok", ok)) } }
    fun close() { tts?.shutdown(); tts = null; ready = false }
}

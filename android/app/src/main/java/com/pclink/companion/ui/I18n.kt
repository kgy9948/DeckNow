package com.pclink.companion.ui

import android.content.Context
import androidx.compose.material3.LocalTextStyle
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.TextLayoutResult
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.TextUnit
import java.util.Locale

/**
 * 다국어 (한국어 · English). 코드는 한국어 문자열을 그대로 쓰고, 화면에 보일 때만 바꾼다
 * (저장 값 · 비교는 한국어 그대로라 동작이 바뀌지 않음). PC 의 DeckNow · ReNow 와 같은 표(assets/i18n_en.tsv)와 같은 방식:
 * 그대로 → {0} 틀 → 아는 조각 바꾸기. pref: "auto"(기기 언어) · "ko" · "en".
 */
object I18n {
    var pref by mutableStateOf("auto"); private set
    /** 바뀌면 화면 전체가 다시 그려지도록 상태로 둔다 */
    var en by mutableStateOf(false); private set

    private val exact = HashMap<String, String>()
    private val patterns = ArrayList<Triple<Regex, String, Int>>()
    private val frags = ArrayList<Pair<String, String>>()
    private val cache = HashMap<String, String>()
    private var loaded = false
    private val hangul = Regex("[가-힣]")
    private val ph = Regex("""\{(\d+)\}""")
    private var app: Context? = null

    fun init(ctx: Context) {
        app = ctx.applicationContext
        val p = ctx.getSharedPreferences("pclink", Context.MODE_PRIVATE).getString("lang", "auto") ?: "auto"
        set(p, save = false)
    }

    fun set(p: String, save: Boolean = true) {
        pref = if (p == "ko" || p == "en") p else "auto"
        en = pref == "en" || (pref == "auto" && Locale.getDefault().language != "ko")
        synchronized(cache) { cache.clear() }
        if (en) load()
        if (save) app?.getSharedPreferences("pclink", Context.MODE_PRIVATE)?.edit()?.putString("lang", pref)?.apply()
    }

    private fun unesc(s: String): String {
        if (s.indexOf('\\') < 0) return s
        val sb = StringBuilder(s.length); var i = 0
        while (i < s.length) {
            val c = s[i]
            if (c == '\\' && i + 1 < s.length) { val n = s[++i]; sb.append(when (n) { 'n' -> '\n'; 't' -> '\t'; else -> n }) } else sb.append(c)
            i++
        }
        return sb.toString()
    }

    private fun load() = synchronized(cache) {
        if (loaded) return
        loaded = true
        try {
            app?.assets?.open("i18n_en.tsv")?.bufferedReader(Charsets.UTF_8)?.useLines { lines ->
                lines.forEach { line ->
                    if (line.isEmpty() || line[0] == '#') return@forEach
                    val tab = line.indexOf('\t'); if (tab <= 0) return@forEach
                    val ko = unesc(line.substring(0, tab)); val e = unesc(line.substring(tab + 1))
                    if (ph.containsMatchIn(ko)) {
                        val sb = StringBuilder("^"); var last = 0; var lit = 0
                        ph.findAll(ko).forEach { m ->
                            val part = ko.substring(last, m.range.first)
                            sb.append(Regex.escape(part)); lit += part.length
                            sb.append("(?<p").append(m.groupValues[1]).append(">.*?)")
                            last = m.range.last + 1
                        }
                        val tail = ko.substring(last); sb.append(Regex.escape(tail)).append('$'); lit += tail.length
                        if (lit == 0 || !hangul.containsMatchIn(ko)) return@forEach
                        try { patterns.add(Triple(Regex(sb.toString(), RegexOption.DOT_MATCHES_ALL), e, lit)) } catch (_: Exception) {}
                    } else {
                        exact[ko] = e
                        val t = ko.trim()
                        if (t != ko && !exact.containsKey(t)) exact[t] = e.trim()
                        if (hangul.findAll(t).count() >= 2) frags.add(t to e.trim())
                    }
                }
            }
            patterns.sortByDescending { it.third }
            frags.sortByDescending { it.first.length }
        } catch (_: Exception) {}
    }

    /** 실행 중에 알게 된 글 (PC 의 다른 Now 앱이 알려 준 동작 이름). 앱에 든 표가 먼저 */
    fun add(ko: String, e: String) {
        if (en) load()
        synchronized(cache) { if (!exact.containsKey(ko)) { exact[ko] = e; cache.remove(ko) } }
    }

    /** 화면에 보일 글자. 한국어 설정이거나 한글이 없으면 그대로 */
    fun t(s: String): String {
        if (!en || s.isEmpty() || !hangul.containsMatchIn(s)) return s
        synchronized(cache) {
            cache[s]?.let { return it }
            val r = find(s, 0)
            if (cache.size > 4000) cache.clear()
            cache[s] = r
            return r
        }
    }

    /** 표에 꼭 맞는 것만 (사용자가 지은 이름 · 덱 버튼 이름 등은 조각 바꾸기를 하지 않음) */
    fun exactly(s: String): String {
        if (!en || s.isEmpty()) return s
        synchronized(cache) { return exact[s] ?: exact[s.trim()] ?: s }
    }

    private fun find(s: String, depth: Int): String {
        exact[s]?.let { return it }
        val t = s.trim()
        if (t.length != s.length && t.isNotEmpty()) exact[t]?.let { e -> val i = s.indexOf(t); return s.substring(0, i) + e + s.substring(i + t.length) }
        if (s.indexOf('\n') >= 0) return s.split('\n').joinToString("\n") { if (hangul.containsMatchIn(it)) find(it, depth) else it }
        if (depth < 2) for ((re, e, _) in patterns) {
            val m = re.matchEntire(s) ?: continue
            return ph.replace(e) { x ->
                val g = try { m.groups["p" + x.groupValues[1]]?.value } catch (_: Exception) { null } ?: return@replace x.value
                if (hangul.containsMatchIn(g)) find(g, depth + 1) else g
            }
        }
        var r = s
        for ((ko, e) in frags) {
            if (r.indexOf(ko) < 0) continue
            r = r.replace(ko, e)
            if (!hangul.containsMatchIn(r)) break
        }
        return r
    }
}

/** 짧게: 화면에 보일 글자 */
fun tr(s: String) = I18n.t(s)

// ── material3.Text 를 같은 모양으로 감싼다: 이 패키지(ui)에서 Text(...) 를 쓰면 자동으로 번역된 글자가 보인다 ──
@Composable
fun Text(
    text: String, modifier: Modifier = Modifier, color: Color = Color.Unspecified, fontSize: TextUnit = TextUnit.Unspecified,
    fontStyle: FontStyle? = null, fontWeight: FontWeight? = null, fontFamily: FontFamily? = null, letterSpacing: TextUnit = TextUnit.Unspecified,
    textDecoration: TextDecoration? = null, textAlign: TextAlign? = null, lineHeight: TextUnit = TextUnit.Unspecified,
    overflow: TextOverflow = TextOverflow.Clip, softWrap: Boolean = true, maxLines: Int = Int.MAX_VALUE, minLines: Int = 1,
    onTextLayout: ((TextLayoutResult) -> Unit)? = null, style: TextStyle = LocalTextStyle.current
) = androidx.compose.material3.Text(
    if (I18n.en) I18n.t(text) else text, modifier, color, fontSize, fontStyle, fontWeight, fontFamily, letterSpacing, textDecoration, textAlign,
    lineHeight, overflow, softWrap, maxLines, minLines, onTextLayout, style
)

@Composable
fun Text(
    text: AnnotatedString, modifier: Modifier = Modifier, color: Color = Color.Unspecified, fontSize: TextUnit = TextUnit.Unspecified,
    fontStyle: FontStyle? = null, fontWeight: FontWeight? = null, fontFamily: FontFamily? = null, letterSpacing: TextUnit = TextUnit.Unspecified,
    textDecoration: TextDecoration? = null, textAlign: TextAlign? = null, lineHeight: TextUnit = TextUnit.Unspecified,
    overflow: TextOverflow = TextOverflow.Clip, softWrap: Boolean = true, maxLines: Int = Int.MAX_VALUE, minLines: Int = 1,
    inlineContent: Map<String, androidx.compose.foundation.text.InlineTextContent> = mapOf(),
    onTextLayout: (TextLayoutResult) -> Unit = {}, style: TextStyle = LocalTextStyle.current
) = androidx.compose.material3.Text(
    if (I18n.en && text.spanStyles.isEmpty() && text.paragraphStyles.isEmpty()) AnnotatedString(I18n.t(text.text)) else text,
    modifier, color, fontSize, fontStyle, fontWeight, fontFamily, letterSpacing, textDecoration, textAlign,
    lineHeight, overflow, softWrap, maxLines, minLines, inlineContent, onTextLayout, style
)

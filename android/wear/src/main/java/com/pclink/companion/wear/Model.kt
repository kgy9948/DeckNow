package com.pclink.companion.wear

import org.json.JSONArray
import org.json.JSONObject
import java.util.Locale

/** 한국어 기기면 한국어, 아니면 영어 */
fun t(ko: String, en: String): String = if (Locale.getDefault().language == "ko") ko else en

/** 덱 한 페이지 */
data class DeckPage(val id: String, val name: String, val buttons: List<DeckBtn>)

/**
 * 시계에 보이는 덱 버튼. 슬라이더 · 빈 칸은 시계에서 빼고, 다이얼은 '누르기' 만 쓴다.
 * 토글은 켜져 있으면 onLabel · onIcon · onColor 를 쓴다 (PC 덱 형식 그대로).
 */
data class DeckBtn(
    val id: String, val kind: String, val label: String, val icon: String, val color: String,
    val textColor: String?, val on: Boolean, val page: String?, val part: String?,
)

object DeckParse {
    private fun JSONObject.s(k: String): String? = if (has(k) && !isNull(k)) optString(k).takeIf { it.isNotEmpty() } else null
    private fun JSONArray.objs(): List<JSONObject> = (0 until length()).mapNotNull { optJSONObject(it) }

    fun pages(json: String): List<DeckPage> {
        val d = JSONObject(json)
        return (d.optJSONArray("pages") ?: JSONArray()).objs().mapIndexed { i, p ->
            DeckPage(p.s("id") ?: "p$i", p.s("name") ?: t("페이지 ${i + 1}", "Page ${i + 1}"),
                (p.optJSONArray("buttons") ?: JSONArray()).objs().mapNotNull(::button))
        }
    }

    /** 시계에서 누를 수 있는 버튼만 (없으면 null) */
    fun button(b: JSONObject): DeckBtn? {
        val kind = b.s("kind") ?: "button"
        val on = kind == "toggle" && b.optBoolean("state")
        val action = b.optJSONObject("action")
        val label = (if (on) b.s("onLabel") else null) ?: b.s("label") ?: ""
        val icon = (if (on) b.s("onIcon") else null) ?: b.s("icon") ?: if (kind == "folder") "folder" else "bolt"
        val color = (if (on) b.s("onColor") else null) ?: b.s("color") ?: "#3E63DD"
        val base = DeckBtn(b.s("id") ?: return null, kind, label, icon, color, b.s("textColor"), on, null, null)
        return when (kind) {
            "button", "toggle" -> when {
                // '페이지 이동' 버튼 (폴더 안의 '뒤로' 등): 시계에서 처리
                action?.optString("type") == "page" -> base.copy(kind = "page", page = action.s("page"))
                action == null && !b.has("doubleAction") && !b.has("longAction") && !b.has("tripleAction") -> null
                else -> base
            }
            "folder" -> b.s("page")?.let { base.copy(page = it) }
            "dial" -> if (b.has("press")) base.copy(part = "press") else null
            else -> null   // slider · empty
        }
    }

    /** 태블릿 전용이라 시계에 안 보이는 버튼 수 (안내용) */
    fun hiddenCount(json: String): Int {
        val d = JSONObject(json)
        return (d.optJSONArray("pages") ?: JSONArray()).objs().sumOf { p ->
            (p.optJSONArray("buttons") ?: JSONArray()).objs().count { (it.s("kind") ?: "button") != "empty" && button(it) == null }
        }
    }
}

/** "#RRGGBB" → ARGB (잘못되면 기본 파랑) */
fun parseColor(hex: String?, fallback: Long = 0xFF3E63DD): Long = try {
    val h = hex!!.removePrefix("#")
    when (h.length) { 6 -> 0xFF000000 or h.toLong(16); 8 -> h.toLong(16); else -> fallback }
} catch (_: Exception) { fallback }

/** 밝은 바탕이면 검은 글자 */
fun isLight(argb: Long): Boolean {
    val r = (argb shr 16) and 0xFF; val g = (argb shr 8) and 0xFF; val b = argb and 0xFF
    return (0.299 * r + 0.587 * g + 0.114 * b) > 170
}

/** "airhorn.mp3" → "airhorn" */
fun soundTitle(name: String): String = name.substringAfterLast('/').substringAfterLast('\\').substringBeforeLast('.')

/** 폰 경유(Data Layer) 요청 · 응답 형식: 폰 앱 WatchRelay 와 같다 */
object RelayWire {
    const val PATH = "/decknow/http"
    const val PHONE_CAPABILITY = "decknow_relay"
    fun request(method: String, path: String, body: String?): ByteArray =
        JSONObject().put("m", method).put("p", path).apply { if (body != null) put("b", body) }.toString().toByteArray()
    /** (코드, 본문) — 코드 0 = 폰에서 PC 에 못 닿음 / 폰에 PC 가 없음 */
    fun response(bytes: ByteArray): Pair<Int, String> {
        val o = JSONObject(String(bytes))
        return o.optInt("c") to o.optString("b")
    }
}

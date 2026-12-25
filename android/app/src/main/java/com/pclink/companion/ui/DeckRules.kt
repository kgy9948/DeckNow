package com.pclink.companion.ui

import org.json.JSONArray
import org.json.JSONObject
import java.util.Calendar

/**
 * 상황 덱: 앞 창 프로그램 · 시각 · 요일 · 기기에 맞는 페이지와 그 이유. PC 의 DeckRules.cs 와 같은 규칙 (tests/rules.json 으로 둘을 같이 시험).
 * 폰에서 정하므로 PC 가 예전 버전이어도 된다 (앞 창만 물어봄).
 */
object DeckRules {
    data class Hit(val key: String, val page: String, val why: List<String>)

    fun uses(deck: JSONObject?) = deck != null && (deck.optBoolean("autoSwitch") || (deck.optBoolean("rulesOn") && (deck.optJSONArray("rules")?.length() ?: 0) > 0))

    fun pick(deck: JSONObject, exe: String, now: Calendar, device: String): Hit? {
        val pages = deck.optJSONArray("pages")?.objects() ?: emptyList()
        if (deck.optBoolean("rulesOn")) deck.optJSONArray("rules")?.objects()?.forEachIndexed { i, r ->
            val page = r.optString("page")
            if (page.isNotEmpty() && pages.any { it.optString("id") == page }) why(r, exe, now, device)?.let { return Hit(r.optString("id").ifEmpty { "r$i" }, page, it) }
        }
        if (deck.optBoolean("autoSwitch") && exe.isNotEmpty())
            pages.firstOrNull { p -> list(p.optJSONArray("apps")).any { same(it, exe) } }?.let { return Hit("app:" + exe.lowercase(), it.optString("id"), listOf(appWhy(exe))) }
        return null
    }

    /** 조건이 모두 맞으면 이유들 (조건이 없으면 '늘'), 아니면 null */
    fun why(r: JSONObject, exe: String, now: Calendar, device: String): List<String>? {
        val why = ArrayList<String>()
        val apps = list(r.optJSONArray("apps"))
        if (apps.isNotEmpty()) { if (exe.isEmpty() || apps.none { same(it, exe) }) return null; why.add(appWhy(exe)) }
        val from = r.optString("from"); val to = r.optString("to"); val days = r.optString("days")
        val timed = minutes(from) >= 0 || minutes(to) >= 0
        val t = now.get(Calendar.HOUR_OF_DAY) * 60 + now.get(Calendar.MINUTE)
        if (timed && !inTime(from, to, t)) return null
        // 자정을 넘기는 시간대의 새벽 쪽은 전날 요일로 본다
        val dawn = timed && minutes(to) >= 0 && minutes(from) > minutes(to) && t < minutes(to)
        val day = ((now.get(Calendar.DAY_OF_WEEK) + 5 - (if (dawn) 1 else 0) + 7) % 7) + 1   // 월 = 1
        if (days.length in 1..6 && !days.contains('0' + day)) return null
        if (timed) why.add((if (minutes(from) >= 0) from else "00:00") + "–" + (if (minutes(to) >= 0) to else "24:00"))
        if (days.length in 1..6) why.add(dayText(days))
        val devs = list(r.optJSONArray("device"))
        if (devs.isNotEmpty()) { if (devs.none { it.equals(device, true) }) return null; why.add("이 기기") }
        return why.ifEmpty { listOf("늘") }
    }

    private fun appWhy(exe: String) = "앞 창 ${bare(exe)}"
    private fun bare(a: String) = a.trim().let { if (it.endsWith(".exe", true)) it.dropLast(4) else it }
    private fun same(a: String, exe: String) = bare(a).equals(bare(exe), true)
    fun list(a: JSONArray?): List<String> = if (a == null) emptyList() else (0 until a.length()).map { a.optString(it) }.filter { it.isNotEmpty() }
    const val DAYS = "월화수목금토일"
    fun dayText(days: String) = when (days) { "12345" -> "평일"; "67" -> "주말"; else -> days.filter { it in '1'..'7' }.toSortedSet().joinToString("·") { DAYS[it - '1'].toString() } }

    fun minutes(s: String): Int {
        val p = s.trim().split(':'); if (p.size != 2) return -1
        val h = p[0].toIntOrNull() ?: return -1; val m = p[1].toIntOrNull() ?: return -1
        return if (h in 0..24 && m in 0..59 && h * 60 + m <= 1440) h * 60 + m else -1
    }
    fun inTime(from: String, to: String, t: Int): Boolean {
        var a = minutes(from); var b = minutes(to)
        if (a < 0 && b < 0) return true
        if (a < 0) a = 0; if (b < 0) b = 1440
        return a == b || (if (a < b) t in a until b else t >= a || t < b)
    }
}

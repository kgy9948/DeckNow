package com.pclink.companion.ui

import android.content.Context
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.File

/**
 * 이 기기가 어떤 덱(프리셋)을 쓸지.
 *  - pc      : PC 공용 덱 (기본, 여러 기기가 같이 씀)
 *  - device  : 이 기기 전용 덱 (PC 에 '기기 · 이름' 으로 저장, 처음엔 공용 덱을 복사)
 *  - profile : PC 에 저장된 프리셋 중 하나를 고름 (여러 기기가 같은 프리셋을 써도 됨)
 *  - local   : 이 태블릿에만 저장 (PC 에는 버튼 대신 동작만 보내 실행)
 * 크게 보기(상단 제목·탭 숨김)도 여기 저장한다.
 */
object DeckSource {
    var mode by mutableStateOf("pc")
    var profile by mutableStateOf("")
    var expanded by mutableStateOf(false)
    var deviceName = Build.MODEL ?: "Android"
        private set
    private lateinit var file: File
    private var prefs: android.content.SharedPreferences? = null

    fun init(ctx: Context) {
        val p = ctx.getSharedPreferences("deck", Context.MODE_PRIVATE)
        prefs = p
        mode = p.getString("src", "pc") ?: "pc"
        profile = p.getString("profile", "") ?: ""
        expanded = p.getBoolean("expanded", false)
        deviceName = (try { Settings.Global.getString(ctx.contentResolver, "device_name") } catch (_: Exception) { null })?.takeIf { it.isNotBlank() } ?: Build.MODEL ?: "Android"
        file = File(ctx.filesDir, "deck_local.json")
        DeckSaver.init(File(ctx.filesDir, "deck_waiting.json"))
        DeckHist.dir = File(ctx.filesDir, "deck_history")
    }

    fun save() { prefs?.edit()?.putString("src", mode)?.putString("profile", profile)?.putBoolean("expanded", expanded)?.apply() }

    val isLocal get() = mode == "local"
    /** PC 에서 쓰는 프리셋 이름 ("" = PC 공용) */
    val profileName get() = when (mode) { "device" -> "기기 · $deviceName"; "profile" -> profile; else -> "" }
    val label get() = when (mode) { "device" -> "이 기기 전용"; "profile" -> "프리셋: $profile"; "local" -> "이 기기에만"; else -> "PC 공용" }

    /** 덱 API 뒤에 붙일 쿼리 */
    fun q(first: Boolean = true): String =
        (if (first) "?" else "&") + "profile=${Uri.encode(profileName)}&device=${Uri.encode(deviceName)}" + if (mode == "device") "&create=1" else ""

    /** 마지막으로 읽거나 저장한 덱 (되돌리기용: 화면이 덱을 그 자리에서 고치므로 글자로 둔다) */
    private var last: String? = null
    private fun histKey() = if (isLocal) "local" else "${PcClient.host?.id}|$profileName"

    /** 읽은(또는 저장한) 덱의 번호: 저장할 때 같이 보내면 PC 가 그 뒤 다른 곳에서 고친 것과 합친다 */
    var known = -1
    /** 고른 프리셋이 지워져 PC 공용 덱으로 돌아왔음 (한 번 알리려고) */
    var fellBack = false

    suspend fun load(): JSONObject = load0().also { last = it.toString() }
    private suspend fun load0(): JSONObject {
        if (!isLocal) {
            DeckSaver.pending(target())?.let { known = it.base; return JSONObject(it.text) }   // 아직 PC 에 저장하지 못한 편집을 잃지 않게
            val (d, h) = PcClient.getFull("/api/deck" + q())
            if (h["X-Shared"] == "1" && mode == "profile") { mode = "pc"; profile = ""; save(); fellBack = true }
            known = h["X-Rev"]?.toIntOrNull() ?: rev()
            return d
        }
        val text = withContext(Dispatchers.IO) { DeckFile.read(file) { JSONObject(it).getJSONArray("pages") } }
        if (text != null) return JSONObject(text)
        // 처음: PC 공용 덱을 복사해 시작
        val d = PcClient.getJson("/api/deck?device=${Uri.encode(deviceName)}")
        saveDeck(d)
        return d
    }

    suspend fun saveDeck(d: JSONObject) {
        val prev = last; last = d.toString()
        if (isLocal || !DeckLive.supported) withContext(Dispatchers.IO) { DeckHist.edited(histKey(), prev, last!!) }   // 1.9 이상의 PC 는 스스로 기록함
        write(d)
    }
    /** PC 덱: 뒤에서 차례로 저장 (연결이 끊겨 있으면 이어질 때까지 다시). 이 기기에만 저장한 덱은 바로 파일로 */
    fun queue(d: JSONObject) {
        val text = d.toString(); val prev = last; last = text
        if (isLocal) { DeckHist.edited(histKey(), prev, text); DeckFile.write(file, text) }
        else { if (!DeckLive.supported) DeckHist.edited(histKey(), prev, text); DeckSaver.put(DeckSaver.Item(target(), "/api/deck" + q(), text, known)) }
    }
    fun target() = "${PcClient.host?.id}|$profileName"

    /** 한 번에 되돌리기 (redo = 다시 하기). 돌려주는 값: 되돌린 편집 이름 ("" = 이름 모름), 없으면 null. 덱은 다시 읽어야 함 */
    suspend fun undo(redo: Boolean): String? {
        if (!isLocal && DeckLive.supported) try {
            val r = PcClient.post("/api/deck/undo" + q() + if (redo) "&redo=true" else "")
            return if (r.optBoolean("ok")) r.optString("text") else null
        } catch (e: com.pclink.companion.net.ApiException) { if (e.code != 404) throw e; DeckLive.noteMissing() }
        val cur = last ?: return null
        val d = withContext(Dispatchers.IO) { DeckHist.step(histKey(), cur, redo) } ?: return null
        write(JSONObject(d)); last = d
        return ""
    }

    private suspend fun write(d: JSONObject) {
        if (isLocal) withContext(Dispatchers.IO) { DeckFile.write(file, d.toString()) }
        else PcClient.put("/api/deck" + q(), d.toString())
    }

    /** 설치된 Now 앱 버튼을 이 기기가 쓰는 덱에 'Now 앱' 페이지로 넣기. 돌려주는 값: 넣은 버튼 수 */
    suspend fun addNowPage(): Int {
        if (!isLocal) return PcClient.post("/api/now/deckpage" + q()).optInt("added")
        val r = PcClient.post("/api/now/deckpage?local=true", load())
        val n = r.optInt("added")
        if (n > 0) r.optJSONObject("deck")?.let { saveDeck(it) }
        return n
    }

    suspend fun rev(): Int = if (isLocal) 0 else PcClient.getJson("/api/deck/rev" + q()).optInt("rev")

    /** 슬라이더 값 → 동작 (태블릿에만 저장한 덱일 때 직접 실행) */
    fun sliderAction(b: JSONObject, v: Int): JSONObject? {
        val s = b.optJSONObject("slider") ?: JSONObject()
        val x = v.coerceIn(0, 100)
        return when (s.optString("target", "volume")) {
            "app" -> JSONObject().put("type", "app_volume").put("app", s.optString("app")).put("level", x)
            "mic" -> JSONObject().put("type", "mic").put("level", x)
            "renow" -> JSONObject().put("type", "renow_mixer").put("channel", s.optString("channel", "desktop")).put("level", x * 2)
            "steps" -> null
            else -> JSONObject().put("type", "volume").put("level", x)
        }
    }

    /** 버튼 실행. PC 덱이면 PC 가 버튼을 찾아 실행, 이 태블릿 덱이면 동작을 바로 보냄. (메시지, 토글 상태, revFrom, rev) */
    suspend fun run(b: JSONObject, part: String?, value: Int? = null, at: androidx.compose.ui.geometry.Offset? = null): JSONObject {
        val key = when (part ?: "main") { "long" -> "longAction"; "double" -> "doubleAction"; "triple" -> "tripleAction"; "deep" -> "deepAction"; "left" -> "left"; "right" -> "right"; "press" -> "press"; else -> "action" }
        b.optJSONObject(key)?.let { if ((isFlow(it) || it.optString("type") == "piece") && com.pclink.companion.net.VersionMatch.pcBelow(1, 9)) throw IllegalStateException(NEED_PC) }
        // '더 길게 누르기' 는 이 앱이 나누는 것이라 동작을 바로 보낸다 (예전 PC 는 모르는 이름을 한 번 누르기로 받아들임)
        if (part == "deep") return PcClient.action(b.optJSONObject("deepAction") ?: throw IllegalStateException("이 버튼에는 이 동작이 없습니다"), flowKey(b.optString("id") + "/deep"))
        if (!isLocal) {
            val qs = StringBuilder("/api/deck/run/${b.optString("id")}").append(q())
            if (at != null) qs.append("&fx=").append(at.x).append("&fy=").append(at.y)
            if (part != null) qs.append("&part=").append(part)
            if (value != null) qs.append("&value=").append(value)
            return PcClient.post(qs.toString())
        }
        val kind = b.kind(); val on = DeckLive.isOn(b)
        val a = when (part ?: "main") {
            "long" -> b.optJSONObject("longAction")
            "double" -> b.optJSONObject("doubleAction")
            "triple" -> b.optJSONObject("tripleAction")
            "left" -> b.optJSONObject("left")
            "right" -> b.optJSONObject("right")
            "press" -> b.optJSONObject("press") ?: b.optJSONObject("action")
            "set" -> sliderAction(b, value ?: 0)
            else -> if (kind == "toggle" && on) b.optJSONObject("offAction") ?: b.optJSONObject("action") else b.optJSONObject("action")
        } ?: throw IllegalStateException("이 버튼에는 이 동작이 없습니다")
        val send = if (a.optString("type") == "piece") JSONObject(a.toString()).put("piece", b.optJSONObject("piece")).put("fx", at?.x?.toDouble() ?: 0.5).put("fy", at?.y?.toDouble() ?: 0.5) else a
        val r = PcClient.action(send, flowKey(b.optString("id") + if (part == null || part == "main") "" else "/$part"))
        if (kind == "toggle" && (part ?: "main") == "main") r.put("state", !on)
        return r
    }

    /** 슬라이더가 PC 의 지금 값을 보여 주도록 */
    suspend fun sliderValue(b: JSONObject): Int? {
        val s = b.optJSONObject("slider") ?: JSONObject()
        if (s.optString("target", "volume") == "steps") return null
        val v = PcClient.getJson("/api/deck/slidervalue?target=${Uri.encode(s.optString("target", "volume"))}&app=${Uri.encode(s.optString("app"))}&channel=${Uri.encode(s.optString("channel", "desktop"))}")
        return if (v.isNull("value")) null else v.optInt("value")
    }
}

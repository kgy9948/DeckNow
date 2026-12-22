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
    }

    fun save() { prefs?.edit()?.putString("src", mode)?.putString("profile", profile)?.putBoolean("expanded", expanded)?.apply() }

    val isLocal get() = mode == "local"
    /** PC 에서 쓰는 프리셋 이름 ("" = PC 공용) */
    val profileName get() = when (mode) { "device" -> "기기 · $deviceName"; "profile" -> profile; else -> "" }
    val label get() = when (mode) { "device" -> "이 기기 전용"; "profile" -> "프리셋: $profile"; "local" -> "이 기기에만"; else -> "PC 공용" }

    /** 덱 API 뒤에 붙일 쿼리 */
    fun q(first: Boolean = true): String =
        (if (first) "?" else "&") + "profile=${Uri.encode(profileName)}&device=${Uri.encode(deviceName)}" + if (mode == "device") "&create=1" else ""

    suspend fun load(): JSONObject {
        if (!isLocal) return PcClient.getJson("/api/deck" + q())
        val text = withContext(Dispatchers.IO) { if (file.exists()) file.readText() else null }
        if (text != null) try { return JSONObject(text) } catch (_: Exception) {}
        // 처음: PC 공용 덱을 복사해 시작
        val d = PcClient.getJson("/api/deck?device=${Uri.encode(deviceName)}")
        saveDeck(d)
        return d
    }

    suspend fun saveDeck(d: JSONObject) {
        if (isLocal) withContext(Dispatchers.IO) { file.writeText(d.toString()) }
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
    suspend fun run(b: JSONObject, part: String?, value: Int? = null): JSONObject {
        if (!isLocal) {
            val qs = StringBuilder("/api/deck/run/${b.optString("id")}").append(q())
            if (part != null) qs.append("&part=").append(part)
            if (value != null) qs.append("&value=").append(value)
            return PcClient.post(qs.toString())
        }
        val kind = b.kind(); val on = b.optBoolean("state")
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
        val r = PcClient.action(a)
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

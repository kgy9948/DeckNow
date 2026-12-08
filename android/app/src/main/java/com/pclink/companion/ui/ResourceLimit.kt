package com.pclink.companion.ui

import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.BatteryManager
import android.os.Build
import android.os.PowerManager
import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import org.json.JSONObject

/** 성능 프리셋 (PC 호스트·ReNow 와 같은 7단계) */
enum class ResMode(val key: String, val label: String, val desc: String) {
    Eco2("eco2", "고효율", "배터리·발열 최소: 화면 30fps·720p·4Mbps, PC 확인 간격 4배, 미리 준비(빠른 전환) 끔."),
    Eco("eco", "효율", "화면 30fps·900p·8Mbps, PC 확인 간격 2배, 미리 준비 끔."),
    Balanced("balanced", "균형", "평소엔 그대로, 절전 모드·배터리 20% 이하(충전 안 함)·기기가 뜨거울 때만 화면을 30fps·720p 로 낮추고 PC 확인 간격을 늘립니다."),
    Perf("perf", "성능", "고른 화면 설정 그대로 (최대 120fps · 60Mbps), 미리 준비 켬."),
    Perf2("perf2", "고성능", "최대 144fps · 100Mbps, PC 확인을 더 자주 (상태·덱이 빨리 바뀜)."),
    Max("max", "최고", "최대 240fps · 150Mbps, PC 확인 간격 절반 (배터리·와이파이를 가장 많이 씀)."),
    Custom("custom", "사용자 지정", "아래 값을 그대로 씁니다."),
    ;
    companion object {
        /** 예전 값(자동·극한·직접 설정·제한 없음)도 읽음 */
        fun of(key: String?): ResMode = when (key) {
            "auto" -> Balanced; "extreme" -> Eco2; "off" -> Perf
            else -> entries.firstOrNull { it.key == key } ?: Balanced
        }
    }
}

/** 지금 적용되는 상한. maxWidth 0 = 제한 없음 */
data class ResProfile(val maxFps: Int, val maxWidth: Int, val maxKbps: Int, val pollX: Float, val prewarm: Boolean)

object ResLimit {
    private var p: android.content.SharedPreferences? = null
    var mode by mutableStateOf(ResMode.Balanced)
    // 직접 설정 값
    var cFps by mutableIntStateOf(60)
    var cWidth by mutableIntStateOf(1920)
    var cKbps by mutableIntStateOf(20000)
    var cPollX by mutableFloatStateOf(2f)
    var cPrewarm by mutableStateOf(false)
    // 자동: 지금 아껴야 하는지
    var constrained by mutableStateOf(false); private set
    var reason by mutableStateOf(""); private set

    private val ECO2 = ResProfile(30, 1280, 4000, 4f, false)
    private val ECO = ResProfile(30, 1600, 8000, 2f, false)
    private val SAVE = ResProfile(30, 1280, 8000, 2f, false)
    private val NORMAL = ResProfile(240, 0, 150000, 1f, true)
    private val PERF = ResProfile(120, 0, 60000, 1f, true)
    private val PERF2 = ResProfile(144, 0, 100000, 0.75f, true)
    private val MAX = ResProfile(240, 0, 150000, 0.5f, true)

    val profile: ResProfile get() = when (mode) {
        ResMode.Eco2 -> ECO2
        ResMode.Eco -> ECO
        ResMode.Perf -> PERF
        ResMode.Perf2 -> PERF2
        ResMode.Max -> MAX
        ResMode.Custom -> ResProfile(cFps, cWidth, cKbps, cPollX, cPrewarm)
        ResMode.Balanced -> if (constrained) SAVE else NORMAL
    }
    val level: String get() = when (mode) {
        ResMode.Balanced -> if (constrained) "균형 · 아낌 ($reason)" else "균형 · 보통"
        else -> mode.label
    }

    fun init(ctx: Context) {
        p = ctx.getSharedPreferences("pclink", Context.MODE_PRIVATE)
        val s = p!!
        mode = ResMode.of(s.getString("r_mode", "balanced"))
        cFps = s.getInt("r_fps", 60); cWidth = s.getInt("r_w", 1920); cKbps = s.getInt("r_kbps", 20000)
        cPollX = s.getFloat("r_poll", 2f); cPrewarm = s.getBoolean("r_warm", false)
        refresh(ctx)
    }
    fun save() {
        p?.edit()?.putString("r_mode", mode.key)?.putInt("r_fps", cFps)?.putInt("r_w", cWidth)?.putInt("r_kbps", cKbps)
            ?.putFloat("r_poll", cPollX)?.putBoolean("r_warm", cPrewarm)?.apply()
    }

    /** 배터리·절전·발열 확인 (자동 모드) */
    fun refresh(ctx: Context) {
        val why = mutableListOf<String>()
        try {
            val pm = ctx.getSystemService(Context.POWER_SERVICE) as PowerManager
            if (pm.isPowerSaveMode) why += "절전 모드"
            if (Build.VERSION.SDK_INT >= 29 && pm.currentThermalStatus >= PowerManager.THERMAL_STATUS_SEVERE) why += "기기 발열"
            val b = ctx.registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED))
            if (b != null) {
                val lvl = b.getIntExtra(BatteryManager.EXTRA_LEVEL, -1); val scale = b.getIntExtra(BatteryManager.EXTRA_SCALE, 100)
                val plugged = b.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) != 0
                val pct = if (lvl >= 0 && scale > 0) lvl * 100 / scale else 100
                if (!plugged && pct <= 20) why += "배터리 $pct%"
            }
        } catch (_: Exception) {}
        constrained = why.isNotEmpty(); reason = why.joinToString(" · ")
    }

    /** 확인(폴링) 간격: 아낄 때 늘림 */
    fun poll(ms: Long): Long = (ms * profile.pollX).toLong()
    fun capW(w: Int): Int = profile.maxWidth.let { if (it > 0) minOf(w, it) else w }
    fun capF(f: Int): Int = minOf(f, profile.maxFps)
    fun capK(k: Int): Int = minOf(k, profile.maxKbps)
    /** 지금 상한이 고른 값보다 낮은지 (화면 설정에서 알려 주기용) */
    fun note(w: Int, f: Int, k: Int): String? {
        val pr = profile
        val lim = (pr.maxWidth in 1 until w) || f > pr.maxFps || k > pr.maxKbps
        return if (!lim) null else "성능 프리셋(${level}) 때문에 최대 ${if (pr.maxWidth > 0) "${pr.maxWidth}px · " else ""}${pr.maxFps}fps · ${"%.1f".format(pr.maxKbps / 1000.0)}Mbps 로 받습니다."
    }
}

/** 자동 모드용: 30초마다 배터리·절전·발열 확인 */
@Composable
fun ResLimitWatcher(ctx: Context) {
    LaunchedEffect(Unit) { while (true) { ResLimit.refresh(ctx); delay(30_000) } }
}

/* ───────────── 설정 화면 카드 ───────────── */

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun ResourceSection() {
    val toast = LocalToaster.current
    val scope = rememberCoroutineScope()
    val r = ResLimit
    SectionCard("성능 프리셋") {
        Text("DeckNow 가 이 기기와 PC 의 자원(배터리·발열·CPU·GPU·와이파이)을 얼마나 쓸지 정합니다.", color = TextSub, fontSize = 13.sp)
        Spacer(Modifier.height(10.dp))
        Text("이 기기", color = TextMain)
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            ResMode.entries.forEach { m -> FilterChip(r.mode == m, { r.mode = m; r.save() }, label = { Text(m.label + if (m == ResMode.Balanced) " (권장)" else "") }) }
        }
        Text(r.mode.desc, color = TextSub, fontSize = 12.sp)
        val pr = r.profile
        Text("지금: ${r.level} · 화면 최대 ${if (pr.maxWidth > 0) "${pr.maxWidth}px" else "원본"} / ${pr.maxFps}fps / ${"%.0f".format(pr.maxKbps / 1000.0)}Mbps · 확인 간격 ×${"%.2g".format(pr.pollX)}${if (pr.prewarm) "" else " · 빠른 전환 끔"}",
            color = Accent, fontSize = 12.sp, modifier = Modifier.padding(top = 4.dp))
        if (r.mode == ResMode.Custom) {
            Spacer(Modifier.height(8.dp))
            Text("화면 해상도 상한", color = TextSub, fontSize = 12.sp)
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                listOf(854 to "480p", 1280 to "720p", 1600 to "900p", 1920 to "1080p", 2560 to "1440p", 0 to "제한 없음").forEach { (w, l) -> FilterChip(r.cWidth == w, { r.cWidth = w; r.save() }, label = { Text(l) }) }
            }
            Text("프레임 상한", color = TextSub, fontSize = 12.sp)
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                listOf(15, 24, 30, 45, 60, 90, 120, 144, 240).forEach { f -> FilterChip(r.cFps == f, { r.cFps = f; r.save() }, label = { Text("$f") }) }
            }
            Text("비트레이트 상한", color = TextSub, fontSize = 12.sp)
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                listOf(2000, 4000, 6000, 10000, 15000, 20000, 30000, 60000, 100000, 150000).forEach { k -> FilterChip(r.cKbps == k, { r.cKbps = k; r.save() }, label = { Text("${k / 1000} Mbps") }) }
            }
            Text("PC 확인 간격 (상태·덱·위젯)", color = TextSub, fontSize = 12.sp)
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                listOf(0.5f to "절반", 1f to "그대로", 2f to "2배", 3f to "3배", 5f to "5배").forEach { (x, l) -> FilterChip(r.cPollX == x, { r.cPollX = x; r.save() }, label = { Text(l) }) }
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text("빠른 모니터 전환 허용", color = TextMain)
                    Text("모든 모니터를 미리 준비해 두는 기능 (PC GPU·와이파이를 더 씀)", color = TextSub, fontSize = 12.sp)
                }
                Switch(r.cPrewarm, { r.cPrewarm = it; r.save() })
            }
        }

        HorizontalDivider(Modifier.padding(vertical = 12.dp))
        // ── PC 호스트 ──
        var pc by remember { mutableStateOf<JSONObject?>(null) }
        var err by remember { mutableStateOf<String?>(null) }
        LaunchedEffect(PcClient.host) {
            while (PcClient.host != null) {
                try { pc = PcClient.getJson("/api/resources"); err = null } catch (e: Exception) { err = e.message }
                delay(5000)
            }
        }
        Text("PC (DeckNow 호스트)", color = TextMain)
        if (PcClient.host == null) { Text("PC 에 연결하면 바꿀 수 있습니다.", color = TextSub, fontSize = 12.sp); return@SectionCard }
        val cur = pc
        if (cur == null) { Text(err?.let { "불러오지 못함: $it (PC 프로그램이 오래된 버전일 수 있습니다)" } ?: "불러오는 중…", color = TextSub, fontSize = 12.sp); return@SectionCard }
        val pcMode = ResMode.of(cur.optString("mode", "balanced")).key
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            ResMode.entries.forEach { m ->
                FilterChip(pcMode == m.key, {
                    scope.launch {
                        try {
                            val body = cur.optJSONObject("custom") ?: JSONObject()
                            body.put("mode", m.key)
                            pc = PcClient.post("/api/resources", body); toast.show("PC 성능 프리셋: ${m.label}")
                        } catch (e: Exception) { toast.show(e.message ?: "실패", true) }
                    }
                }, label = { Text(m.label) })
            }
        }
        val e = cur.optJSONObject("effective")
        Text("지금: ${cur.optString("level")}${cur.optString("reason").let { if (it.isNotEmpty()) " ($it)" else "" }}" +
            (e?.let { " · 상한 ${it.optInt("maxWidth")}px / ${it.optInt("maxFps")}fps / ${"%.0f".format(it.optInt("maxKbps") / 1000.0)}Mbps · 화면 ${it.optInt("maxStreams")}개" } ?: "") +
            cur.optString("power").let { if (it.isNotEmpty()) " · 전원 $it" else "" } +
            " · 호스트 메모리 ${cur.optDouble("memoryMB").let { "%.0f".format(it) }}MB",
            color = Accent, fontSize = 12.sp, modifier = Modifier.padding(top = 4.dp))
        Text(if (ResMode.of(pcMode) == ResMode.Custom) "PC 의 '사용자 지정' 값(우선순위 · 코어 · 전원 관리 포함)은 PC 창 → 성능 프리셋에서 바꿉니다." else pcDesc(cur, pcMode), color = TextSub, fontSize = 12.sp)
    }
}

/** PC 가 알려 주는 프리셋 설명 (예전 호스트는 없음 → 기본 설명) */
private fun pcDesc(cur: JSONObject, key: String): String {
    val arr = cur.optJSONArray("modes")
    if (arr != null) for (i in 0 until arr.length()) {
        val o = arr.optJSONObject(i) ?: continue
        if (o.optString("key") == key) return o.optString("desc")
    }
    return "균형은 게임(전체 화면)·CPU 과부하 때 화면을 낮추고, 아무도 안 쓰면 효율 모드로 쉽니다. 고성능 · 최고는 이 기기가 쓰는 동안 PC 전원 관리를 높입니다."
}
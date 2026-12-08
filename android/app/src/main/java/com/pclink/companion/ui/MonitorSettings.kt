package com.pclink.companion.ui

import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.math.roundToInt
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import org.json.JSONObject

/*
 * 미니 모니터 설정 창 (탭 4개)
 *  - 화면·스트리밍 : 이 태블릿이 받는 해상도·프레임·비트레이트, 표시 방식, 빠른 전환
 *  - PC 인코더     : ReNow 와 같은 인코더 선택 · 속도/품질 · CBR/VBR · 키프레임 · 커서 · 상한
 *  - PC 해상도     : PC 모니터 자체 해상도·주사율 (15초 안에 '유지' 안 누르면 되돌아감)
 *  - 가상 모니터   : 추가 · 해상도/주사율 · 끄기
 */

private enum class MsTab(val label: String) { Stream("화면·스트리밍"), Encoder("PC 인코더"), Host("PC 해상도"), Virtual("가상 모니터") }

@Composable
fun MonitorSettingsDialog(monitors: List<JSONObject>, current: Int, onDismiss: () -> Unit, onMonitorsChanged: () -> Unit) {
    var tab by remember { mutableStateOf(MsTab.Stream) }
    Dialog(onDismiss, DialogProperties(usePlatformDefaultWidth = false)) {
        BoxWithConstraints(Modifier.fillMaxSize().padding(24.dp), contentAlignment = Alignment.Center) {
            val wide = maxWidth > 700.dp
            Surface(
                shape = MaterialTheme.shapes.extraLarge, color = Surface1, tonalElevation = 6.dp,
                modifier = Modifier.widthIn(max = 860.dp).fillMaxWidth().heightIn(max = maxHeight)
            ) {
                Column(Modifier.padding(20.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text("화면·스트리밍 설정", fontSize = 20.sp, fontWeight = FontWeight.Bold, color = TextMain, modifier = Modifier.weight(1f))
                        TextButton(onClick = onDismiss) { Text("닫기") }
                    }
                    Row(Modifier.horizontalScroll(rememberScrollState()).padding(vertical = 8.dp), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        MsTab.entries.forEach { t -> FilterChip(tab == t, { tab = t }, label = { Text(t.label) }) }
                    }
                    HorizontalDivider()
                    Column(
                        Modifier.weight(1f, fill = false).verticalScroll(rememberScrollState()).padding(top = 12.dp),
                        verticalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        when (tab) {
                            MsTab.Stream -> StreamTab(wide, monitors)
                            MsTab.Encoder -> EncoderTab()
                            MsTab.Host -> HostModeTab(monitors, current, onMonitorsChanged)
                            MsTab.Virtual -> VirtualDisplayPanel({ onMonitorsChanged() })
                        }
                    }
                }
            }
        }
    }
}

@Composable private fun Label(t: String) = Text(t, color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 4.dp))
@Composable private fun Hint(t: String) = Text(t, color = TextSub, fontSize = 11.sp)

@Composable
private fun ChipRow(content: @Composable RowScope.() -> Unit) =
    Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(6.dp), content = content)

@Composable
private fun SwitchRow(title: String, desc: String, on: Boolean, set: (Boolean) -> Unit) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) { Text(title, color = TextMain); Hint(desc) }
        Switch(on, set)
    }
}

/* ───────────── 화면·스트리밍 (태블릿 쪽) ───────────── */

@Composable
private fun StreamTab(wide: Boolean, monitors: List<JSONObject>) {
    val m = MonitorPrefs
    Label("표시 방식")
    ChipRow { ViewMode.entries.forEach { v -> FilterChip(m.mode == v, { m.mode = v; m.save() }, label = { Text(v.label) }) } }
    Hint(m.mode.desc)

    Label("설정할 보기")
    var view by remember { mutableIntStateOf(0) }
    ChipRow { listOf("한 화면", "여러 화면 보기", "작은 창").forEachIndexed { i, l -> FilterChip(view == i, { view = i }, label = { Text(l) }) } }
    if (view != 0) { PerViewStream(view == 1); return }
    Label("스트리밍 해상도 (가로 기준 · PC 모니터 원본보다 크게는 안 함)")
    ChipRow { MonitorPrefs.resChoices.forEach { (w, l) -> FilterChip(m.resLimit == w, { m.resLimit = w; m.save() }, label = { Text(l) }) } }

    Label("프레임 (fps)")
    ChipRow { MonitorPrefs.fpsChoices.forEach { f -> FilterChip(m.fps == f, { m.fps = f; m.save() }, label = { Text("$f") }) } }
    Hint("PC 모니터 주사율보다 높게 골라도 그 이상은 나오지 않습니다.")

    BitrateSlider(m.customKbps, m.kbps(), wide) { m.customKbps = it; m.save() }
    if (m.customKbps == 0) {
        Label("화질 단계 (해상도·프레임에 맞춰 비트레이트 계산)")
        ChipRow { MonitorPrefs.qualityChoices.forEachIndexed { i, q -> FilterChip(m.quality == i, { m.quality = i; m.save() }, label = { Text(q) }) } }
    }
    m.single().let { q -> ResLimit.note(m.reqWidth, m.fps, m.kbps())?.let { Hint("⚠ $it (지금 ${q.w}px · ${q.fps}fps · ${"%.1f".format(q.kbps / 1000.0)}Mbps)") } }
    Hint("PC 인코더 탭에서 인코딩 방식(AMF·NVENC·QSV·x264)과 속도/품질을 고릅니다.")
    HorizontalDivider(Modifier.padding(vertical = 4.dp))
    SwitchRow("빠른 모니터 전환", "이 화면을 보는 동안 PC 가 모든 모니터를 미리 준비해 바꿀 때 바로 나옵니다 (PC 그래픽 부하 조금 늘어남).", m.prewarm) { m.prewarm = it; m.save() }
    Label("'모니터로 쓰기'를 누르면")
    ChipRow {
        FilterChip(m.secTarget.isEmpty(), { m.secTarget = ""; m.save() }, label = { Text("새 가상 모니터 만들기") })
        monitors.forEachIndexed { i, mo ->
            if (!mo.optBoolean("virtual"))
                FilterChip(m.secTarget == mo.optString("name"), { m.secTarget = mo.optString("name"); m.save() },
                    label = { Text("기존 ${i + 1}번 · ${mo.optInt("width")}×${mo.optInt("height")}") })
        }
    }
    if (m.secTarget.isEmpty()) {
        Hint("PC 에 이 기기 해상도의 화면을 하나 더 만들어 옆에 붙입니다 (가상 모니터 드라이버 필요).")
        Label("새 가상 모니터 위치 (PC 화면 기준)")
        ChipRow { listOf("left" to "왼쪽", "right" to "오른쪽", "above" to "위", "below" to "아래").forEach { (k, l) -> FilterChip(m.secPos == k, { m.secPos = k; m.save() }, label = { Text(l) }) } }
    } else Hint("새 화면을 만들지 않고, 고른 PC 모니터를 이 기기에 꽉 맞춰 띄우고 터치로 조작합니다 (그 모니터를 끄고 이 기기로 대신 볼 때 등).")
}

/** 여러 화면 보기 / 작은 창 전용 해상도·프레임·비트레이트 */
@Composable
private fun PerViewStream(multi: Boolean) {
    val m = MonitorPrefs
    val res = if (multi) m.multiRes else m.smallRes
    val fps = if (multi) m.multiFps else m.smallFps
    val kb = if (multi) m.multiKbps else m.smallKbps
    fun set(r: Int = res, f: Int = fps, k: Int = kb) {
        if (multi) { m.multiRes = r; m.multiFps = f; m.multiKbps = k } else { m.smallRes = r; m.smallFps = f; m.smallKbps = k }
        m.save()
    }
    Hint(if (multi) "모니터 여러 개를 한꺼번에 받을 때 씁니다. 개수만큼 PC 인코더가 켜지므로 낮게 두는 것이 좋습니다."
         else "다른 탭 위에 떠 있는 작은 창에서 씁니다.")
    Label("스트리밍 해상도")
    ChipRow {
        if (multi) FilterChip(res == -1, { set(r = -1) }, label = { Text("자동 (2개 이하 900p · 3개 이상 720p)") })
        MonitorPrefs.resChoices.forEach { (w, l) -> FilterChip(res == w, { set(r = w) }, label = { Text(l) }) }
    }
    Label("프레임 (fps)")
    ChipRow { MonitorPrefs.fpsChoices.forEach { f -> FilterChip(fps == f, { set(f = f) }, label = { Text("$f") }) } }
    val q = if (multi) m.multi(2) else m.small()
    Label("(화면 하나당)")
    BitrateSlider(kb, q.kbps, true) { set(k = it) }
    val want = if (res == -1) 1600 else if (res == 0) 3840 else res
    ResLimit.note(want, fps, if (kb > 0) kb else m.autoKbps(want, fps))?.let { Hint("⚠ $it") }
    Hint("인코딩 방식(AMF·NVENC·QSV·x264)은 PC 인코더 탭에서 모든 보기에 함께 적용됩니다.")
}

/** 권장 최대 (와이파이 6·5GHz 에서 안정적으로 받는 정도). 넘겨도 되지만 경고 */
const val RECOMMENDED_MAX_KBPS = 60000

/** 비트레이트 슬라이더: 맨 왼쪽 = 자동(화질 단계), 1~150Mbps. 권장 최대를 넘기면 경고 */
@Composable
private fun BitrateSlider(value: Int, effective: Int, wide: Boolean, onChange: (Int) -> Unit) {
    var v by remember(value) { mutableFloatStateOf(value / 1000f) }
    val auto = v < 1f
    Label("비트레이트 · " + if (auto) "자동 (지금 ${"%.1f".format(effective / 1000.0)} Mbps)" else "${"%.1f".format(v)} Mbps")
    Slider(
        value = v, onValueChange = { v = if (it < 1f) 0f else (it * 2).roundToInt() / 2f },
        onValueChangeFinished = { onChange(if (v < 1f) 0 else (v * 1000).roundToInt()) },
        valueRange = 0f..150f, modifier = Modifier.fillMaxWidth(if (wide) 0.8f else 1f)
    )
    Row(Modifier.fillMaxWidth(if (wide) 0.8f else 1f)) {
        Hint("자동"); Spacer(Modifier.weight(1f)); Hint("권장 최대 ${RECOMMENDED_MAX_KBPS / 1000}"); Spacer(Modifier.weight(1f)); Hint("150 Mbps")
    }
    if (!auto && v * 1000 > RECOMMENDED_MAX_KBPS)
        Text("⚠ 권장 최대(${RECOMMENDED_MAX_KBPS / 1000} Mbps)보다 높습니다. 와이파이가 버티지 못하면 끊기거나 깨지고, 이 기기 발열·PC 인코더 부하가 늘어납니다. " +
             "PC 창의 '폰/태블릿 요청 상한'이나 리소스 제한이 더 낮으면 그 값으로 받습니다.", color = Warn, fontSize = 12.sp)
    else Hint("와이파이가 약하면 낮추세요. 끊기거나 깨지면 비트레이트를 줄이거나 PC 인코더 탭에서 키프레임 간격을 줄여 보세요.")
}

/* ───────────── PC 인코더 (ReNow 와 같은 선택지) ───────────── */

@Composable
private fun EncoderTab() {
    val toast = LocalToaster.current
    val scope = rememberCoroutineScope()
    var info by remember { mutableStateOf<JSONObject?>(null) }
    var err by remember { mutableStateOf<String?>(null) }
    var saving by remember { mutableStateOf(false) }
    LaunchedEffect(Unit) { try { info = PcClient.getJson("/api/stream/options") } catch (e: Exception) { err = e.message } }
    val i = info
    if (i == null) { if (err != null) Text("불러오지 못했습니다: $err", color = Bad) else CircularProgressIndicator(); return }
    val o = i.optJSONObject("options") ?: JSONObject()

    fun save(change: JSONObject.() -> Unit) {
        val n = JSONObject(o.toString()).apply(change)
        saving = true
        scope.launch {
            try { info = PcClient.post("/api/stream/options", n); toast.show("PC 인코더 설정을 바꿨습니다 · 화면이 잠깐 다시 연결됩니다") }
            catch (e: Exception) { toast.show(e.message ?: "실패", true) }
            finally { saving = false }
        }
    }

    Text("지금 쓰는 인코더: ${i.optString("active")}", color = TextMain, fontWeight = FontWeight.SemiBold)
    Hint("PC 의 DeckNow 창 '화면 스트리밍'에서도 같은 설정을 바꿀 수 있습니다. 바꾸면 보고 있던 화면이 2초쯤 뒤 다시 연결됩니다.")

    Label("인코더")
    val encs = i.optJSONArray("encoders")
    ChipRow {
        FilterChip(o.optString("encoder") == "auto", { save { put("encoder", "auto") } }, enabled = !saving, label = { Text("자동 (하드웨어 먼저)") })
        for (k in 0 until (encs?.length() ?: 0)) {
            val e = encs!!.getJSONObject(k)
            val id = e.optString("id")
            FilterChip(o.optString("encoder") == id, { save { put("encoder", id) } }, enabled = !saving && e.optBoolean("available"),
                label = { Text(e.optString("name") + if (e.optBoolean("available")) "" else " (없음)") })
        }
    }

    Label("속도 / 품질")
    val presets = listOf("성능 우선 (가장 가벼움·지연 최소)", "균형", "품질 우선")
    ChipRow { presets.forEachIndexed { k, p -> FilterChip(o.optInt("preset") == k, { save { put("preset", k) } }, enabled = !saving, label = { Text(p) }) } }

    Label("비트레이트 방식")
    ChipRow {
        FilterChip(o.optString("rate") != "vbr", { save { put("rate", "cbr") } }, enabled = !saving, label = { Text("CBR · 일정 (권장)") })
        FilterChip(o.optString("rate") == "vbr", { save { put("rate", "vbr") } }, enabled = !saving, label = { Text("VBR · 가변 (정지 화면에서 아낌)") })
    }

    Label("키프레임 간격 (짧을수록 깨짐·전환 회복이 빠름)")
    ChipRow { listOf(0.5, 1.0, 2.0, 4.0).forEach { s -> FilterChip(o.optDouble("keySeconds", 1.0) == s, { save { put("keySeconds", s) } }, enabled = !saving, label = { Text("${if (s % 1.0 == 0.0) s.toInt() else s}초") }) } }

    SwitchRow("마우스 커서 보이기", "PC 마우스 포인터를 화면에 함께 그립니다.", o.optBoolean("cursor", true)) { v -> save { put("cursor", v) } }

    Label("이 기기가 요청할 수 있는 상한 (PC 부하 제한)")
    val lims = listOf(Triple(1920, 60, 20000), Triple(2560, 120, 40000), Triple(3840, 120, 60000), Triple(3840, 240, 100000))
    val names = listOf("1080p · 60fps · 20Mbps", "1440p · 120fps · 40Mbps", "4K · 120fps · 60Mbps", "4K · 240fps · 100Mbps")
    ChipRow {
        lims.forEachIndexed { k, (w, f, b) ->
            val sel = o.optInt("maxWidth") == w && o.optInt("maxFps") == f && o.optInt("maxKbps") == b
            FilterChip(sel, { save { put("maxWidth", w); put("maxFps", f); put("maxKbps", b) } }, enabled = !saving, label = { Text(names[k]) })
        }
    }
    if (saving) LinearProgressIndicator(Modifier.fillMaxWidth())
}

/* ───────────── PC 모니터 해상도·주사율 ───────────── */

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun HostModeTab(monitors: List<JSONObject>, current: Int, onChanged: () -> Unit) {
    val toast = LocalToaster.current
    val scope = rememberCoroutineScope()
    var mon by remember { mutableIntStateOf(current.coerceIn(0, (monitors.size - 1).coerceAtLeast(0))) }
    var data by remember { mutableStateOf<JSONObject?>(null) }
    var err by remember { mutableStateOf<String?>(null) }
    var reload by remember { mutableIntStateOf(0) }
    var selRes by remember { mutableStateOf<Pair<Int, Int>?>(null) }
    var selHz by remember { mutableIntStateOf(0) }
    var pendingLeft by remember { mutableIntStateOf(0) }   // 유지 확인 남은 초
    var busy by remember { mutableStateOf(false) }

    LaunchedEffect(mon, reload) {
        data = null; err = null
        try {
            val d = PcClient.getJson("/api/display/modes?monitor=$mon")
            data = d
            val c = d.optJSONObject("current")
            if (c != null && selRes == null) { selRes = c.optInt("width") to c.optInt("height"); selHz = c.optInt("hz") }
        } catch (e: Exception) { err = e.message }
    }
    LaunchedEffect(pendingLeft > 0) {
        while (pendingLeft > 0) { delay(1000); pendingLeft-- }
    }

    if (monitors.isEmpty()) { Text("모니터 목록이 없습니다.", color = TextSub); return }
    Label("모니터")
    ChipRow {
        monitors.forEachIndexed { k, mo ->
            FilterChip(mon == k, { mon = k; selRes = null }, label = {
                Text("${k + 1}번${if (mo.optBoolean("virtual")) " 가상" else ""}${if (mo.optBoolean("primary")) " · 주" else ""} · ${mo.optInt("width")}×${mo.optInt("height")}")
            })
        }
    }
    val d = data
    if (d == null) { if (err != null) Text(err!!, color = Bad) else CircularProgressIndicator(); return }
    val cur = d.optJSONObject("current")
    Text("지금: ${cur?.optInt("width")}×${cur?.optInt("height")} · ${cur?.optInt("hz")}Hz", color = TextMain, fontWeight = FontWeight.SemiBold)
    Hint("PC 모니터 자체의 해상도를 바꿉니다. 바꾼 뒤 15초 안에 '유지'를 누르지 않으면 원래대로 돌아갑니다. 게임 중인 모니터는 화면이 깜빡이거나 게임 창 크기가 바뀔 수 있습니다.")

    val arr = d.optJSONArray("modes")
    val modes = (0 until (arr?.length() ?: 0)).map { arr!!.getJSONObject(it) }.map { Triple(it.optInt("width"), it.optInt("height"), it.optInt("hz")) }
    val resList = modes.map { it.first to it.second }.distinct()
    Label("해상도")
    // 많으면 여러 줄로 (가로 스크롤만 쓰면 찾기 어렵다)
    FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
        resList.forEach { r ->
            FilterChip(selRes == r, {
                selRes = r
                val hzs = modes.filter { it.first == r.first && it.second == r.second }.map { it.third }
                if (selHz !in hzs) selHz = hzs.maxOrNull() ?: 60
            }, label = { Text("${r.first}×${r.second}") })
        }
    }
    val hzList = modes.filter { selRes != null && it.first == selRes!!.first && it.second == selRes!!.second }.map { it.third }.distinct().sortedDescending()
    Label("주사율")
    ChipRow { hzList.forEach { h -> FilterChip(selHz == h, { selHz = h }, label = { Text("${h}Hz") }) } }

    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
        val r = selRes
        val same = r != null && cur != null && r.first == cur.optInt("width") && r.second == cur.optInt("height") && selHz == cur.optInt("hz")
        Button(enabled = !busy && r != null && !same && pendingLeft == 0, onClick = {
            busy = true
            scope.launch {
                try {
                    val res = PcClient.post("/api/display/mode?monitor=$mon&width=${r!!.first}&height=${r.second}&hz=$selHz&keep=15")
                    pendingLeft = res.optInt("revertIn", 15)
                    onChanged()
                    reload++
                } catch (e: Exception) { toast.show(e.message ?: "실패", true) } finally { busy = false }
            }
        }) { Text("적용 (15초 시험)") }
        if (busy) CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp)
    }

    if (pendingLeft > 0) {
        AlertDialog(
            onDismissRequest = {},
            title = { Text("이 해상도를 유지할까요?") },
            text = { Text("${pendingLeft}초 뒤 원래 해상도로 돌아갑니다.") },
            confirmButton = {
                Button(onClick = {
                    scope.launch {
                        try { PcClient.post("/api/display/keep"); toast.show("해상도를 유지합니다") } catch (e: Exception) { toast.show(e.message ?: "실패", true) }
                        pendingLeft = 0; reload++
                    }
                }) { Text("유지") }
            },
            dismissButton = {
                TextButton(onClick = {
                    scope.launch {
                        try { PcClient.post("/api/display/revert") } catch (_: Exception) {}
                        pendingLeft = 0; selRes = null; onChanged(); reload++
                    }
                }) { Text("되돌리기") }
            }
        )
    }
    LaunchedEffect(pendingLeft) {
        if (pendingLeft == 0 && d.opt("pending") != null && d.optString("pending") != "null") { delay(500); selRes = null; onChanged(); reload++ }
    }
}

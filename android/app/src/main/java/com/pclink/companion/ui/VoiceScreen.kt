package com.pclink.companion.ui

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import org.json.JSONArray
import org.json.JSONObject

/**
 * DeckNow 마이크 (PC 의 가상 케이블 'DeckNow' = VB-CABLE): 설치 · 모드 · 마이크 여러 개 · 같이 듣기 · 사운드보드 · 음성 변조.
 * 모든 값은 PC 의 /api/voice 에 있고, PC 창 › 마이크 · 사운드보드와 같은 것을 바꾼다.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun VoicePanel(modifier: Modifier = Modifier) {
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    var st by remember { mutableStateOf<JSONObject?>(null) }
    var err by remember { mutableStateOf<String?>(null) }
    var installing by remember { mutableStateOf(false) }

    suspend fun reload() { try { st = PcClient.getJson("/api/voice"); err = null } catch (e: Exception) { err = e.message } }
    LaunchedEffect(Unit) { while (true) { reload(); delay(if (installing) 1000 else 700) } }
    fun send(o: JSONObject) = scope.launch {
        try { st = PcClient.post("/api/voice", o) } catch (e: Exception) { toast.show("TapDeck 마이크: ${e.message}", true) }
    }

    val s = st
    Column(modifier) {
        if (s == null) {
            Text(err?.let { if (it.contains("404")) "PC 의 TapDeck 을 최신 버전으로 업데이트하세요 (TapDeck 마이크는 1.0.3 부터)." else "PC 에 연결하지 못했습니다 · $it" } ?: "불러오는 중…", color = TextSub, fontSize = 13.sp)
            return@Column
        }
        val cable = s.optJSONObject("cable") ?: JSONObject()
        val installed = cable.optBoolean("installed")
        val mode = s.optString("mode", "off")
        val busy = s.optString("busy").takeIf { it.isNotEmpty() && it != "null" }

        // ── 가상 케이블 ──
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(if (installed) Icons.Filled.CheckCircle else Icons.Filled.Info, null, tint = if (installed) Good else Warn, modifier = Modifier.size(20.dp))
            Spacer(Modifier.width(8.dp))
            Text(busy ?: if (installed) (if (cable.optBoolean("renamed")) "가상 케이블 'TapDeck' 설치됨" else "VB-CABLE 설치됨 · 이름이 아직 CABLE Output") else "PC 에 가상 케이블이 없습니다",
                fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
        }
        Text("VB-CABLE (VB-Audio 의 무료 기부형 드라이버 · vb-cable.com) 을 PC 에 설치해 'TapDeck' 이라는 마이크를 만듭니다.", fontSize = 12.sp, color = TextSub)
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.padding(top = 6.dp)) {
            if (!installed) Button(enabled = !installing && busy == null, onClick = {
                installing = true
                toast.show("PC 에서 관리자 확인 후 VB-Audio 창의 'Install Driver' 를 누르세요")
                scope.launch {
                    try { val r = PcClient.postLong("/api/voice/cable/install"); toast.show(r.optString("message")) }
                    catch (e: Exception) { toast.show("가상 케이블 설치: ${e.message}", true) }
                    installing = false; reload()
                }
            }) { Icon(Icons.Filled.Download, null); Spacer(Modifier.width(6.dp)); Text("PC 에 설치 (VB-CABLE)") }
            else OutlinedButton(onClick = {
                scope.launch { try { PcClient.post("/api/voice/cable/rename?restore=${cable.optBoolean("renamed")}"); reload() } catch (e: Exception) { toast.show("이름 바꾸기: ${e.message}", true) } }
            }) { Text(if (cable.optBoolean("renamed")) "원래 이름으로" else "이름을 TapDeck 으로") }
        }
        if (installing || busy != null) Text("PC 화면에 관리자 확인 → VB-Audio 설치 창이 뜹니다. 'Install Driver' 를 누르면 TapDeck 이 알아서 이어서 설정합니다.", fontSize = 12.sp, color = Accent, modifier = Modifier.padding(top = 4.dp))
        s.optString("error").takeIf { it.isNotEmpty() && it != "null" }?.let { Text(it, fontSize = 12.sp, color = Bad) }

        HorizontalDivider(Modifier.padding(vertical = 12.dp), color = BorderC)

        // ── 모드 ──
        Text("모드 (케이블이 하나라 하나만)", fontWeight = FontWeight.SemiBold)
        val modes = listOf("off" to "끔", "mic" to "Discord 마이크", "speaker" to "이 기기를 PC 스피커로")
        SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth().padding(top = 6.dp)) {
            modes.forEachIndexed { i, (k, label) ->
                SegmentedButton(mode == k, {
                    if (!installed) { toast.show("먼저 PC 에 가상 케이블을 설치하세요", true); return@SegmentedButton }
                    send(JSONObject().put("mode", k))
                    // 태블릿 스피커: PC 소리를 바로 듣기 시작 · 끄면 멈춤
                    if (k == "speaker") scope.launch { delay(800); if (!PcAudio.on) PcAudio.start() }
                    else if (mode == "speaker" && PcAudio.on) PcAudio.stop()
                }, SegmentedButtonDefaults.itemShape(i, modes.size), enabled = installed) { Text(label, maxLines = 1, overflow = TextOverflow.Ellipsis, fontSize = 13.sp) }
            }
        }
        Text(when (mode) {
            "mic" -> "고른 마이크 + 사운드보드(+음성 변조)가 PC 의 'TapDeck' 마이크로 들어갑니다. Discord › 설정 › 음성 및 비디오 › 입력 장치에서 'TapDeck' 을 고르세요."
            "speaker" -> "PC 의 Windows 기본 재생 장치를 TapDeck 케이블로 바꿔, PC 의 모든 소리를 이 기기에서 듣습니다 (PC 스피커는 조용해짐). 모드를 바꾸거나 PC 의 TapDeck 을 끄면 원래 장치로 돌아갑니다."
            else -> if (installed) "TapDeck 마이크를 쓰지 않습니다." else "먼저 위에서 가상 케이블을 설치하세요."
        }, fontSize = 12.sp, color = TextSub, modifier = Modifier.padding(top = 6.dp))
        if (mode == "speaker") Row(verticalAlignment = Alignment.CenterVertically) {
            Text(if (PcAudio.on) "이 기기에서 PC 소리 재생 중" else "이 기기에서 듣고 있지 않음", fontSize = 13.sp, modifier = Modifier.weight(1f), color = if (PcAudio.on) Good else Warn)
            TextButton(onClick = { PcAudio.toggle() }) { Text(if (PcAudio.on) "멈추기" else "듣기") }
        }
        s.optJSONObject("defaults")?.let { d ->
            Text("Windows 기본 · 재생: ${d.optString("playback")} · 녹음: ${d.optString("recording")}", fontSize = 12.sp, color = TextSub, modifier = Modifier.padding(top = 4.dp))
        }
        if (mode == "mic") ToggleRow("Windows 기본 녹음 장치를 TapDeck 으로", "마이크를 고를 수 없는 앱(브라우저 · 일부 게임)도 TapDeck 을 쓰게 합니다. 끄면 원래 마이크로 되돌립니다.", s.optBoolean("defaultRecording")) {
            send(JSONObject().put("defaultRecording", it))
        }
        val warns = s.optJSONArray("warnings")?.let { a -> (0 until a.length()).map { a.optString(it) } } ?: emptyList()
        warns.forEach { Text("⚠ $it", fontSize = 12.sp, color = Warn, modifier = Modifier.padding(top = 4.dp)) }
        if (warns.isNotEmpty() || s.optJSONObject("defaults")?.optBoolean("saved") == true)
            OutlinedButton(onClick = { scope.launch { try { st = PcClient.post("/api/voice/defaults/restore").optJSONObject("status") ?: st; if (PcAudio.on && mode == "speaker") PcAudio.stop() } catch (e: Exception) { toast.show(e.message ?: "", true) } } },
                modifier = Modifier.padding(top = 4.dp)) { Text("기본 장치 되돌리기") }

        HorizontalDivider(Modifier.padding(vertical = 12.dp), color = BorderC)

        // ── 마이크 여러 개 ──
        val inputs = s.optJSONArray("inputs").objs()
        Text("마이크 (여러 개 고를 수 있음)", fontWeight = FontWeight.SemiBold)
        s.optJSONArray("mics").objs().forEach { m ->
            val id = m.optString("id")
            val cur = inputs.firstOrNull { it.optString("id") == id }
            var gain by remember(id, cur?.optInt("gain")) { mutableFloatStateOf((cur?.optInt("gain") ?: 100).toFloat()) }
            fun pushInputs(on: Boolean, g: Int) {
                val arr = JSONArray()
                inputs.filter { it.optString("id") != id }.forEach { arr.put(it) }
                if (on) arr.put(JSONObject().put("id", id).put("gain", g).put("muted", false))
                send(JSONObject().put("inputs", arr))
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                Checkbox(cur != null, { pushInputs(it, gain.toInt()) })
                Column(Modifier.weight(1f)) {
                    Text(m.optString("name") + if (m.optBoolean("default")) " (기본)" else "", fontSize = 13.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    if (cur != null) LinearProgressIndicator(progress = { cur.optDouble("level").toFloat().coerceIn(0f, 1f) }, modifier = Modifier.fillMaxWidth().height(4.dp), color = Good, trackColor = Surface2)
                }
                if (cur != null) {
                    Slider(gain, { gain = it }, valueRange = 0f..200f, onValueChangeFinished = { pushInputs(true, gain.toInt()) }, modifier = Modifier.width(150.dp).padding(start = 8.dp))
                    Text("${gain.toInt()}%", fontSize = 12.sp, modifier = Modifier.width(44.dp))
                }
            }
        }
        LevelSlider("마이크 전체", s.optInt("micVolume", 100), 200) { send(JSONObject().put("micVolume", it)) }
        Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(top = 2.dp)) {
            Text("나가는 소리", fontSize = 12.sp, color = TextSub, modifier = Modifier.width(110.dp))
            LinearProgressIndicator(progress = { s.optDouble("level").toFloat().coerceIn(0f, 1f) }, modifier = Modifier.weight(1f).height(6.dp), color = Accent, trackColor = Surface2)
        }

        HorizontalDivider(Modifier.padding(vertical = 12.dp), color = BorderC)

        // ── 같이 듣기 (출력 여러 개) ──
        val mons = s.optJSONArray("monitors")?.let { a -> (0 until a.length()).map { a.optString(it) } } ?: emptyList()
        Text(if (mode == "speaker") "PC 소리를 이 장치에서도 듣기 (여러 개)" else "사운드보드를 이 장치에서도 듣기 (여러 개)", fontWeight = FontWeight.SemiBold)
        if (mode != "speaker") ToggleRow("지금 쓰는 출력 장치로도 듣기", "PC 의 Windows 기본 재생 장치 · 바꾸면 따라감", s.optBoolean("monitorDefault", true)) { send(JSONObject().put("monitorDefault", it)) }
        s.optJSONArray("outputs").objs().forEach { o ->
            val id = o.optString("id")
            Row(verticalAlignment = Alignment.CenterVertically) {
                Checkbox(id in mons, { on -> send(JSONObject().put("monitors", JSONArray(if (on) mons + id else mons - id))) })
                Text(o.optString("name") + if (o.optBoolean("default")) " (기본)" else "", fontSize = 13.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
        }
        if (mode != "speaker") ToggleRow("내 목소리도 듣기", "음성 변조 확인용 (조금 늦게 들림)", s.optBoolean("monitorSelf")) { send(JSONObject().put("monitorSelf", it)) }

        HorizontalDivider(Modifier.padding(vertical = 12.dp), color = BorderC)

        // ── 사운드보드 ──
        ToggleRow("사운드보드를 TapDeck 마이크로 보내기", "믹서 › 사운드보드와 덱의 '소리 재생' 버튼", s.optBoolean("boardToCable", true)) { send(JSONObject().put("boardToCable", it)) }
        LevelSlider("사운드보드 음량", s.optInt("boardVolume", 100), 200) { send(JSONObject().put("boardVolume", it)) }

        HorizontalDivider(Modifier.padding(vertical = 12.dp), color = BorderC)

        // ── 음성 변조 ──
        VoiceFxSection(s) { send(it) }
    }
}

private class FxRow(val label: String, val key: String, val min: Int, val max: Int, val unit: String = "%")

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun VoiceFxSection(s: JSONObject, send: (JSONObject) -> Unit) {
    val fx = s.optString("fx", "off")
    Text("음성 변조 (기본은 끔)", fontWeight = FontWeight.SemiBold)
    val presets = listOf("off" to "끔") + s.optJSONArray("presets").objs().map { it.optString("key") to it.optString("name") } + listOf("custom" to "사용자 지정")
    FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.padding(top = 4.dp)) {
        presets.forEach { (k, n) -> FilterChip(fx == k, { send(JSONObject().put("fx", k)) }, label = { Text(n, fontSize = 13.sp) }) }
    }
    if (fx == "custom") {
        val c = s.optJSONObject("custom") ?: JSONObject()
        listOf(
            FxRow("음높이", "pitch", -12, 12, " 반음"), FxRow("로봇", "robot", 0, 100), FxRow("로봇 주파수", "robotHz", 20, 600, " Hz"),
            FxRow("메아리", "echo", 0, 100), FxRow("메아리 간격", "echoMs", 60, 900, " ms"), FxRow("메아리 되울림", "echoFeedback", 0, 90),
            FxRow("울림 (잔향)", "reverb", 0, 100), FxRow("찌그러짐", "drive", 0, 100), FxRow("저음 자르기", "lowCut", 0, 2000, " Hz"),
            FxRow("고음 자르기", "highCut", 0, 16000, " Hz"), FxRow("음량", "gain", 0, 200),
        ).forEach { r ->
            LevelSlider(r.label, c.optInt(r.key), r.max, r.min, r.unit) { send(JSONObject().put("custom", JSONObject().put(r.key, it))) }
        }
    }
    Text("모든 효과는 실시간 소리 처리라 음성 합성(TTS)이 필요하지 않습니다. 다른 사람 목소리처럼 바꾸는 AI 음성 변환은 음성 합성 모델이 필요해서 넣지 않았습니다.", fontSize = 12.sp, color = TextSub, modifier = Modifier.padding(top = 6.dp))
}

@Composable
private fun ToggleRow(title: String, sub: String, checked: Boolean, onChange: (Boolean) -> Unit) {
    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(top = 6.dp)) {
        Column(Modifier.weight(1f)) {
            Text(title, fontSize = 14.sp)
            Text(sub, fontSize = 12.sp, color = TextSub)
        }
        Switch(checked, onChange)
    }
}

@Composable
private fun LevelSlider(label: String, value: Int, max: Int, min: Int = 0, unit: String = "%", onDone: (Int) -> Unit) {
    var v by remember(value) { mutableFloatStateOf(value.toFloat()) }
    Row(verticalAlignment = Alignment.CenterVertically) {
        Text(label, fontSize = 12.sp, color = TextSub, modifier = Modifier.width(110.dp))
        Slider(v, { v = it }, valueRange = min.toFloat()..max.toFloat(), onValueChangeFinished = { onDone(v.toInt()) }, modifier = Modifier.weight(1f))
        Text("${v.toInt()}$unit", fontSize = 12.sp, modifier = Modifier.width(64.dp).padding(start = 6.dp))
    }
}

private fun JSONArray?.objs(): List<JSONObject> = if (this == null) emptyList() else (0 until length()).mapNotNull { optJSONObject(it) }

/** 믹서 화면에서 여는 창 */
@Composable
fun VoiceDialog(onClose: () -> Unit) {
    Dialog(onClose, DialogProperties(usePlatformDefaultWidth = false)) {
        SectionCard("TapDeck 마이크", Modifier.fillMaxWidth(0.92f).fillMaxHeight(0.9f), trailing = {
            IconButton(onClick = onClose) { Icon(Icons.Filled.Close, "닫기") }
        }) {
            VoicePanel(Modifier.verticalScroll(rememberScrollState()))
        }
    }
}

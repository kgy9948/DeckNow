package com.pclink.companion.ui

import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun Choice(options: Map<String, String>, selected: String, onPick: (String) -> Unit) {
    FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
        options.forEach { (k, v) -> FilterChip(selected = k == selected, onClick = { onPick(k) }, label = { Text(v) }) }
    }
}

@Composable
private fun SubTitle(t: String) = Text(t, color = TextSub, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(top = 14.dp, bottom = 6.dp))

/** 색 고르기: 팔레트 + 직접 입력(#RRGGBB) + (선택) 기본값 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun ColorPick(value: String?, onPick: (String?) -> Unit, allowDefault: Boolean = false) {
    var hex by remember(value) { mutableStateOf(value ?: "") }
    FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
        if (allowDefault) Box(Modifier.size(30.dp).border(2.dp, if (value == null) Color.White else TextSub, CircleShape).clickable { onPick(null) }, contentAlignment = Alignment.Center) {
            Text("기본", fontSize = 9.sp, color = TextSub)
        }
        DeckColors.forEach { c ->
            Box(Modifier.size(30.dp).background(parseColor(c), CircleShape).border(if (c.equals(value, true)) 3.dp else 1.dp, if (c.equals(value, true)) Accent else Color.White.copy(alpha = 0.15f), CircleShape).clickable { onPick(c) })
        }
        OutlinedTextField(hex, {
            hex = it
            if (Regex("#[0-9A-Fa-f]{6}").matches(it.trim())) onPick(it.trim().uppercase())
        }, singleLine = true, placeholder = { Text("#RRGGBB") }, modifier = Modifier.width(130.dp), textStyle = LocalTextStyle.current.copy(fontSize = 13.sp))
    }
}

/** 아이콘 고르기 (검색: 영어 키 또는 한글) */
@Composable
fun IconPickerDialog(selected: String?, onDismiss: () -> Unit, onPick: (String) -> Unit) {
    var q by remember { mutableStateOf("") }
    val list = remember(q) { DeckIconList.filter { q.isBlank() || it.key.contains(q.trim(), true) || it.ko.contains(q.trim()) } }
    AlertDialog(
        onDismissRequest = onDismiss,
        confirmButton = { TextButton(onClick = onDismiss) { Text("닫기") } },
        title = { Text("아이콘 (${DeckIconList.size}개)") },
        text = {
            Column(Modifier.widthIn(min = 520.dp)) {
                OutlinedTextField(q, { q = it }, leadingIcon = { Icon(Icons.Filled.Search, null) }, placeholder = { Text("검색: 볼륨, 마이크, game …") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                Spacer(Modifier.height(10.dp))
                LazyVerticalGrid(GridCells.Adaptive(64.dp), Modifier.heightIn(max = 420.dp), horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    items(list, key = { it.key }) { ic ->
                        Column(
                            Modifier.background(if (ic.key == selected) Accent else Surface2, RoundedCornerShape(10.dp)).clickable { onPick(ic.key) }.padding(vertical = 8.dp),
                            horizontalAlignment = Alignment.CenterHorizontally
                        ) {
                            Icon(ic.icon, ic.key, tint = Color.White, modifier = Modifier.size(26.dp))
                            Text(ic.ko.substringBefore(' '), fontSize = 10.sp, color = TextSub, maxLines = 1)
                        }
                    }
                }
            }
        }
    )
}

/** 동작 하나 편집 */
@Composable
fun ActionEditor(st: ActionState, pages: List<JSONObject>, types: Map<String, String> = ActionTypes, onTest: (JSONObject) -> Unit) {
    var err by remember { mutableStateOf<String?>(null) }
    Choice(if (st.type in PcOnlyTypes) types + (st.type to PcOnlyTypes.getValue(st.type)) else types, st.type) { st.pick(it); err = null }
    Spacer(Modifier.height(8.dp))
    @Composable fun Field(k: String, l: String, hint: String = "", single: Boolean = true) =
        OutlinedTextField(st.fields[k] ?: "", { st.fields[k] = it }, label = { Text(l) }, placeholder = { Text(hint) }, singleLine = single, modifier = Modifier.fillMaxWidth().padding(bottom = 6.dp))
    when (st.type) {
        "hotkey" -> {
            Field("keys", "키 조합", "ctrl+shift+esc · win+d · alt+tab · f12")
            Text("키 이름: ctrl shift alt win · enter esc tab space backspace delete · f1~f24 · a~z 0~9 · left right up down · home end pageup pagedown · playpause mute volup", color = TextSub, fontSize = 11.sp)
        }
        "text" -> Field("text", "입력할 글자 (한글 가능)", single = false)
        "key" -> { Field("key", "키", "enter · space · a · f5"); Choice(linkedMapOf("" to "누르고 떼기", "down" to "누르고 있기", "up" to "떼기"), st.fields["state"] ?: "") { st.fields["state"] = it } }
        "launch" -> {
            LaunchPicker(st, multi = false)
            Field("path", "프로그램 경로", "예: notepad.exe · C:\\Program Files\\OBS\\obs64.exe · discord:"); Field("args", "인수 (선택)", "예: --profile \"Game 1\""); Field("cwd", "작업 폴더 (선택)", "예: C:\\Games")
            if (launchFrom(st) == "path") LaunchExamples(multi = false)
        }
        "launch_multi" -> {
            LaunchPicker(st, multi = true)
            Field("apps", "프로그램 목록 (한 줄에 하나)", "위 목록에서 고르거나 한 줄에 하나씩 경로", single = false)
            Text("버튼을 누르면 모두 한꺼번에 실행됩니다. 인수는 '경로 | 인수' 처럼 | 뒤에 적으세요.", color = TextSub, fontSize = 11.sp)
            if (launchFrom(st) == "path") LaunchExamples(multi = true)
        }
        "url" -> Field("url", "주소", "https://… · steam://rungameid/730 · discord://")
        "http" -> {
            Choice(linkedMapOf("GET" to "GET", "POST" to "POST", "PUT" to "PUT", "PATCH" to "PATCH", "DELETE" to "DELETE"), st.fields["method"]?.ifEmpty { null } ?: "GET") { st.fields["method"] = it }
            Spacer(Modifier.height(6.dp))
            Field("url", "주소", "http://homeassistant.local:8123/api/services/light/toggle")
            if ((st.fields["method"] ?: "GET") != "GET") {
                Field("body", "보낼 내용 (선택)", "{\"entity_id\": \"light.desk\"}", single = false)
                Field("contentType", "내용 형식 (선택)", "비우면 { [ 로 시작하면 application/json")
            }
            Field("headers", "헤더 (선택, 한 줄에 '이름: 값')", "Authorization: Bearer …", single = false)
            Text("PC 가 이 주소로 요청을 보냅니다 (Home Assistant · IFTTT · Discord 웹훅 · 스마트 조명 등). 결과 코드와 응답 앞부분을 알려 줍니다.", color = TextSub, fontSize = 11.sp)
        }
        "window" -> {
            Choice(linkedMapOf("focus" to "앞으로 가져오기", "minimize" to "최소화", "maximize" to "최대화 ↔ 원래 크기", "close" to "닫기", "topmost" to "항상 위", "next_monitor" to "다음 모니터로"), st.fields["op"]?.ifEmpty { null } ?: "focus") { st.fields["op"] = it }
            Spacer(Modifier.height(6.dp))
            val op = st.fields["op"]?.ifEmpty { null } ?: "focus"
            Field("app", if (op == "focus") "앱 (실행 파일 이름)" else "앱 (실행 파일 이름, 비우면 지금 앞 창)", "chrome · discord · obs64")
            if (op == "focus") Field("path", "창이 없으면 실행할 경로 (선택)", "예: C:\\Program Files\\obs-studio\\bin\\64bit\\obs64.exe")
        }
        "media" -> Choice(linkedMapOf("playpause" to "재생/일시정지", "next" to "다음", "prev" to "이전", "stop" to "정지", "volup" to "볼륨+", "voldown" to "볼륨-", "mute" to "음소거"), st.fields["action"] ?: "playpause") { st.fields["action"] = it }
        "volume" -> {
            Choice(linkedMapOf("delta" to "올리기/내리기", "level" to "값으로", "mute" to "음소거 전환"), st.fields["mode"] ?: "delta") { st.fields["mode"] = it }
            Spacer(Modifier.height(6.dp))
            when (st.fields["mode"] ?: "delta") { "delta" -> Field("delta", "변화량 (예: 5, -5)"); "level" -> Field("level", "볼륨 (0~100)"); else -> MuteChoice(st) }
        }
        "power" -> Choice(linkedMapOf("lock" to "잠금", "display_off" to "화면 끄기", "sleep" to "절전", "hibernate" to "최대 절전", "restart" to "다시 시작", "shutdown" to "끄기", "cancel" to "끄기 취소"), st.fields["action"] ?: "lock") { st.fields["action"] = it }
        "now" -> NowActionFields(st)
        "replay" -> {
            Choice(linkedMapOf("save" to "리플레이 저장", "short" to "최근 N초", "toggle" to "버퍼 켜기/끄기", "record" to "녹화 시작/정지", "record_pause" to "녹화 일시정지"), st.fields["op"] ?: "save") { st.fields["op"] = it }
            if (st.fields["op"] == "short") Field("seconds", "초", "15")
        }
        "macro" -> FlowEditor(st.steps) { st.steps = it }
        "app_volume" -> {
            Field("app", "앱 (exe)", "spotify.exe · discord.exe · chrome.exe")
            Choice(linkedMapOf("delta" to "올리기/내리기", "level" to "값으로", "mute" to "음소거 전환"), st.fields["mode"] ?: "delta") { st.fields["mode"] = it }
            Spacer(Modifier.height(6.dp))
            when (st.fields["mode"] ?: "delta") { "delta" -> Field("delta", "변화량 (예: 5, -5)"); "level" -> Field("level", "볼륨 (0~100)"); else -> MuteChoice(st) }
        }
        "mic" -> { Choice(linkedMapOf("toggle" to "켜기/끄기 전환", "off" to "켜기", "on" to "끄기"), st.fields["mute"]?.ifEmpty { null } ?: "toggle") { st.fields["mute"] = it; st.fields.remove("level") } }
        "obs" -> {
            Choice(linkedMapOf("record" to "녹화 시작/정지", "stream" to "방송 시작/정지", "scene" to "장면 바꾸기", "pause" to "녹화 일시정지", "replay_save" to "리플레이 저장", "mute" to "소리 입력 끄기/켜기", "source" to "소스 보이기/숨기기", "virtualcam" to "가상 카메라"), st.fields["action"]?.ifEmpty { null } ?: "record") { st.fields["action"] = it }
            when (st.fields["action"]) { "scene" -> Field("scene", "장면 이름"); "mute" -> Field("input", "소리 입력 이름"); "source" -> Field("source", "소스 이름") }
        }
        in PcOnlyTypes -> Text("이 동작의 내용은 PC 의 덱 편집에서 고칩니다. 여기서는 그대로 둡니다.", color = TextSub, fontSize = 12.sp)
        "renow_mixer" -> {
            Choice(linkedMapOf("desktop" to "시스템 · 게임 소리", "mic" to "마이크"), st.fields["channel"]?.takeIf { it == "mic" || it == "desktop" } ?: "desktop") { st.fields["channel"] = it }
            Field("channel", "채널 (앱별: app:discord 처럼)", "desktop · mic · app:이름")
            Choice(linkedMapOf("mute" to "음소거 전환", "delta" to "올리기/내리기", "level" to "값으로"), st.fields["mode"] ?: "mute") { st.fields["mode"] = it }
            Spacer(Modifier.height(6.dp))
            when (st.fields["mode"] ?: "mute") { "delta" -> Field("delta", "변화량 % (예: 10, -10)"); "level" -> Field("level", "녹음 음량 (0~200 %)"); else -> MuteChoice(st) }
            Text("Rewynd 의 녹음 믹서(녹화에 들어가는 소리)를 바꿉니다. 바로 적용됩니다.", color = TextSub, fontSize = 11.sp)
        }
        "command" -> { Field("cmd", "명령 (cmd /c)")
            Row(verticalAlignment = Alignment.CenterVertically) { Checkbox(st.fields["wait"] == "true", { st.fields["wait"] = it.toString() }); Text("끝날 때까지 기다리기 (실패하면 알려 줌 · 다시 누르면 멈춤)", fontSize = 13.sp) }
            Text("TapDeck 창에서 '명령 실행 허용'을 켜야 동작합니다.", color = Warn, fontSize = 11.sp) }
        "page" -> Choice(linkedMapOf("" to "← 뒤로") + pages.associate { it.optString("id") to it.optString("name") }, st.fields["page"] ?: "") { st.fields["page"] = it }
    }
    Row(verticalAlignment = Alignment.CenterVertically) {
        if (st.type != "page") TextButton(onClick = { val (a, e) = st.build(); err = e; a?.let(onTest) }) { Icon(Icons.Filled.PlayArrow, null, Modifier.size(18.dp)); Text(" 시험 실행") }
        err?.let { Text(it, color = Bad, fontSize = 12.sp) }
    }
}

/** 음소거: 전환 · 끄기 · 켜기 */
@Composable
private fun MuteChoice(st: ActionState) = Choice(linkedMapOf("toggle" to "켜기/끄기 전환", "on" to "소리 끄기", "off" to "소리 켜기"), st.fields["mute"]?.ifEmpty { null } ?: "toggle") { st.fields["mute"] = it }

@Composable
private fun OptionalAction(title: String, enabled: Boolean, onEnabled: (Boolean) -> Unit, st: ActionState, pages: List<JSONObject>, onTest: (JSONObject) -> Unit) {
    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(top = 10.dp)) {
        Text(title, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
        Switch(enabled, onEnabled)
    }
    if (enabled) ActionEditor(st, pages, onTest = onTest)
}

/** 버튼 편집이 다루는 칸 (나머지는 받은 그대로 둔다) */
private val ButtonFields = setOf("id", "label", "icon", "color", "textColor", "image", "hideLabel", "labelSize", "live", "kind", "action", "longAction", "doubleAction", "tripleAction", "offAction",
    "onLabel", "onIcon", "onColor", "state", "left", "right", "press", "page", "slider", "stateFrom", "piece", "deepAction")

/** 버튼 편집 (모양 · 동작) */
@Composable
fun ButtonEditor(
    pages: List<JSONObject>, currentPageId: String, b0: JSONObject, isNew: Boolean,
    onDismiss: () -> Unit, onDelete: () -> Unit, onDuplicate: (JSONObject) -> Unit, onSave: (JSONObject) -> Unit,
    onCreatePage: (String) -> String, onTest: (JSONObject) -> Unit
) {
    val ctx = LocalContext.current
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    var kind by remember { mutableStateOf(b0.kind()) }
    var label by remember { mutableStateOf(b0.optString("label")) }
    var hideLabel by remember { mutableStateOf(b0.optBoolean("hideLabel")) }
    var labelSize by remember { mutableIntStateOf(b0.optInt("labelSize", 0)) }
    var live by remember { mutableStateOf(b0.optString("live")) }
    var color by remember { mutableStateOf<String?>(b0.str("color") ?: "#6E56CF") }
    var textColor by remember { mutableStateOf(b0.str("textColor")) }
    var icon by remember { mutableStateOf(b0.str("icon") ?: "bolt") }
    var image by remember { mutableStateOf(b0.str("image")) }
    val action = remember { ActionState(b0.optJSONObject("action")) }
    var useLong by remember { mutableStateOf(b0.has("longAction")) }
    val longAction = remember { ActionState(b0.optJSONObject("longAction")) }
    var useOff by remember { mutableStateOf(b0.has("offAction")) }
    val offAction = remember { ActionState(b0.optJSONObject("offAction")) }
    var onLabel by remember { mutableStateOf(b0.str("onLabel") ?: "") }
    var onIcon by remember { mutableStateOf(b0.str("onIcon")) }
    var onColor by remember { mutableStateOf(b0.str("onColor")) }
    val left = remember { ActionState(b0.optJSONObject("left") ?: JSONObject().put("type", "volume").put("delta", -2)) }
    val right = remember { ActionState(b0.optJSONObject("right") ?: JSONObject().put("type", "volume").put("delta", 2)) }
    var usePress by remember { mutableStateOf(b0.has("press") || !b0.has("left")) }
    val press = remember { ActionState(b0.optJSONObject("press") ?: JSONObject().put("type", "volume").put("mute", "toggle")) }
    var folderPage by remember { mutableStateOf(b0.str("page")) }
    var useDouble by remember { mutableStateOf(b0.has("doubleAction")) }
    val doubleAction = remember { ActionState(b0.optJSONObject("doubleAction")) }
    var useTriple by remember { mutableStateOf(b0.has("tripleAction")) }
    val tripleAction = remember { ActionState(b0.optJSONObject("tripleAction")) }
    var stateFrom by remember { mutableStateOf(b0.optJSONObject("stateFrom")) }
    var piece by remember { mutableStateOf(b0.optJSONObject("piece")) }
    var pieceClick by remember { mutableStateOf(b0.optJSONObject("action")?.optString("type") == "piece") }
    var useDeep by remember { mutableStateOf(b0.has("deepAction")) }
    val deepAction = remember { ActionState(b0.optJSONObject("deepAction")) }
    val sl0 = b0.optJSONObject("slider")
    var slTarget by remember { mutableStateOf(sl0?.optString("target")?.ifBlank { null } ?: "volume") }
    var slApp by remember { mutableStateOf(sl0?.optString("app") ?: "") }
    var slChannel by remember { mutableStateOf(sl0?.optString("channel")?.ifBlank { null } ?: "desktop") }
    var slVertical by remember { mutableStateOf(sl0?.optBoolean("vertical", true) ?: true) }
    var tab by remember { mutableIntStateOf(0) }
    var iconFor by remember { mutableStateOf<String?>(null) }
    var err by remember { mutableStateOf<String?>(null) }
    var newPageName by remember { mutableStateOf("") }
    var allPages by remember { mutableStateOf(pages) }

    val picker = rememberLauncherForActivityResult(ActivityResultContracts.PickVisualMedia()) { uri ->
        if (uri != null) scope.launch {
            try { image = withContext(Dispatchers.IO) { DeckImages.fromUri(ctx, uri) } } catch (e: Exception) { toast.show("그림을 읽지 못했습니다: ${e.message}", true) }
        }
    }

    fun preview(): JSONObject {
        val o = JSONObject().put("id", "preview").put("label", label).put("icon", icon).put("color", color ?: "#6E56CF")
        if (kind != "button") o.put("kind", kind)
        textColor?.let { o.put("textColor", it) }; image?.let { o.put("image", it) }
        if (hideLabel) o.put("hideLabel", true); if (labelSize > 0) o.put("labelSize", labelSize)
        if (live.isNotEmpty() && (kind == "button" || kind == "toggle" || kind == "folder")) o.put("live", live)
        if (useLong) o.put("longAction", JSONObject())
        if (useDouble && (kind == "button" || kind == "toggle")) o.put("doubleAction", JSONObject())
        if (useTriple && (kind == "button" || kind == "toggle")) o.put("tripleAction", JSONObject())
        if (kind == "slider") o.put("slider", JSONObject().put("target", slTarget).put("vertical", slVertical))
        if (kind == "button" || kind == "toggle") stateFrom?.let { o.put("stateFrom", it) }
        if (kind == "button") piece?.let { o.put("piece", it) }
        if (kind == "toggle" || o.has("stateFrom")) { if (onLabel.isNotBlank()) o.put("onLabel", onLabel); onIcon?.let { o.put("onIcon", it) }; onColor?.let { o.put("onColor", it) } }
        return o
    }

    fun build(): JSONObject? {
        err = null
        val out = preview().put("id", b0.optString("id").ifEmpty { newId() })
        out.remove("longAction"); out.remove("doubleAction"); out.remove("tripleAction")
        if (kind == "empty") return JSONObject().put("id", out.optString("id")).put("kind", "empty").put("label", "")
        fun req(st: ActionState, key: String, name: String): Boolean {
            val (a, e) = st.build()
            if (a == null) { err = "$name: $e"; tab = 1; return false }
            out.put(key, a); return true
        }
        when (kind) {
            "toggle" -> {
                if (!req(action, "action", "켤 때 동작")) return null
                if (useOff && !req(offAction, "offAction", "끌 때 동작")) return null
                out.put("state", b0.optBoolean("state"))
            }
            "dial" -> {
                if (!req(left, "left", "왼쪽")) return null
                if (!req(right, "right", "오른쪽")) return null
                if (usePress && !req(press, "press", "가운데")) return null
            }
            "folder" -> { val p = folderPage ?: run { err = "열 페이지를 고르세요"; tab = 1; return null }; out.put("page", p) }
            "slider" -> {
                if (slTarget == "app" && slApp.isBlank()) { err = "앱 이름을 적으세요 (예: spotify.exe)"; tab = 1; return null }
                out.put("slider", JSONObject().put("target", slTarget).put("vertical", slVertical).apply {
                    if (slTarget == "app") put("app", slApp.trim())
                    if (slTarget == "renow") put("channel", slChannel.trim().ifEmpty { "desktop" })
                })
                if (slTarget == "steps") { if (!req(left, "left", "내릴 때")) return null; if (!req(right, "right", "올릴 때")) return null }
            }
            else -> if (piece != null && pieceClick) out.put("action", JSONObject().put("type", "piece")) else if (!req(action, "action", "동작")) return null
        }
        if (kind != "folder" && kind != "slider" && useLong && !req(longAction, "longAction", "길게 누르기")) return null
        if ((kind == "button" || kind == "toggle") && useDouble && !req(doubleAction, "doubleAction", "두 번 누르기")) return null
        if ((kind == "button" || kind == "toggle") && useTriple && !req(tripleAction, "tripleAction", "세 번 누르기")) return null
        if ((kind == "button" || kind == "toggle") && useDeep && !req(deepAction, "deepAction", "더 길게 누르기")) return null
        // 이 앱이 모르는 칸(새 버전 · PC 편집기의 것)은 지우지 않는다
        b0.keys().forEach { k -> if (k !in ButtonFields && !out.has(k)) out.put(k, b0.get(k)) }
        return out
    }

    // 뒤로 · 바깥 누르기 · 취소로 고치던 것을 말없이 잃지 않게
    fun sig(): String = listOf(preview().toString(), action, left, right, press, longAction, offAction, doubleAction, tripleAction, deepAction).joinToString("|") { (it as? ActionState)?.sig() ?: it.toString() } +
        listOf(useLong, useOff, usePress, useDouble, useTriple, useDeep, folderPage, slTarget, slApp, slChannel, slVertical, onLabel, onIcon, onColor, pieceClick)
    val first = remember { sig() }
    var asking by remember { mutableStateOf(false) }
    fun leave() { if (sig() == first) onDismiss() else asking = true }
    if (asking) AlertDialog(onDismissRequest = { asking = false }, title = { Text("고친 것을 저장할까요?") }, text = { Text("이 버튼에서 바꾼 내용이 아직 저장되지 않았습니다.") },
        confirmButton = { Button(onClick = { asking = false; build()?.let(onSave) }) { Text("저장") } },
        dismissButton = { Row { TextButton(onClick = { asking = false; onDismiss() }) { Text("버리기", color = Bad) }; TextButton(onClick = { asking = false }) { Text("계속 고치기") } } })

    // 탭 + 내용 + 아래 단추
    val body: @Composable (Modifier) -> Unit = { m ->
        Column(m) {
            if (kind != "empty") TabRow(selectedTabIndex = tab, containerColor = Color.Transparent) {
                Tab(tab == 0, { tab = 0 }, text = { Text("모양") }, icon = if (isShort()) null else ({ Icon(Icons.Filled.Palette, null) }))
                Tab(tab == 1, { tab = 1 }, text = { Text("동작") }, icon = if (isShort()) null else ({ Icon(Icons.Filled.Bolt, null) }))
            }
            Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = 24.dp, vertical = 8.dp)) {
                if (kind == "empty") { Text("빈 칸은 설정할 것이 없습니다.", color = TextSub, modifier = Modifier.padding(top = 24.dp)) }
                else if (tab == 0) {
                    SubTitle("이름")
                    OutlinedTextField(label, { label = it }, singleLine = true, modifier = Modifier.fillMaxWidth())
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Checkbox(hideLabel, { hideLabel = it }); Text("이름 숨기기")
                        Spacer(Modifier.width(20.dp))
                        Text("글자 크기 ${if (labelSize == 0) "기본" else "$labelSize"}", modifier = Modifier.width(110.dp), fontSize = 13.sp)
                        Slider(labelSize.toFloat(), { labelSize = it.toInt() }, valueRange = 0f..28f, steps = 27, modifier = Modifier.weight(1f))
                    }
                    if (kind == "button" || kind == "toggle" || kind == "folder") {
                        SubTitle("실시간 값")
                        Choice(LiveKinds, live) { live = it }
                        Text("버튼 위에 PC 의 지금 값(또는 시계)을 크게 보여 줍니다. 누르면 원래 동작을 그대로 실행합니다.", color = TextSub, fontSize = 11.sp)
                    }
                    if (kind == "button" || kind == "toggle") {
                        SubTitle("실제 상태로 바뀌는 그림")
                        val guess = if (stateFrom == null) suggestState(action.build().first) else null
                        if (stateFrom == null) Row(verticalAlignment = Alignment.CenterVertically) {
                            FilledTonalButton(onClick = { stateFrom = guess ?: JSONObject().put("kind", "mic") }) { Icon(Icons.Filled.Sensors, null); Spacer(Modifier.width(8.dp)); Text(if (guess != null) tr("넣기: ") + tr(stateSummary(guess)) else "상태 고르기") }
                        } else {
                            StateEditor(StateKinds, stateFrom!!) { stateFrom = it }
                            TextButton(onClick = { stateFrom = null }) { Text("빼기") }
                        }
                        Text(if (kind == "toggle") "이 상태를 보고 켜짐/꺼짐을 정합니다. PC 에서 직접 바꿔도 버튼이 따라갑니다." else "켜졌을 때 아래 '켜졌을 때 모양' 으로 바뀝니다. 하는 중이면 고리가 돌고, 문제가 있으면 빨간 표시가 붙습니다.", color = TextSub, fontSize = 11.sp)
                    }
                    if (kind == "button") { SubTitle("화면 조각"); PieceSection(piece, pieceClick, { if (piece == null && it != null) hideLabel = true; piece = it }, { pieceClick = it }) }
                    SubTitle("그림")
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        FilledTonalButton(onClick = { iconFor = "icon" }) { Icon(DeckIcons[icon] ?: Icons.Filled.Bolt, null); Spacer(Modifier.width(8.dp)); Text("아이콘 고르기") }
                        Spacer(Modifier.width(8.dp))
                        FilledTonalButton(onClick = { picker.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) }) { Icon(Icons.Filled.Image, null); Spacer(Modifier.width(8.dp)); Text("내 사진/그림") }
                        if (image != null) TextButton(onClick = { image = null }) { Text("그림 빼기") }
                    }
                    SubTitle("버튼 색")
                    ColorPick(color, { color = it ?: "#6E56CF" })
                    SubTitle("글자·아이콘 색")
                    ColorPick(textColor, { textColor = it }, allowDefault = true)
                    if (kind == "toggle" || stateFrom != null) {
                        SubTitle("켜졌을 때 모양")
                        OutlinedTextField(onLabel, { onLabel = it }, label = { Text("켜졌을 때 이름 (비우면 같음)") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                        Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(vertical = 6.dp)) {
                            FilledTonalButton(onClick = { iconFor = "onIcon" }) { Icon(DeckIcons[onIcon ?: icon] ?: Icons.Filled.Bolt, null); Spacer(Modifier.width(8.dp)); Text("켜졌을 때 아이콘") }
                            if (onIcon != null) TextButton(onClick = { onIcon = null }) { Text("같게") }
                        }
                        ColorPick(onColor, { onColor = it }, allowDefault = true)
                    }
                } else {
                    when (kind) {
                        "toggle" -> {
                            SubTitle("켤 때 동작"); ActionEditor(action, allPages, onTest = onTest)
                            OptionalAction("끌 때 다른 동작 (끄면 같은 동작)", useOff, { useOff = it }, offAction, allPages, onTest)
                        }
                        "dial" -> {
                            SubTitle("왼쪽 (왼쪽 누르기 / 왼쪽으로 끌기)"); ActionEditor(left, allPages, onTest = onTest)
                            SubTitle("오른쪽 (오른쪽 누르기 / 오른쪽으로 끌기)"); ActionEditor(right, allPages, onTest = onTest)
                            OptionalAction("가운데 누르기", usePress, { usePress = it }, press, allPages, onTest)
                        }
                        "slider" -> {
                            SubTitle("조절할 것")
                            Choice(SliderTargets, slTarget) { slTarget = it }
                            when (slTarget) {
                                "app" -> OutlinedTextField(slApp, { slApp = it }, label = { Text("앱 (exe)") }, placeholder = { Text("spotify.exe · discord.exe · chrome.exe") }, singleLine = true, modifier = Modifier.fillMaxWidth().padding(top = 6.dp))
                                "renow" -> {
                                    Choice(linkedMapOf("desktop" to "시스템 · 게임 소리", "mic" to "마이크"), if (slChannel == "mic") "mic" else "desktop") { slChannel = it }
                                    Text("슬라이더 100% = 녹음 음량 200%. 앱별 채널은 위 칸 대신 동작 'Rewynd 믹서'로 지정하세요.", color = TextSub, fontSize = 11.sp)
                                }
                                "steps" -> {
                                    SubTitle("올릴 때 (위/오른쪽으로 끌기)"); ActionEditor(right, allPages, onTest = onTest)
                                    SubTitle("내릴 때 (아래/왼쪽으로 끌기)"); ActionEditor(left, allPages, onTest = onTest)
                                }
                            }
                            Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(top = 8.dp)) {
                                Checkbox(slVertical, { slVertical = it }); Text("세로 슬라이더 (끄면 가로)")
                            }
                        }
                        "folder" -> {
                            SubTitle("열 페이지")
                            Choice(allPages.filter { it.optString("id") != currentPageId }.associate { it.optString("id") to (it.optString("name") + if (it.optBoolean("hidden")) " (숨김)" else "") }, folderPage ?: "") { folderPage = it }
                            SubTitle("또는 새 폴더 페이지 만들기 (숨김 + '뒤로' 버튼 포함)")
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                OutlinedTextField(newPageName, { newPageName = it }, singleLine = true, placeholder = { Text(label.ifBlank { "폴더 이름" }) }, modifier = Modifier.weight(1f))
                                Spacer(Modifier.width(8.dp))
                                Button(onClick = {
                                    val id = onCreatePage(newPageName.ifBlank { label.ifBlank { "폴더" } })
                                    folderPage = id; newPageName = ""
                                    allPages = allPages + JSONObject().put("id", id).put("name", "새 폴더").put("hidden", true)
                                }) { Text("만들기") }
                            }
                            Text("팁: 폴더 페이지는 탭에 보이지 않고, 이 버튼으로만 들어갑니다. 저장 후 편집 모드에서 그 페이지를 꾸미세요.", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
                        }
                        else -> { SubTitle("누를 때 동작"); if (piece != null && pieceClick) Text("화면 조각의 그 자리를 클릭합니다. 바꾸려면 '모양 › 화면 조각' 에서 '다른 동작' 을 고르세요.", color = TextSub, fontSize = 13.sp) else ActionEditor(action, allPages, onTest = onTest) }
                    }
                    if (kind != "folder" && kind != "slider") OptionalAction("길게 누를 때 동작", useLong, { useLong = it }, longAction, allPages, onTest)
                    if ((kind == "button" || kind == "toggle") && (Experiments.pressSplit || useDeep))
                        OptionalAction("더 길게 (또는 세게) 누를 때 동작", useDeep, { useDeep = it }, deepAction, allPages, onTest)
                    if (kind == "button" || kind == "toggle") {
                        OptionalAction("두 번 누를 때 동작", useDouble, { useDouble = it }, doubleAction, allPages, onTest)
                        OptionalAction("세 번 누를 때 동작", useTriple, { useTriple = it }, tripleAction, allPages, onTest)
                        if (useDouble || useTriple) Text("두 번·세 번 동작이 있으면 한 번 누르기는 인식 간격(덱 설정)만큼 기다린 뒤 실행됩니다.", color = TextSub, fontSize = 11.sp)
                    }
                }
                Spacer(Modifier.height(16.dp))
            }
            HorizontalDivider()
            Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
                if (!isNew) {
                    TextButton(onClick = onDelete) { Icon(Icons.Filled.Delete, null, tint = Bad); Text(" 삭제", color = Bad) }
                    TextButton(onClick = { build()?.let(onDuplicate) }) { Icon(Icons.Filled.ContentCopy, null); Text(" 복제") }
                }
                err?.let { Text(it, color = Bad, fontSize = 12.sp, modifier = Modifier.weight(1f).padding(horizontal = 8.dp)) } ?: Spacer(Modifier.weight(1f))
                TextButton(onClick = ::leave) { Text("취소") }
                Spacer(Modifier.width(6.dp))
                Button(onClick = { build()?.let(onSave) }) { Text("저장") }
            }
        }
    }

    Dialog(onDismissRequest = ::leave, properties = DialogProperties(usePlatformDefaultWidth = false)) {
        Surface(shape = RoundedCornerShape(22.dp), color = Surface1, modifier = Modifier.fillMaxWidth(if (isNarrow()) 0.97f else 0.88f).fillMaxHeight(0.92f)) {
            DeckLivePoller(listOf(preview()))
            val narrow = isNarrow()
            // 폰 세로: 미리보기와 종류를 위에 짧게, 내용은 화면 너비 그대로
            if (narrow && isShort()) Column(Modifier.fillMaxSize()) {
                // 화면 나누기처럼 좁고 낮은 창: 한 줄로
                Row(Modifier.fillMaxWidth().background(Surface2.copy(alpha = 0.4f)).padding(horizontal = 10.dp, vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                    DeckTile(preview().put("hideLabel", true), 11, 10.dp, running = false, editMode = false, preview = true, modifier = Modifier.size(40.dp))
                    Spacer(Modifier.width(10.dp))
                    Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(6.dp)) { ButtonKinds.forEach { (k, v) -> FilterChip(k == kind, { kind = k }, label = { Text(v) }) } }
                }
                body(Modifier.weight(1f))
            } else if (narrow) Column(Modifier.fillMaxSize()) {
                Row(Modifier.fillMaxWidth().background(Surface2.copy(alpha = 0.4f)).padding(12.dp), verticalAlignment = Alignment.CenterVertically) {
                    DeckTile(preview(), 11, 14.dp, running = false, editMode = false, preview = true, modifier = Modifier.size(84.dp))
                    Spacer(Modifier.width(12.dp))
                    Column(Modifier.weight(1f)) { Text(if (isNew) "버튼 추가" else "버튼 편집", fontWeight = FontWeight.Bold, modifier = Modifier.padding(bottom = 6.dp)); Choice(ButtonKinds, kind) { kind = it } }
                }
                body(Modifier.weight(1f))
            } else Row(Modifier.fillMaxSize()) {
                // 왼쪽: 미리보기 + 종류
                Column(Modifier.width(240.dp).fillMaxHeight().background(Surface2.copy(alpha = 0.4f)).verticalScroll(rememberScrollState()).padding(22.dp)) {
                    Text(if (isNew) "버튼 추가" else "버튼 편집", fontSize = 22.sp, fontWeight = FontWeight.Bold)
                    Spacer(Modifier.height(18.dp))
                    DeckTile(preview(), 13, 18.dp, running = false, editMode = false, preview = true, modifier = Modifier.size(140.dp).align(Alignment.CenterHorizontally))
                    Spacer(Modifier.height(18.dp))
                    Text("종류", color = TextSub, fontSize = 12.sp)
                    ButtonKinds.forEach { (k, name) ->
                        Row(Modifier.fillMaxWidth().clickable { kind = k }.padding(vertical = 2.dp), verticalAlignment = Alignment.CenterVertically) {
                            RadioButton(kind == k, { kind = k }); Text(name)
                        }
                    }
                    Text(
                        when (kind) {
                            "toggle" -> "누를 때마다 켜짐/꺼짐이 바뀌고, 상태에 따라 다른 동작·모양을 씁니다."
                            "dial" -> "가장자리를 원을 그리며 돌리면 한 칸씩 실행됩니다 (볼륨·밝기·스크롤). 왼쪽/오른쪽 누르기, 가운데를 좌우로 끌기도 됩니다."
                            "slider" -> "누르거나 끈 위치가 값이 됩니다 (PC 볼륨·앱 볼륨·마이크·Rewynd 녹음). '단계'는 끈 만큼 동작을 반복합니다."
                            "folder" -> "다른 페이지를 엽니다. 숨김 페이지로 만들면 폴더처럼 동작합니다."
                            "empty" -> "자리만 차지하는 빈 칸입니다."
                            else -> "누르면 동작을 실행합니다. 길게 누르기 동작도 따로 줄 수 있습니다."
                        }, color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 8.dp)
                    )
                }
                body(Modifier.weight(1f).fillMaxHeight())
            }
        }
    }

    iconFor?.let { which ->
        IconPickerDialog(if (which == "onIcon") onIcon else icon, onDismiss = { iconFor = null }) { k ->
            if (which == "onIcon") onIcon = k else { icon = k; image = null }
            iconFor = null
        }
    }
}

/** 덱 전체 설정: 열·행·글자·간격·모서리·배경·자동 전환·내보내기/가져오기 */
@Composable
fun DeckSettingsDialog(d: JSONObject, onDismiss: () -> Unit, onChange: () -> Unit, onSave: () -> Unit, onExport: () -> Unit, onImport: () -> Unit) {
    var cols by remember { mutableIntStateOf(d.optInt("columns", 5)) }
    var rows by remember { mutableIntStateOf(d.optInt("rows", 0)) }
    var label by remember { mutableIntStateOf(d.optInt("labelSize", 13)) }
    var gap by remember { mutableIntStateOf(d.optInt("gap", 12)) }
    var radius by remember { mutableIntStateOf(d.optInt("radius", 18)) }
    var bg by remember { mutableStateOf(d.str("background")) }
    var auto by remember { mutableStateOf(d.optBoolean("autoSwitch")) }
    var tap by remember { mutableIntStateOf(d.optInt("tapMs", 300) / 10) }
    var long by remember { mutableIntStateOf(d.optInt("longMs", 500) / 10) }
    var dialDeg by remember { mutableIntStateOf(d.optInt("dialDeg", 24)) }
    fun apply() {
        d.put("columns", cols).put("rows", rows).put("labelSize", label).put("gap", gap).put("radius", radius).put("autoSwitch", auto)
        d.put("tapMs", tap * 10).put("longMs", long * 10).put("dialDeg", dialDeg)
        if (bg == null) d.remove("background") else d.put("background", bg)
        onChange()
    }
    @Composable fun S(name: String, v: Int, range: IntRange, text: String = "$v", set: (Int) -> Unit) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(name, modifier = Modifier.width(120.dp)); Text(text, modifier = Modifier.width(80.dp), color = Accent, fontWeight = FontWeight.SemiBold)
            Slider(v.toFloat(), { set(it.toInt()); apply() }, valueRange = range.first.toFloat()..range.last.toFloat(), steps = if (range.last - range.first > 40) 0 else range.last - range.first - 1, modifier = Modifier.weight(1f))
        }
    }
    AlertDialog(
        onDismissRequest = { apply(); onSave() },
        confirmButton = { Button(onClick = { apply(); onSave() }) { Text("저장") } },
        dismissButton = {
            Row {
                TextButton(onClick = onExport) { Icon(Icons.Filled.Upload, null); Text(" 내보내기") }
                TextButton(onClick = onImport) { Icon(Icons.Filled.Download, null); Text(" 가져오기") }
            }
        },
        title = { Text("덱 설정") },
        text = {
            Column(Modifier.widthIn(min = 560.dp).verticalScroll(rememberScrollState())) {
                S("열 (가로 칸)", cols, 2..10) { cols = it }
                S("행 (세로 칸)", rows, 0..10, if (rows == 0) "스크롤" else "$rows") { rows = it }
                Text("행을 정하면 버튼 크기가 화면에 꼭 맞게 줄어듭니다. 0 이면 넘치는 만큼 스크롤.", color = TextSub, fontSize = 11.sp)
                S("글자 크기", label, 8..28) { label = it }
                S("간격", gap, 0..40, "${gap}dp") { gap = it }
                S("모서리", radius, 0..60, "${radius}dp") { radius = it }
                SubTitle("손동작")
                S("두·세 번 간격", tap, 12..90, "${tap * 10}ms") { tap = it }
                Text("이 시간 안에 다시 누르면 두 번·세 번 누르기로 셉니다. 길수록 인식이 쉽지만 한 번 누르기가 늦게 실행됩니다 (두/세 번 동작이 있는 버튼만).", color = TextSub, fontSize = 11.sp)
                S("길게 누르기", long, 20..200, "${long * 10}ms") { long = it }
                S("다이얼 한 칸", dialDeg, 8..90, "${dialDeg}°") { dialDeg = it }
                SubTitle("배경")
                ColorPick(bg, { bg = it; apply() }, allowDefault = true)
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(top = 14.dp)) {
                    Column(Modifier.weight(1f)) {
                        Text("앞 창에 따라 페이지 자동 전환", fontWeight = FontWeight.SemiBold)
                        Text("페이지 설정에서 프로그램(예: chrome.exe)을 지정하면, PC에서 그 창을 앞에 두었을 때 그 페이지로 바뀝니다.", color = TextSub, fontSize = 12.sp)
                    }
                    Switch(auto, { auto = it; apply() })
                }
                Text("내보내기/가져오기: 덱 전체(그림 포함)를 파일 하나로 저장하거나 불러옵니다. 가져오면 지금 덱을 바꿉니다.", color = TextSub, fontSize = 11.sp, modifier = Modifier.padding(top = 12.dp))
            }
        }
    )
}

/** 지금 페이지 설정: 이름 · 순서 · 숨김(폴더용) · 자동 전환 프로그램 · 삭제 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun PageSettingsDialog(d: JSONObject, page: JSONObject, onDismiss: () -> Unit, onDelete: () -> Unit, onMove: (Int) -> Unit) {
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    var name by remember { mutableStateOf(page.optString("name")) }
    var hidden by remember { mutableStateOf(page.optBoolean("hidden")) }
    val apps = remember { mutableStateListOf<String>().apply { page.optJSONArray("apps")?.let { a -> for (i in 0 until a.length()) add(a.optString(i)) } } }
    var newApp by remember { mutableStateOf("") }
    var confirmDelete by remember { mutableStateOf(false) }
    fun apply() {
        page.put("name", name.ifBlank { "페이지" }).put("hidden", hidden)
        if (apps.isEmpty()) page.remove("apps") else page.put("apps", JSONArray(apps.toList()))
    }
    AlertDialog(
        onDismissRequest = { apply(); onDismiss() },
        confirmButton = { Button(onClick = { apply(); onDismiss() }) { Text("확인") } },
        dismissButton = { TextButton(onClick = { confirmDelete = true }) { Text("페이지 삭제", color = Bad) } },
        title = { Text("페이지 설정") },
        text = {
            Column(Modifier.widthIn(min = 520.dp).verticalScroll(rememberScrollState())) {
                OutlinedTextField(name, { name = it }, label = { Text("이름") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(top = 8.dp)) {
                    Text("순서", modifier = Modifier.weight(1f))
                    OutlinedButton(onClick = { onMove(-1) }) { Icon(Icons.Filled.ChevronLeft, null); Text("앞으로") }
                    Spacer(Modifier.width(8.dp))
                    OutlinedButton(onClick = { onMove(1) }) { Text("뒤로"); Icon(Icons.Filled.ChevronRight, null) }
                }
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(top = 8.dp)) {
                    Column(Modifier.weight(1f)) {
                        Text("탭에 숨기기 (폴더 전용)", fontWeight = FontWeight.SemiBold)
                        Text("숨기면 '폴더' 버튼이나 '페이지 이동' 동작으로만 들어갑니다.", color = TextSub, fontSize = 12.sp)
                    }
                    Switch(hidden, { hidden = it })
                }
                SubTitle("자동 전환 프로그램")
                Text("PC에서 이 프로그램 창이 앞에 오면 이 페이지로 바뀝니다 (덱 설정에서 자동 전환을 켜야 함).", color = TextSub, fontSize = 12.sp)
                FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.padding(vertical = 6.dp)) {
                    apps.forEach { a -> InputChip(selected = false, onClick = { apps.remove(a) }, label = { Text(a) }, trailingIcon = { Icon(Icons.Filled.Close, null, Modifier.size(16.dp)) }) }
                }
                Row(verticalAlignment = Alignment.CenterVertically) {
                    OutlinedTextField(newApp, { newApp = it }, singleLine = true, placeholder = { Text("예: chrome.exe") }, modifier = Modifier.weight(1f))
                    Spacer(Modifier.width(8.dp))
                    Button(onClick = { val x = newApp.trim(); if (x.isNotEmpty() && apps.none { it.equals(x, true) }) apps.add(if (x.contains('.')) x else "$x.exe"); newApp = "" }) { Text("추가") }
                }
                TextButton(onClick = {
                    scope.launch {
                        try {
                            val exe = PcClient.getJson("/api/foreground").optString("exe")
                            if (exe.isBlank() || exe.equals("PcLinkHost.exe", true)) toast.show("PC 앞 창을 알 수 없습니다", true)
                            else if (apps.none { it.equals(exe, true) }) { apps.add(exe); toast.show("$exe 추가") }
                        } catch (e: Exception) { toast.show(e.message ?: "실패", true) }
                    }
                }) { Icon(Icons.Filled.Computer, null); Text(" 지금 PC 앞 창 프로그램 넣기") }
            }
        }
    )
    if (confirmDelete) AlertDialog(
        onDismissRequest = { confirmDelete = false },
        confirmButton = { Button(onClick = { confirmDelete = false; onDelete() }, colors = ButtonDefaults.buttonColors(containerColor = Bad)) { Text("삭제") } },
        dismissButton = { TextButton(onClick = { confirmDelete = false }) { Text("취소") } },
        title = { Text("'${page.optString("name")}' 삭제") },
        text = { Text("이 페이지와 버튼 ${page.optJSONArray("buttons")?.length() ?: 0}개를 지웁니다.") }
    )
}

private fun launchFrom(st: ActionState) = st.fields["from"]?.ifEmpty { null }
    ?: if (st.fields["path"].isNullOrEmpty() && st.fields["apps"].isNullOrEmpty()) "installed" else "path"

/** 프로그램 실행: '설치된 프로그램(PC)에서 고르기' / '직접 경로 입력' */
@Composable
private fun LaunchPicker(st: ActionState, multi: Boolean) {
    val from = launchFrom(st)
    LaunchedEffect(Unit) { if (st.fields["from"].isNullOrEmpty()) st.fields["from"] = from }
    Choice(linkedMapOf("installed" to "설치된 프로그램에서 고르기", "path" to "직접 경로 입력"), from) { st.fields["from"] = it }
    Spacer(Modifier.height(6.dp))
    if (from != "installed") return
    var all by remember { mutableStateOf<List<Triple<String, String, Boolean>>?>(null) }
    var err by remember { mutableStateOf<String?>(null) }
    var q by remember { mutableStateOf("") }
    LaunchedEffect(Unit) {
        try {
            val a = PcClient.getArray("/api/deck/installed-apps")
            all = (0 until a.length()).map { val o = a.getJSONObject(it); Triple(o.optString("name"), o.optString("path"), o.optBoolean("store")) }
        } catch (e: Exception) { err = "PC 의 프로그램 목록을 못 불러왔습니다 (TapDeck PC 1.0.10 이상 필요). '직접 경로 입력'을 쓰세요." }
    }
    OutlinedTextField(q, { q = it }, label = { Text("검색") }, placeholder = { Text("예: obs, 디스코드, 계산기") }, singleLine = true, modifier = Modifier.fillMaxWidth())
    val list = all
    when {
        err != null -> Text(err!!, color = TextSub, fontSize = 12.sp)
        list == null -> Text("PC 의 설치된 프로그램을 불러오는 중…", color = TextSub, fontSize = 12.sp)
        else -> Column(Modifier.fillMaxWidth().heightIn(max = 220.dp).verticalScroll(rememberScrollState()).padding(vertical = 4.dp)) {
            list.filter { q.isBlank() || it.first.contains(q, true) || it.second.contains(q, true) }.take(200).forEach { (name, path, store) ->
                val picked = if (multi) st.fields["apps"].orEmpty().lines().any { it.substringBefore('|').trim().equals(path, true) } else st.fields["path"] == path
                Row(Modifier.fillMaxWidth().clickable {
                    if (multi) {
                        val cur = st.fields["apps"].orEmpty().trimEnd()
                        if (!picked) st.fields["apps"] = if (cur.isEmpty()) path else "$cur\n$path"
                        else st.fields["apps"] = cur.lines().filterNot { it.substringBefore('|').trim().equals(path, true) }.joinToString("\n")
                    } else { st.fields["path"] = path; st.fields["name"] = name; st.fields["namefor"] = path }
                }.padding(vertical = 8.dp, horizontal = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                    Icon(if (picked) Icons.Filled.CheckCircle else Icons.Filled.Apps, null, tint = if (picked) MaterialTheme.colorScheme.primary else TextSub, modifier = Modifier.size(18.dp))
                    Spacer(Modifier.width(10.dp))
                    Text(name + if (store) "  (스토어 앱)" else "", fontSize = 14.sp)
                }
            }
        }
    }
    Text(if (multi) "누를 때마다 목록에 넣고 빼집니다. 인수는 아래 목록에서 '경로 | 인수' 로." else "고르면 아래 '프로그램 경로'에 들어갑니다. 스토어 앱은 인수를 받지 않습니다.", color = TextSub, fontSize = 11.sp)
    Spacer(Modifier.height(6.dp))
}

@Composable
private fun LaunchExamples(multi: Boolean) {
    Text("문법 예시", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
    val ex = if (multi) listOf(
        "C:\\Program Files\\obs-studio\\bin\\64bit\\obs64.exe | --startreplaybuffer" to "",
        "chrome.exe | https://twitch.tv" to "",
        "%LOCALAPPDATA%\\Discord\\Update.exe | --processStart Discord.exe" to "",
        "steam://rungameid/730" to "",
        "# memo" to "# 으로 시작하는 줄은 메모 (실행하지 않음)"
    ) else listOf(
        "notepad.exe" to "Windows 에 있는 프로그램 이름",
        "C:\\Program Files\\OBS\\obs64.exe" to "전체 경로 (따옴표 없이)",
        "%LOCALAPPDATA%\\Discord\\Update.exe" to "환경 변수",
        "C:\\Tools\\start.bat · game.lnk" to "배치 파일 · 바로 가기",
        "discord: · steam://rungameid/730" to "앱 주소",
        "shell:AppsFolder\\<AppID>" to "스토어 앱 (목록에서 고르면 자동)"
    )
    Column(Modifier.fillMaxWidth().background(MaterialTheme.colorScheme.surfaceVariant, RoundedCornerShape(8.dp)).padding(10.dp)) {
        ex.forEach { (code, what) ->
            Text(code, fontFamily = androidx.compose.ui.text.font.FontFamily.Monospace, fontSize = 12.sp)
            if (what.isNotEmpty()) Text(what, color = TextSub, fontSize = 11.sp, modifier = Modifier.padding(bottom = 4.dp))
        }
    }
}

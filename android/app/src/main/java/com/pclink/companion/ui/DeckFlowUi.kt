package com.pclink.companion.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.PcClient
import com.pclink.companion.net.VersionMatch
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import org.json.JSONArray
import org.json.JSONObject

// ───────── 실제 상태 (버튼 그림 · 흐름의 조건) ─────────

val StateKinds = linkedMapOf(
    "mic" to "마이크 켜짐", "mute" to "PC 소리 꺼짐", "app_mute" to "앱 소리 꺼짐", "app_run" to "앱이 켜져 있음", "app_front" to "앱이 맨 앞", "rec" to "Rewynd 녹화 중",
    "obs_rec" to "OBS 녹화 중", "obs_stream" to "OBS 방송 중", "http" to "웹 주소의 답", "file" to "PC 의 파일", "run" to "이 버튼의 결과"
)
/** 흐름의 조건에만 */
val CondKinds = StateKinds.filterKeys { it != "run" } + linkedMapOf("volume" to "볼륨이 이 값 이상", "time" to "이 시간대")
val StateWords = linkedMapOf("on" to "맞음", "off" to "아님", "busy" to "하는 중", "bad" to "문제")

fun stateSummary(f: JSONObject?): String {
    val k = f?.optString("kind").orEmpty(); val name = (CondKinds + StateKinds)[k] ?: return "정하지 않음"
    return when (k) {
        "app_mute", "app_run", "app_front" -> "$name (${f!!.optString("app")})"
        "volume" -> "$name (${f!!.optString("min", "50")})"
        "time" -> "${f!!.optString("after").ifEmpty { "00:00" }}–${f.optString("before").ifEmpty { "24:00" }}"
        else -> name
    }
}

/** 이 동작에 맞는 상태 (버튼 편집에서 한 번에 넣기) */
fun suggestState(a: JSONObject?): JSONObject? = when (a?.optString("type")) {
    "mic" -> JSONObject().put("kind", "mic")
    "volume" -> if (a.has("mute")) JSONObject().put("kind", "mute") else null
    "app_volume" -> if (a.has("mute")) JSONObject().put("kind", "app_mute").put("app", a.optString("app")) else null
    "replay" -> if (a.optString("op").startsWith("record")) JSONObject().put("kind", "rec") else null
    "obs" -> when (a.optString("action")) { "record" -> JSONObject().put("kind", "obs_rec"); "stream" -> JSONObject().put("kind", "obs_stream"); else -> null }
    "command", "macro" -> if (isFlow(a)) JSONObject().put("kind", "run") else null
    else -> null
}

/** 상태를 고르고 칸 채우기. 고른 것이 지금 어떤지 바로 보여 준다 */
@Composable
fun StateEditor(kinds: Map<String, String>, from: JSONObject, onChange: (JSONObject) -> Unit) {
    val kind = from.optString("kind")
    fun edit(k: String, v: String) { val o = JSONObject(from.toString()); if (v.isBlank()) o.remove(k) else o.put(k, v); onChange(o) }
    @Composable fun Field(k: String, l: String, hint: String = "", single: Boolean = true) =
        OutlinedTextField(from.optString(k), { edit(k, it) }, label = { Text(l) }, placeholder = { Text(hint) }, singleLine = single, modifier = Modifier.fillMaxWidth().padding(top = 6.dp))
    Choice(kinds, kind) { if (it != kind) onChange(JSONObject().put("kind", it).apply { from.str("app")?.let { a -> if (it.startsWith("app_")) put("app", a) } }) }
    when (kind) {
        "app_mute", "app_run", "app_front" -> Field("app", "앱 (실행 파일 이름)", "discord · obs64 · chrome")
        "volume" -> Field("min", "볼륨 (0~100)", "50")
        "time" -> Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { Box(Modifier.weight(1f)) { Field("after", "부터", "18:00") }; Box(Modifier.weight(1f)) { Field("before", "까지", "23:00") } }
        "http", "file" -> {
            if (kind == "http") { Field("url", "주소", "http://homeassistant.local:8123/api/states/light.desk"); Field("headers", "헤더 (선택, 한 줄에 '이름: 값')", "Authorization: Bearer …", single = false) }
            else Field("path", "파일 (PC 의 전체 경로)", "C:\\Work\\build.log")
            Text(if (kind == "http") "답에 이 글자가 있으면 (비우면 답이 오기만 하면 켜짐)" else "파일 끝부분에 이 글자가 있으면 (비우면 파일이 있기만 하면 켜짐)", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 8.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Box(Modifier.weight(1f)) { Field("on", "켜짐", if (kind == "http") "\"state\":\"on\"" else "BUILD OK") }
                Box(Modifier.weight(1f)) { Field("busy", "하는 중", if (kind == "http") "in_progress" else "BUILDING") }
                Box(Modifier.weight(1f)) { Field("bad", "문제", if (kind == "http") "failure" else "FAILED") }
            }
            if (kind == "http") Field("every", "확인 간격 (초, 5 이상)", "10")
        }
        "run" -> Text("이 버튼이 실행한 흐름이나 '끝날 때까지 기다리는 명령' 의 결과입니다. 하는 중 · 끝남 · 실패를 보여 줍니다.", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
    }
    if (kind.isEmpty() || kind == "run") return
    var now by remember { mutableStateOf<DeckLive.St?>(null) }
    var err by remember { mutableStateOf<String?>(null) }
    LaunchedEffect(from.toString()) {
        now = null; delay(500)
        while (true) {
            try {
                val o = DeckLive.ask(JSONArray().put(JSONObject().put("id", "_").put("from", from))).optJSONObject("states")?.optJSONObject("_")
                now = DeckLive.St(o?.optString("s") ?: "none", o?.optString("t") ?: ""); err = null
            } catch (e: Exception) { err = if (VersionMatch.pcBelow(1, 9)) NEED_PC else e.message }
            delay(1500)
        }
    }
    val (c, t) = if (err != null) Warn to err!! else when (now?.s) { null -> TextSub to "확인하는 중…"; "on" -> Good to "지금: 맞음"; "off" -> TextSub to "지금: 아님"; "busy" -> Warn to "지금: 하는 중"; "bad" -> Bad to "지금: 문제"; else -> Warn to "지금은 알 수 없음 (앱이 꺼져 있거나 이름이 다름)" }
    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(top = 8.dp)) {
        Box(Modifier.size(9.dp).background(c, RoundedCornerShape(50))); Spacer(Modifier.width(8.dp)); Text(t, fontSize = 13.sp, color = TextMain)
        now?.t?.takeIf { it.isNotEmpty() }?.let { Text("  $it", fontSize = 12.sp, color = TextSub, maxLines = 1, overflow = TextOverflow.Ellipsis) }
    }
}
const val NEED_PC = "PC 의 TapDeck 을 1.9 이상으로 업데이트하면 쓸 수 있습니다"

// ───────── 흐름 편집 ─────────

private val StepKinds = linkedMapOf("action" to "동작", "delay" to "잠깐 기다리기", "wait" to "될 때까지 기다리기", "if" to "조건", "repeat" to "반복", "stop" to "여기서 끝")

fun stepSummary(s: JSONObject): String = when (s.optString("type")) {
    "delay" -> "${(s.optInt("ms", 100) / 1000.0).toString().removeSuffix(".0")}초 기다리기"
    "wait" -> "기다리기: ${stateSummary(s.optJSONObject("from"))} → ${StateWords[s.optString("is", "on")]} · ${s.optInt("sec", 30)}초까지"
    "if" -> "만약 ${stateSummary(s.optJSONObject("from"))} → ${StateWords[s.optString("is", "on")]}"
    "repeat" -> if (s.optJSONObject("from")?.str("kind") != null) "동안 반복: ${stateSummary(s.optJSONObject("from"))} → ${StateWords[s.optString("is", "on")]}" else "${s.optInt("times", 2)}번 반복"
    "stop" -> "여기서 끝"
    else -> actionSummary(s)
}

@OptIn(ExperimentalLayoutApi::class)
/** 단계 목록. json 은 배열 글자 그대로 (예전 매크로와 같은 모양), 바꿀 때마다 돌려준다 */
@Composable
fun FlowEditor(json: String, onChange: (String) -> Unit) {
    var raw by remember { mutableStateOf(false) }
    var root by remember { mutableStateOf(try { JSONArray(json) } catch (_: Exception) { null }) }
    var rev by remember { mutableIntStateOf(0) }
    var editing by remember { mutableStateOf<Pair<JSONArray, Int>?>(null) }
    var adding by remember { mutableStateOf<JSONArray?>(null) }
    val scope = rememberCoroutineScope()
    var test by remember { mutableStateOf<JSONObject?>(null) }
    var testErr by remember { mutableStateOf<String?>(null) }
    fun changed() { rev++; test = null; root?.let { onChange(it.toString(2)) } }
    val r = root
    if (raw || r == null) {
        Text("단계 목록(JSON). 각 단계는 다른 동작과 같고 {\"type\":\"delay\",\"ms\":200} 으로 기다립니다.", color = TextSub, fontSize = 11.sp)
        OutlinedTextField(json, { onChange(it) }, modifier = Modifier.fillMaxWidth().heightIn(min = 150.dp), textStyle = LocalTextStyle.current.copy(fontSize = 12.sp))
        TextButton(onClick = { try { root = JSONArray(json); raw = false } catch (_: Exception) { testErr = "JSON 을 읽을 수 없습니다" } }) { Text("목록으로 보기") }
        testErr?.let { Text(it, color = Bad, fontSize = 12.sp) }
        return
    }
    val trace = remember(test) { test?.optJSONArray("trace")?.objects()?.associateBy { it.optString("at") } ?: emptyMap() }
    val alive = test?.optString("state") in setOf("running", "paused")
    key(rev) {
        Column(Modifier.fillMaxWidth().background(Surface2.copy(alpha = 0.45f), RoundedCornerShape(12.dp)).padding(6.dp)) {
            if (r.length() == 0) Text("아직 단계가 없습니다. 아래에서 넣어 보세요.", color = TextSub, fontSize = 13.sp, modifier = Modifier.padding(10.dp))
            Steps(r, "", 0, trace, if (alive) test?.optString("at") else null, onEdit = { a, i -> editing = a to i }, onAdd = { adding = it }, onChanged = ::changed)
        }
    }
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.padding(top = 4.dp)) {
        if (!alive) {
            FilledTonalButton(onClick = { adding = r }) { Icon(Icons.Filled.Add, null, Modifier.size(18.dp)); Text(" 단계 넣기") }
            OutlinedButton(enabled = r.length() > 0, onClick = {
                scope.launch { testErr = null; try { test = PcClient.post("/api/action/flow", JSONObject().put("steps", r)) } catch (e: Exception) { testErr = if (VersionMatch.pcBelow(1, 9)) NEED_PC else e.message } }
            }) { Icon(Icons.Filled.SkipNext, null, Modifier.size(18.dp)); Text(" 한 단계씩 시험") }
            TextButton(onClick = { raw = true }) { Text("JSON") }
        } else {
            fun op(o: String) = scope.launch { try { test = PcClient.post("/api/action/flow/${test?.optString("id")}/$o") } catch (e: Exception) { testErr = e.message; test = null } }
            Button(enabled = test?.optString("state") == "paused", onClick = { op("next") }) { Icon(Icons.Filled.SkipNext, null, Modifier.size(18.dp)); Text(" 다음 단계") }
            OutlinedButton(enabled = test?.optString("state") == "paused", onClick = { op("go") }) { Text("끝까지") }
            OutlinedButton(onClick = { op("stop") }) { Text("멈추기") }
        }
    }
    // 오래 걸리는 단계(기다리기)는 끝날 때까지 지켜봄. 편집 창을 닫으면 멈춘다
    LaunchedEffect(test?.optString("id"), test?.optString("state")) {
        while (test?.optString("state") == "running") { delay(400); try { test = PcClient.getJson("/api/action/flow/${test?.optString("id")}") } catch (_: Exception) { break } }
    }
    val live by rememberUpdatedState(test)
    DisposableEffect(Unit) { onDispose { live?.let { t -> if (t.optString("state") in setOf("running", "paused")) @OptIn(kotlinx.coroutines.DelicateCoroutinesApi::class) kotlinx.coroutines.GlobalScope.launch { try { PcClient.post("/api/action/flow/${t.optString("id")}/stop") } catch (_: Exception) {} } } } }
    test?.takeIf { !alive }?.let { Text(it.optString("message"), color = if (it.optString("state") == "bad") Bad else Good, fontSize = 13.sp, modifier = Modifier.padding(top = 4.dp)) }
    testErr?.let { Text(it, color = Bad, fontSize = 12.sp) }
    if (runsOn(JSONObject().put("type", "macro").put("steps", r))) Text("누르면 PC 에서 이어서 돌아갑니다. 도는 동안 다시 누르면 멈춥니다.", color = TextSub, fontSize = 11.sp, modifier = Modifier.padding(top = 4.dp))

    adding?.let { arr ->
        AlertDialog(onDismissRequest = { adding = null }, confirmButton = { TextButton(onClick = { adding = null }) { Text("닫기") } }, title = { Text("단계 넣기") }, text = {
            Column {
                val desc = mapOf("action" to "단축키 · 앱 실행 · 소리 · 창처럼 버튼이 하는 일", "delay" to "정한 시간만큼", "wait" to "예: OBS 가 켜질 때까지, 빌드가 끝날 때까지", "if" to "예: 마이크가 켜져 있으면 이 단계들을, 아니면 저 단계들을", "repeat" to "몇 번, 또는 그 상태인 동안", "stop" to "나머지 단계를 하지 않고 끝냄")
                StepKinds.forEach { (k, name) ->
                    Column(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).clickable {
                        val cond = JSONObject().put("kind", "mic")
                        val s = when (k) {
                            "action" -> JSONObject().put("type", "hotkey").put("keys", ""); "delay" -> JSONObject().put("type", "delay").put("ms", 500)
                            "wait" -> JSONObject().put("type", "wait").put("from", JSONObject().put("kind", "app_run").put("app", "")).put("is", "on").put("sec", 30)
                            "if" -> JSONObject().put("type", "if").put("from", cond).put("is", "on").put("then", JSONArray()).put("else", JSONArray())
                            "repeat" -> JSONObject().put("type", "repeat").put("times", 3).put("steps", JSONArray()); else -> JSONObject().put("type", "stop")
                        }
                        arr.put(s); adding = null; changed(); if (k != "stop") editing = arr to arr.length() - 1
                    }.padding(horizontal = 10.dp, vertical = 9.dp)) { Text(name, fontWeight = FontWeight.SemiBold); Text(desc.getValue(k), color = TextSub, fontSize = 12.sp) }
                }
            }
        })
    }
    editing?.let { (arr, i) -> arr.optJSONObject(i)?.let { s ->
        StepDialog(s, onDismiss = {
            // 새로 넣고 아무것도 정하지 않은 단계는 남기지 않는다
            if (s.optString("type") == "hotkey" && s.optString("keys").isEmpty()) { arr.remove(i); changed() }; editing = null
        }, onSave = { n -> arr.put(i, n); editing = null; changed() })
    } }
}

@Composable
private fun Steps(arr: JSONArray, path: String, depth: Int, trace: Map<String, JSONObject>, at: String?, onEdit: (JSONArray, Int) -> Unit, onAdd: (JSONArray) -> Unit, onChanged: () -> Unit) {
    for (i in 0 until arr.length()) {
        val s = arr.optJSONObject(i) ?: continue
        val here = "$path$i"; val type = s.optString("type"); val tr = trace[here]; val cur = at == here
        Row(Modifier.fillMaxWidth().padding(start = (depth * 16).dp, top = 2.dp, bottom = 2.dp).clip(RoundedCornerShape(9.dp)).background(if (cur) Accent.copy(alpha = 0.22f) else Surface1).clickable { onEdit(arr, i) }.padding(start = 10.dp),
            verticalAlignment = Alignment.CenterVertically) {
            Icon(when (type) { "delay" -> Icons.Filled.Timer; "wait" -> Icons.Filled.HourglassEmpty; "if" -> Icons.Filled.CallSplit; "repeat" -> Icons.Filled.Repeat; "stop" -> Icons.Filled.Stop; else -> Icons.Filled.Bolt }, null,
                tint = if (type in setOf("wait", "if", "repeat")) Accent else TextSub, modifier = Modifier.size(18.dp))
            Column(Modifier.weight(1f).padding(horizontal = 8.dp, vertical = 8.dp)) {
                Text(stepSummary(s), fontSize = 13.sp, maxLines = 2, overflow = TextOverflow.Ellipsis)
                if (tr != null) Text((if (tr.optBoolean("ok")) "✓ " else "✕ ") + tr.optString("text"), fontSize = 11.sp, color = if (tr.optBoolean("ok")) Good else Bad, maxLines = 2, overflow = TextOverflow.Ellipsis)
            }
            if (at == null) {
                fun swap(j: Int) { val a = arr.opt(i); arr.put(i, arr.opt(j)); arr.put(j, a); onChanged() }
                IconButton(onClick = { swap(i - 1) }, enabled = i > 0, modifier = Modifier.size(34.dp)) { Icon(Icons.Filled.KeyboardArrowUp, "위로", Modifier.size(18.dp)) }
                IconButton(onClick = { swap(i + 1) }, enabled = i < arr.length() - 1, modifier = Modifier.size(34.dp)) { Icon(Icons.Filled.KeyboardArrowDown, "아래로", Modifier.size(18.dp)) }
                IconButton(onClick = { arr.remove(i); onChanged() }, modifier = Modifier.size(34.dp)) { Icon(Icons.Filled.Close, "지우기", tint = TextSub, modifier = Modifier.size(18.dp)) }
            }
        }
        @Composable fun Branch(key: String, title: String?) {
            val sub = s.optJSONArray(key) ?: JSONArray().also { s.put(key, it) }
            if (title != null) Text(title, fontSize = 11.sp, color = TextSub, fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(start = (depth * 16 + 20).dp, top = 3.dp))
            Steps(sub, "$here.$key.", depth + 1, trace, at, onEdit, onAdd, onChanged)
            if (at == null && depth < 5) Text("+ 여기에 넣기", fontSize = 12.sp, color = Accent, modifier = Modifier.padding(start = ((depth + 1) * 16).dp).clip(RoundedCornerShape(8.dp)).clickable { onAdd(sub) }.padding(horizontal = 10.dp, vertical = 6.dp))
        }
        when (type) { "if" -> { Branch("then", "맞으면"); Branch("else", "아니면") }; "repeat", "macro" -> Branch("steps", null) }
    }
}

@Composable
private fun StepDialog(s: JSONObject, onDismiss: () -> Unit, onSave: (JSONObject) -> Unit) {
    val type = s.optString("type")
    val act = remember { ActionState(s) }
    var o by remember { mutableStateOf(JSONObject(s.toString())) }
    var err by remember { mutableStateOf<String?>(null) }
    val scope = rememberCoroutineScope(); val toast = LocalToaster.current
    fun set(k: String, v: Any?) { o = JSONObject(o.toString()).apply { if (v == null) remove(k) else put(k, v) } }
    // 비웠거나 범위를 벗어난 숫자는 조용히 다른 값이 되지 않게: 빨갛게 보이고 확인을 막는다
    val wrong = remember { mutableStateMapOf<String, Boolean>() }
    @Composable fun Num(k: String, l: String, def: Int, range: IntRange) { var t by remember { mutableStateOf(o.optInt(k, def).toString()) }
        LaunchedEffect(Unit) { if (!o.has(k)) set(k, def) }
        DisposableEffect(k) { onDispose { wrong.remove(k) } }
        OutlinedTextField(t, { t = it.filter(Char::isDigit).take(7); val n = t.toIntOrNull(); wrong[k] = n == null || n !in range; if (n != null && n in range) set(k, n) }, isError = wrong[k] == true, label = { Text(l) }, singleLine = true,
            keyboardOptions = androidx.compose.foundation.text.KeyboardOptions(keyboardType = androidx.compose.ui.text.input.KeyboardType.Number), modifier = Modifier.fillMaxWidth().padding(top = 8.dp))
        if (wrong[k] == true) androidx.compose.material3.Text("${range.first} – ${range.last}", color = Bad, fontSize = 12.sp) }
    val control = type in setOf("delay", "wait", "if", "repeat", "stop", "macro")
    AlertDialog(
        onDismissRequest = onDismiss,
        confirmButton = { Button(enabled = wrong.none { it.value }, onClick = {
            if (control) {
                val f = o.optJSONObject("from")
                if ((type == "wait" || type == "if") && f?.optString("kind")?.startsWith("app_") == true && f.optString("app").isBlank()) err = "앱 이름을 적으세요 (예: spotify.exe)"
                // 가지 안의 단계는 목록에서 고치므로 원래 배열을 그대로 넘긴다
                else onSave(o.apply { listOf("then", "else", "steps").forEach { k -> s.optJSONArray(k)?.let { put(k, it) } } })
            } else { val (a, e) = act.build(); if (a == null) err = e else onSave(a) }
        }) { Text("확인") } },
        dismissButton = { TextButton(onClick = onDismiss) { Text("취소") } },
        title = { Text(StepKinds[if (control) type else "action"] ?: "매크로") },
        text = {
            Column(Modifier.widthIn(min = 480.dp).verticalScroll(rememberScrollState())) {
                when (type) {
                    "delay" -> Num("ms", "기다릴 시간 (ms, 1000 = 1초)", 500, 0..3_600_000)
                    "stop" -> OutlinedTextField(o.optString("text"), { set("text", it) }, label = { Text("보여 줄 말 (선택)") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                    "macro" -> Text("묶음 안의 단계는 목록에서 고칩니다.", color = TextSub)
                    "wait", "if", "repeat" -> {
                        val cond = type != "repeat" || o.optJSONObject("from") != null
                        if (type == "repeat") Choice(linkedMapOf("n" to "정한 횟수만큼", "c" to "그 상태인 동안"), if (cond) "c" else "n") { if (it == "c") set("from", JSONObject().put("kind", "mic")) else set("from", null) }
                        if (cond) {
                            StateEditor(CondKinds, o.optJSONObject("from") ?: JSONObject()) { set("from", it) }
                            Text("이 상태일 때", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 12.dp, bottom = 4.dp))
                            Choice(StateWords, o.optString("is", "on")) { set("is", it) }
                        }
                        if (type == "repeat") Num("times", if (cond) "많아도 이만큼 (1~1000)" else "횟수 (1~1000)", if (cond) 1000 else 3, 1..1000)
                        if (type == "wait") {
                            Num("sec", "가장 오래 (초, 3600 까지)", 30, 1..3600)
                            Text("그때까지 안 되면", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 12.dp, bottom = 4.dp))
                            Choice(linkedMapOf("stop" to "멈추고 알려 주기", "go" to "그냥 다음 단계로"), o.optString("fail", "stop")) { set("fail", it) }
                        }
                    }
                    else -> ActionEditor(act, emptyList(), types = StepActionTypes) { a -> scope.launch { try { toast.show(PcClient.action(a).optString("message")) } catch (e: Exception) { toast.show(e.message ?: "실패", true) } } }
                }
                err?.let { Text(it, color = Bad, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp)) }
            }
        }
    )
}
private val StepActionTypes by lazy { LinkedHashMap(ActionTypes).apply { remove("page"); remove("macro") } }

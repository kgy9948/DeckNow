package com.pclink.companion.ui

import androidx.compose.foundation.background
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
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import org.json.JSONArray
import org.json.JSONObject
import java.util.Calendar

/** 상황에 따라 바뀐 까닭 (탭 아래 한 줄). 고정하면 상황이 바뀌어도 그대로 */
@Composable
fun RuleChip(hit: DeckRules.Hit, name: String, pinned: Boolean, onPin: (Boolean) -> Unit, modifier: Modifier = Modifier) {
    Row(modifier.clip(RoundedCornerShape(50)).background(Accent.copy(alpha = 0.14f)).padding(start = 12.dp), verticalAlignment = Alignment.CenterVertically) {
        Icon(Icons.Filled.AutoAwesome, null, tint = Accent, modifier = Modifier.size(15.dp)); Spacer(Modifier.width(6.dp))
        androidx.compose.material3.Text(name + " · " + if (pinned) tr("고정함") else hit.why.joinToString(" · ") { trWhy(it) }, fontSize = 12.sp, color = TextMain, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f, fill = false))
        IconButton(onClick = { onPin(!pinned) }, modifier = Modifier.size(36.dp)) { Icon(if (pinned) Icons.Filled.Lock else Icons.Filled.LockOpen, if (pinned) "고정 풀기" else "이 페이지에 고정", tint = if (pinned) Accent else TextSub, modifier = Modifier.size(16.dp)) }
    }
}

/** 상황 덱 규칙: 위에 있는 규칙이 먼저. 지금 맞는 규칙과 까닭을 바로 보여 준다 */
@Composable
fun DeckRulesDialog(d: JSONObject, onDismiss: () -> Unit) {
    val pages = d.optJSONArray("pages")?.objects() ?: emptyList()
    var on by remember { mutableStateOf(d.optBoolean("rulesOn")) }
    var rules: List<JSONObject> by remember { mutableStateOf(d.optJSONArray("rules")?.objects()?.map { JSONObject(it.toString()) } ?: emptyList()) }
    var edit by remember { mutableStateOf<Int?>(null) }
    var exe by remember { mutableStateOf("") }
    LaunchedEffect(Unit) { while (true) { try { exe = PcClient.getJson("/api/foreground").optString("exe") } catch (_: Exception) {}; delay(2000) } }
    fun save() { d.put("rulesOn", on); if (rules.isEmpty()) d.remove("rules") else d.put("rules", JSONArray(rules)) }
    fun name(id: String) = pages.firstOrNull { it.optString("id") == id }?.optString("name")
    val hit = DeckRules.pick(JSONObject().put("pages", JSONArray(pages)).put("rulesOn", true).put("rules", JSONArray(rules)), exe, Calendar.getInstance(), DeckSource.deviceName)
    AlertDialog(
        onDismissRequest = { save(); onDismiss() },
        confirmButton = { Button(onClick = { save(); onDismiss() }) { Text("확인") } },
        title = { Text("상황 덱") },
        text = {
            Column(Modifier.widthIn(min = 520.dp).verticalScroll(rememberScrollState())) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text("PC 의 앞 창, 시간, 기기에 맞는 페이지로 바뀌고, 왜 바뀌었는지 덱 위에 보여 줍니다.", color = TextSub, fontSize = 13.sp, modifier = Modifier.weight(1f))
                    Spacer(Modifier.width(10.dp)); Switch(on, { on = it })
                }
                Spacer(Modifier.height(8.dp))
                rules.forEachIndexed { i, r ->
                    val now = hit?.key == r.optString("id")
                    Row(Modifier.fillMaxWidth().padding(vertical = 3.dp).clip(RoundedCornerShape(10.dp)).background(if (now && on) Accent.copy(alpha = 0.16f) else Surface2.copy(alpha = 0.5f)).padding(start = 12.dp), verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f).padding(vertical = 8.dp)) {
                            Row { androidx.compose.material3.Text(name(r.optString("page")) ?: tr("없어진 페이지"), fontWeight = FontWeight.SemiBold, color = if (name(r.optString("page")) == null) Bad else TextMain); if (now && on) Text("  지금 맞음", color = Accent, fontSize = 12.sp) }
                            androidx.compose.material3.Text(cond(r), color = TextSub, fontSize = 12.sp)
                        }
                        IconButton(enabled = i > 0, onClick = { rules = rules.toMutableList().apply { add(i - 1, removeAt(i)) } }) { Icon(Icons.Filled.KeyboardArrowUp, "위로") }
                        IconButton(onClick = { edit = i }) { Icon(Icons.Filled.Edit, "편집") }
                        IconButton(onClick = { rules = rules.filterIndexed { j, _ -> j != i } }) { Icon(Icons.Filled.Close, "지우기", tint = TextSub) }
                    }
                }
                FilledTonalButton(onClick = { rules = rules + JSONObject().put("id", newId("r")).put("page", pages.firstOrNull()?.optString("id") ?: ""); on = true; edit = rules.size - 1 }, modifier = Modifier.padding(top = 6.dp)) { Icon(Icons.Filled.Add, null); Text(" 규칙 넣기") }
                Text("여러 규칙이 맞으면 맨 위의 것을 씁니다. 조건을 비운 규칙은 늘 맞으므로 맨 아래에 두세요.", color = TextSub, fontSize = 11.sp, modifier = Modifier.padding(top = 8.dp))
                Text(tr("지금 PC 앞 창: ") + exe.ifEmpty { "—" }, color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 4.dp))
            }
        }
    )
    edit?.let { i -> rules.getOrNull(i)?.let { r -> RuleDialog(r, pages, exe, onDismiss = { edit = null }) { n -> rules = rules.toMutableList().apply { set(i, n) }; edit = null } } }
}

/** '월·수' 처럼 이어 붙인 요일은 하나씩 옮긴다 */
internal fun trWhy(s: String) = if ('·' in s && s.all { it == '·' || it in DeckRules.DAYS }) s.split('·').joinToString("·") { tr(it) } else tr(s)

private fun cond(r: JSONObject): String {
    val l = ArrayList<String>()
    DeckRules.list(r.optJSONArray("apps")).takeIf { it.isNotEmpty() }?.let { l.add(it.joinToString(", ") { a -> a.removeSuffix(".exe") }) }
    if (r.optString("from").isNotEmpty() || r.optString("to").isNotEmpty()) l.add(r.optString("from").ifEmpty { "00:00" } + "–" + r.optString("to").ifEmpty { "24:00" })
    r.optString("days").takeIf { it.length in 1..6 }?.let { l.add(trWhy(DeckRules.dayText(it))) }
    DeckRules.list(r.optJSONArray("device")).takeIf { it.isNotEmpty() }?.let { l.add(it.joinToString(", ")) }
    return l.joinToString(" · ").ifEmpty { tr("늘") }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun RuleDialog(r: JSONObject, pages: List<JSONObject>, exe: String, onDismiss: () -> Unit, onSave: (JSONObject) -> Unit) {
    var page by remember { mutableStateOf(r.optString("page")) }
    var apps by remember { mutableStateOf(DeckRules.list(r.optJSONArray("apps")).joinToString(", ")) }
    var from by remember { mutableStateOf(r.optString("from")) }
    var to by remember { mutableStateOf(r.optString("to")) }
    var days by remember { mutableStateOf(r.optString("days").ifEmpty { "1234567" }) }
    val devs = remember { mutableStateListOf<String>().apply { addAll(DeckRules.list(r.optJSONArray("device"))) } }
    var known by remember { mutableStateOf(listOf(DeckSource.deviceName)) }
    LaunchedEffect(Unit) { try { known = (known + (PcClient.getJson("/api/deck/profiles").optJSONArray("devices")?.objects()?.map { it.optString("name") } ?: emptyList())).distinct() } catch (_: Exception) {} }
    val bad = listOf(from, to).any { it.isNotBlank() && DeckRules.minutes(it) < 0 }
    @Composable fun H(t: String) = Text(t, color = TextSub, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(top = 14.dp, bottom = 4.dp))
    AlertDialog(
        onDismissRequest = onDismiss,
        confirmButton = { Button(enabled = !bad && days.isNotEmpty(), onClick = {
            val a = apps.split(',').map { it.trim() }.filter { it.isNotEmpty() }
            onSave(JSONObject(r.toString()).apply {
                put("page", page); listOf("apps", "from", "to", "days", "device").forEach { remove(it) }
                if (a.isNotEmpty()) put("apps", JSONArray(a)); if (from.isNotBlank()) put("from", from.trim()); if (to.isNotBlank()) put("to", to.trim())
                if (days.length < 7) put("days", days); if (devs.isNotEmpty()) put("device", JSONArray(devs.toList()))
            })
        }) { Text("확인") } },
        dismissButton = { TextButton(onClick = onDismiss) { Text("취소") } },
        title = { Text("규칙") },
        text = {
            Column(Modifier.widthIn(min = 480.dp).verticalScroll(rememberScrollState())) {
                H("열 페이지"); Choice(pages.associate { it.optString("id") to it.optString("name") }, page) { page = it }
                H("PC 앞 창의 프로그램 (선택)")
                OutlinedTextField(apps, { apps = it }, singleLine = true, placeholder = { Text("예: chrome.exe, obs64.exe") }, modifier = Modifier.fillMaxWidth())
                if (exe.isNotEmpty() && !apps.contains(exe, true)) TextButton(onClick = { apps = listOf(apps.trim().trimEnd(','), exe).filter { it.isNotEmpty() }.joinToString(", ") }) { Text(tr("지금 앞 창 넣기: ") + exe) }
                H("시간 (선택)")
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedTextField(from, { from = it.take(5) }, singleLine = true, isError = from.isNotBlank() && DeckRules.minutes(from) < 0, label = { Text("부터") }, placeholder = { Text("18:00") }, modifier = Modifier.weight(1f))
                    OutlinedTextField(to, { to = it.take(5) }, singleLine = true, isError = to.isNotBlank() && DeckRules.minutes(to) < 0, label = { Text("까지") }, placeholder = { Text("23:00") }, modifier = Modifier.weight(1f))
                }
                H("요일")
                FlowRow(horizontalArrangement = Arrangement.spacedBy(5.dp)) { DeckRules.DAYS.forEachIndexed { i, c -> val n = '1' + i; FilterChip(n in days, { days = if (n in days) days.replace(n.toString(), "") else (days + n).toSortedSet().joinToString("") }, label = { Text(c.toString()) }) } }
                H("이 기기에서만 (선택)")
                FlowRow(horizontalArrangement = Arrangement.spacedBy(5.dp)) { (known + devs).distinct().forEach { n -> FilterChip(n in devs, { if (n in devs) devs.remove(n) else devs.add(n) }, label = { androidx.compose.material3.Text(n) }) } }
            }
        }
    )
}

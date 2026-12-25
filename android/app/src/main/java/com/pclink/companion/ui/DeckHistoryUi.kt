package com.pclink.companion.ui

import android.net.Uri
import android.text.format.DateUtils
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
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.ApiException
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.launch
import org.json.JSONObject

/** 편집 기록과 비교: 예전 때 또는 다른 프리셋을 고르면 지금과 다른 점이 나오고, 하나만 또는 모두 되돌린다 */
@Composable
fun DeckHistoryDialog(current: JSONObject, onDismiss: () -> Unit, onChanged: () -> Unit) {
    class Src(val title: String, val sub: String, val id: String? = null, val preset: String? = null, val deck: String? = null)
    val scope = rememberCoroutineScope(); val toast = LocalToaster.current
    var list by remember { mutableStateOf<List<Src>?>(null) }
    var presets by remember { mutableStateOf<List<Src>>(emptyList()) }
    var src by remember { mutableStateOf<Src?>(null) }
    var changes by remember { mutableStateOf<List<JSONObject>?>(null) }
    var err by remember { mutableStateOf<String?>(null) }
    fun ago(t: Long) = DateUtils.getRelativeTimeSpanString(t, System.currentTimeMillis(), DateUtils.MINUTE_IN_MILLIS).toString()
    LaunchedEffect(Unit) {
        try {
            if (DeckSource.isLocal) list = DeckHist.list("local").map { Src(ago(it.at), "", deck = it.deck) }
            else list = PcClient.getJson("/api/deck/history" + DeckSource.q()).optJSONArray("items")?.objects()?.map { Src(it.optString("text"), listOf(ago(it.optLong("at")), it.optString("by")).filter { s -> s.isNotEmpty() }.joinToString(" · "), id = it.optString("id")) } ?: emptyList()
            presets = PcClient.getJson("/api/deck/profiles").optJSONArray("profiles")?.objects()?.filter { DeckSource.isLocal || it.optString("name") != DeckSource.profileName }?.map { Src(it.optString("label"), "${it.optInt("pages")}페이지 · 버튼 ${it.optInt("buttons")}개", preset = it.optString("name")) } ?: emptyList()
        } catch (e: Exception) { list = list ?: emptyList(); err = if (e is ApiException && e.code == 404) NEED_PC else e.message }
    }
    suspend fun presetDeck(n: String) = PcClient.getJson("/api/deck?profile=" + Uri.encode(n))
    /** 비교할 예전 덱 (이 기기에만 저장한 덱일 때만 내용이 필요함) */
    suspend fun oldDeck(s: Src): JSONObject = s.deck?.let { JSONObject(it) } ?: presetDeck(s.preset!!)
    suspend fun compare(s: Src) {
        changes = null; err = null
        try {
            changes = (when {
                DeckSource.isLocal -> PcClient.post("/api/deck/compare", JSONObject().put("a", oldDeck(s)).put("b", current))
                s.id != null -> PcClient.getJson("/api/deck/history/${s.id}" + DeckSource.q())
                else -> PcClient.getJson("/api/deck/compare" + DeckSource.q() + "&with=" + Uri.encode(s.preset))
            }).optJSONArray("changes")?.objects() ?: emptyList()
        } catch (e: Exception) { err = if (e is ApiException && e.code == 404) NEED_PC else e.message }
    }
    fun back(s: Src, key: String?) = scope.launch {
        try {
            if (DeckSource.isLocal) {
                val old = oldDeck(s)
                val n = if (key == null) JSONObject(DeckHist.keepStates(old.toString(), current.toString())) else PcClient.post("/api/deck/compare", JSONObject().put("a", old).put("b", current).put("take", key)).getJSONObject("deck")
                DeckSource.saveDeck(n)
            } else PcClient.post("/api/deck/restore" + DeckSource.q() + (if (s.id != null) "&id=${s.id}" else "&from=" + Uri.encode(s.preset)) + if (key != null) "&key=" + Uri.encode(key) else "")
            toast.show(if (key == null) "모두 되돌렸습니다" else "그것만 되돌렸습니다"); onChanged(); onDismiss()
        } catch (e: Exception) { toast.show(e.message ?: "실패", true) }
    }
    @Composable fun Line(s: Src) = Column(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).clickable { src = s; scope.launch { compare(s) } }.padding(horizontal = 10.dp, vertical = 9.dp)) {
        Text(s.title, fontSize = 14.sp); if (s.sub.isNotEmpty()) Text(s.sub, fontSize = 12.sp, color = TextSub)
    }
    AlertDialog(
        onDismissRequest = onDismiss,
        confirmButton = { TextButton(onClick = onDismiss) { Text("닫기") } },
        dismissButton = { val s = src; if (s != null) Row { TextButton(onClick = { src = null; changes = null; err = null }) { Text("목록으로") }; TextButton(enabled = !changes.isNullOrEmpty(), onClick = { back(s, null) }) { Text(if (s.preset != null) "모두 이 프리셋처럼" else "모두 그때로") } } },
        title = { Text(if (src == null) "편집 기록 · 비교" else src!!.title) },
        text = {
            Column(Modifier.widthIn(min = 520.dp).verticalScroll(rememberScrollState())) {
                val s = src
                err?.let { Text(it, color = Warn, fontSize = 13.sp) }
                if (s == null) {
                    if (list == null) Text("불러오는 중…", color = TextSub)
                    if (list?.isEmpty() == true && err == null) Text("아직 고친 적이 없습니다. 덱을 고칠 때마다 바로 앞 모습이 여기에 남습니다.", color = TextSub, fontSize = 13.sp)
                    list?.forEach { Line(it) }
                    if (presets.isNotEmpty()) { Text("다른 프리셋과 비교", color = TextSub, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(top = 14.dp, bottom = 2.dp)); presets.forEach { Line(it) } }
                } else {
                    Text(if (s.preset != null) "이 프리셋에서 지금 덱까지 다른 점" else "그 편집 바로 앞에서 지금까지 바뀐 점", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(bottom = 6.dp))
                    if (changes == null && err == null) Text("비교하는 중…", color = TextSub)
                    if (changes?.isEmpty() == true) Text("지금 덱과 같습니다", color = TextSub)
                    changes?.forEach { c ->
                        val (ic, col) = when (c.optString("what")) { "added", "page_added" -> Icons.Filled.Add to Good; "removed", "page_removed" -> Icons.Filled.Remove to Bad; "moved" -> Icons.Filled.SwapVert to Accent; else -> Icons.Filled.Edit to Accent }
                        Row(Modifier.fillMaxWidth().padding(vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                            Box(Modifier.size(26.dp).background(col.copy(alpha = 0.18f), RoundedCornerShape(8.dp)), contentAlignment = Alignment.Center) { Icon(ic, null, tint = col, modifier = Modifier.size(16.dp)) }
                            Column(Modifier.weight(1f).padding(horizontal = 10.dp)) {
                                Text(c.optString("label"), fontSize = 14.sp, maxLines = 1)
                                val page = c.optString("page"); val d = c.optString("detail")
                                Text(listOf(page.takeIf { it != c.optString("label") }.orEmpty(), d.split(", ").joinToString(", ") { tr(it) }).filter { it.isNotEmpty() }.joinToString(" · "), fontSize = 12.sp, color = TextSub)
                            }
                            TextButton(onClick = { back(s, c.optString("key")) }) { Text("이것만 되돌리기", fontSize = 12.sp) }
                        }
                    }
                }
            }
        }
    )
}

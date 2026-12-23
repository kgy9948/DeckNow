package com.pclink.companion.ui

import android.content.Context
import android.content.Intent
import android.net.Uri
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import org.json.JSONObject

/** PC 의 Now 앱 목록 (GET /api/now) — 'Now 앱' 탭과 덱 편집기가 같이 쓴다. 앱 · 동작 · 칸은 모두 PC 가 알려 준다 */
object NowCatalog {
    var apps by mutableStateOf<List<JSONObject>?>(null); private set
    var error by mutableStateOf<String?>(null); private set
    private var hostId: String? = null

    suspend fun refresh() {
        val id = PcClient.host?.id
        if (id != hostId) { apps = null; hostId = id }
        try {
            val list = PcClient.getJson("/api/now").optJSONArray("apps")?.objects() ?: emptyList()
            // 앱이 스스로 알려 준 동작(decknow.json)의 영어
            list.forEach { a -> a.optJSONObject("en")?.let { m -> m.keys().forEach { k -> I18n.add(k, m.optString(k)) } } }
            apps = list; error = null
        }
        catch (e: Exception) { error = e.message ?: "실패" }
    }
    fun ops(app: JSONObject?): List<JSONObject> = app?.optJSONArray("ops")?.objects() ?: emptyList()
    fun params(op: JSONObject?): List<JSONObject> = op?.optJSONArray("params")?.objects() ?: emptyList()
    fun find(app: String): JSONObject? = apps?.firstOrNull { it.optString("id") == app }
    fun opLabel(app: String, op: String): String = ops(find(app)).firstOrNull { it.optString("id") == op }?.optString("label") ?: if (op == "open") "열기" else op
}

/** 이 기기에 설치하는 Now 앱: 이름 · 패키지(앞에서부터 찾음) · 사이트. 패키지는 AndroidManifest 의 queries 에도 있어야 보인다 */
private data class LocalNow(val name: String, val desc: String, val color: String, val packages: List<String>, val site: String = name)
private val LocalApps = listOf(
    LocalNow("RealCam", "전문가용 카메라", "#F2601A", listOf("dev.procam")),
    LocalNow("PlayNow", "PC 게임 스트리밍", "#E84A9A", listOf("com.namulabs.playnow", "com.namulabs.playnow.compact", "com.namulabs.playnow.alltimes", "com.namulabs.playnow.root")),
    LocalNow("ShareNow", "기기끼리 파일 보내기", "#2F7FEA", listOf("com.namulabs.sharenow")),
    LocalNow("RemoteNow", "원격 데스크톱", "#2E8BFF", listOf("com.namu.remotenow")),
    LocalNow("AlarmNow", "알람 · 타이머", "#F2A505", listOf("com.namulabs.alarmnow")),
    LocalNow("ClaNotiNow", "Claude Code 알림", "#2FA866", listOf("com.namulabs.clanotinow")),
    LocalNow("TaskNow", "작업 · 배터리 관리", "#0FB5D0", listOf("com.namulabs.tasknow")),
    LocalNow("ZipNow", "압축 · 풀기", "#EA4577", listOf("com.namulabs.zipnow")),
    LocalNow("StackNow", "낙하 블록 퍼즐", "#C27A2C", listOf("com.namulabs.stacknow")),
    LocalNow("ServerNow", "파일 서버", "#4D5F94", listOf("com.namulabs.servernow")),
    LocalNow("ClientNow", "파일 전송 (SFTP · FTP · WebDAV)", "#1F95E8", listOf("com.namulabs.clientnow"), "ServerNow"),
    LocalNow("LauncherNow", "Now 앱 설치 · 업데이트", "#7A66F2", listOf("com.namulabs.launchernow")),
)

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun NowAppsScreen() {
    val ctx = LocalContext.current
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    var ask by remember { mutableStateOf<Pair<JSONObject, JSONObject>?>(null) }       // 칸을 채우거나 확인할 동작
    var result by remember { mutableStateOf<Pair<String, String>?>(null) }            // 결과 글
    var busy by remember { mutableStateOf<String?>(null) }

    LaunchedEffect(Unit) { while (true) { NowCatalog.refresh(); delay(5000) } }

    fun run(app: JSONObject, op: JSONObject, values: Map<String, String> = emptyMap()) = scope.launch {
        val title = app.optString("name") + " · " + op.optString("label")
        busy = app.optString("id") + "/" + op.optString("id")
        try {
            val body = JSONObject().put("app", app.optString("id")).put("op", op.optString("id"))
            values.forEach { (k, v) -> if (v.isNotBlank()) body.put(k, v.trim()) }
            var j = PcClient.post("/api/now/run", body)
            if (!j.optBoolean("done")) toast.show(if (op.optBoolean("admin")) "PC 화면에서 관리자 권한을 허용하세요" else "실행 중…")
            while (!j.optBoolean("done")) { delay(1000); j = PcClient.getJson("/api/now/job/" + j.optString("id")) }
            val out = j.optString("output").trim()
            when {
                !j.optBoolean("ok") -> if (out.length > 80) result = title to out else toast.show(out.ifEmpty { "실패" }, true)
                op.optBoolean("show") || out.length > 80 || '\n' in out -> result = title to out.ifEmpty { "결과가 없습니다" }
                else -> toast.show(out.ifEmpty { "완료" })
            }
            NowCatalog.refresh()
        } catch (e: Exception) { toast.show(e.message ?: "실패", true) } finally { busy = null }
    }
    fun tap(app: JSONObject, op: JSONObject) { if (NowCatalog.params(op).isNotEmpty() || op.optBoolean("confirm")) ask = app to op else run(app, op) }
    fun site(url: String) { try { ctx.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } catch (_: Exception) { toast.show("브라우저를 열지 못했습니다", true) } }

    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(24.dp), verticalArrangement = Arrangement.spacedBy(14.dp)) {
        PageTitle("Now 앱", "PC 의 Now 앱을 열고 바로 조작합니다. 덱 버튼에는 동작 종류 'Now 앱' 으로 넣습니다.") {
            OutlinedButton(onClick = {
                scope.launch {
                    try {
                        val n = DeckSource.addNowPage()
                        toast.show(if (n > 0) "덱에 'Now 앱' 페이지: 버튼 ${n}개를 넣었습니다" else "이미 모두 들어 있습니다")
                    } catch (e: Exception) { toast.show(e.message ?: "실패", true) }
                }
            }) { Text("덱에 넣기") }
            IconButton(onClick = { scope.launch { NowCatalog.refresh() } }) { Icon(Icons.Filled.Refresh, "새로고침") }
        }
        val apps = NowCatalog.apps
        if (apps == null) SectionCard { Text(if (NowCatalog.error != null) "목록을 불러오지 못했습니다 (PC 의 DeckNow 1.5.0 이상 필요): ${NowCatalog.error}" else "PC 의 Now 앱을 찾는 중…", color = TextSub) }
        apps?.filter { it.optBoolean("installed") }?.forEach { app ->
            val id = app.optString("id")
            SectionCard {
                NowHead(app.optString("name"), app.optString("desc"), app.optString("color"), DeckIcons[app.optString("icon")] ?: Icons.Filled.Apps,
                    listOfNotNull(app.str("version"), if (app.optBoolean("running")) "실행 중" else null))
                Spacer(Modifier.height(10.dp))
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    // 창 동작(live)은 앱이 켜져 있을 때만 보여 줌. 덱 편집기에서는 늘 고를 수 있음
                    NowCatalog.ops(app).filter { !it.optBoolean("live") || app.optBoolean("running") }.forEach { op ->
                        val working = busy == id + "/" + op.optString("id")
                        AssistChip(onClick = { tap(app, op) }, enabled = busy == null, label = { Text(op.optString("label")) }, leadingIcon = {
                            if (working) CircularProgressIndicator(Modifier.size(16.dp), strokeWidth = 2.dp)
                            else Icon(DeckIcons[op.optString("icon")] ?: Icons.Filled.Bolt, null, Modifier.size(18.dp))
                        })
                    }
                }
            }
        }
        apps?.filter { !it.optBoolean("installed") }?.takeIf { it.isNotEmpty() }?.let { none ->
            SectionCard("PC 에 설치 안 된 Now 앱") {
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    none.forEach { a -> AssistChip(onClick = { site(a.optString("site")) }, label = { Text(a.optString("name")) }, leadingIcon = { Icon(Icons.Filled.OpenInNew, null, Modifier.size(16.dp)) }) }
                }
            }
        }
        SectionCard("이 기기의 Now 앱") {
            var tick by remember { mutableIntStateOf(0) }
            LaunchedEffect(Unit) { while (true) { delay(5000); tick++ } }
            val found = remember(tick) { LocalApps.map { it to it.packages.firstOrNull { p -> ctx.hasPackage(p) } } }
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                found.forEach { (a, pkg) ->
                    AssistChip(onClick = {
                        val i = pkg?.let { ctx.packageManager.getLaunchIntentForPackage(it) }
                        if (i != null) ctx.startActivity(i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) else site("https://kgy9948.github.io/${a.site}/")
                    }, label = { Text(a.name) }, leadingIcon = {
                        if (pkg != null) Box(Modifier.size(12.dp).background(parseColor(a.color), RoundedCornerShape(4.dp))) else Icon(Icons.Filled.Download, null, Modifier.size(16.dp), tint = TextSub)
                    })
                }
            }
            Text("색이 있는 앱은 설치되어 있어 바로 열립니다. 나머지는 받는 곳을 엽니다.", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
        }
    }

    ask?.let { (app, op) ->
        val ps = NowCatalog.params(op)
        val values = remember(app, op) { mutableStateMapOf<String, String>() }
        AlertDialog(
            onDismissRequest = { ask = null },
            title = { Text(app.optString("name") + " · " + op.optString("label")) },
            text = {
                Column(Modifier.verticalScroll(rememberScrollState())) {
                    if (ps.isEmpty()) Text("PC 에서 지금 실행할까요?")
                    NowFields(ps, values)
                }
            },
            confirmButton = { Button(enabled = ps.all { it.optBoolean("optional") || !values[it.optString("key")].isNullOrBlank() }, onClick = { ask = null; run(app, op, values.toMap()) }) { Text("실행") } },
            dismissButton = { TextButton(onClick = { ask = null }) { Text("취소") } }
        )
    }
    result?.let { (title, text) ->
        AlertDialog(
            onDismissRequest = { result = null },
            title = { Text(title) },
            text = { SelectionContainer { Text(text, fontFamily = FontFamily.Monospace, fontSize = 12.sp, modifier = Modifier.heightIn(max = 420.dp).verticalScroll(rememberScrollState())) } },
            confirmButton = { TextButton(onClick = { result = null }) { Text("닫기") } }
        )
    }
}

private fun Context.hasPackage(p: String) = try { packageManager.getPackageInfo(p, 0); true } catch (_: Exception) { false }

@Composable
private fun NowHead(name: String, desc: String, color: String, icon: androidx.compose.ui.graphics.vector.ImageVector, notes: List<String>) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(38.dp).background(parseColor(color), RoundedCornerShape(10.dp)), contentAlignment = Alignment.Center) { Icon(icon, null, tint = Color.White, modifier = Modifier.size(22.dp)) }
        Column(Modifier.weight(1f).padding(start = 12.dp)) {
            Text(name, color = TextMain, fontWeight = FontWeight.SemiBold, fontSize = 16.sp)
            Text(desc, color = TextSub, fontSize = 12.sp)
        }
        Column(horizontalAlignment = Alignment.End) { notes.forEach { Text(it, color = TextSub, fontSize = 12.sp) } }
    }
}

@Composable
private fun NowFields(ps: List<JSONObject>, values: MutableMap<String, String>) = ps.forEach { p ->
    val k = p.optString("key")
    OutlinedTextField(values[k] ?: "", { values[k] = it }, label = { Text(p.optString("label")) }, placeholder = { Text(p.optString("hint")) }, singleLine = true, modifier = Modifier.fillMaxWidth().padding(bottom = 6.dp))
}

/** 덱 편집: 앱 → 동작 → 칸 */
@Composable
fun NowActionFields(st: ActionState) {
    LaunchedEffect(Unit) { NowCatalog.refresh() }
    val apps = NowCatalog.apps
    if (apps == null) { Text(if (NowCatalog.error != null) "PC 의 Now 앱 목록을 못 불러왔습니다 (PC 의 DeckNow 1.5.0 이상 필요)" else "PC 의 Now 앱을 찾는 중…", color = TextSub, fontSize = 12.sp); return }
    val app = st.fields["app"].orEmpty()
    // 설치된 앱만 (이미 고른 앱은 설치되어 있지 않아도 보임)
    val shown = apps.filter { it.optBoolean("installed") || it.optString("id") == app }
    if (shown.isEmpty()) { Text("PC 에 설치된 Now 앱이 없습니다", color = TextSub, fontSize = 12.sp); return }
    Choice(shown.associate { it.optString("id") to it.optString("name") }, app) { if (it != app) { st.fields["app"] = it; st.fields["op"] = "open" } }
    val cur = NowCatalog.find(app) ?: return
    Spacer(Modifier.height(8.dp))
    val ops = NowCatalog.ops(cur)
    val op = st.fields["op"]?.ifEmpty { null } ?: "open"
    Choice(ops.associate { it.optString("id") to it.optString("label") }, op) { st.fields["op"] = it }
    val o = ops.firstOrNull { it.optString("id") == op }
    Spacer(Modifier.height(6.dp))
    NowFields(NowCatalog.params(o), st.fields)
    if (o?.optBoolean("admin") == true) Text("관리자 권한이 필요합니다. 누르면 PC 에 확인 창이 뜹니다.", color = Warn, fontSize = 11.sp)
}

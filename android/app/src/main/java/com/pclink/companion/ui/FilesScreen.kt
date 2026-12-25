package com.pclink.companion.ui

import android.content.ClipData
import android.content.ClipboardManager
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import android.provider.OpenableColumns
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.ApiException
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.Request
import okhttp3.RequestBody
import okio.BufferedSink
import org.json.JSONObject
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/** 다른 앱의 '공유 → TapDeck' 로 받은 파일 (파일 탭이 PC 로 올린다) */
object FileShare {
    val pending = mutableStateListOf<Uri>()
    /** 열 탭 (공유·바로가기로 다시 들어올 때) */
    var openTab by mutableStateOf<String?>(null)

    /** 공유 인텐트면 파일을 담고 true */
    fun take(i: Intent?): Boolean {
        if (i == null) return false
        val uris = when (i.action) {
            Intent.ACTION_SEND -> listOfNotNull(
                if (Build.VERSION.SDK_INT >= 33) i.getParcelableExtra(Intent.EXTRA_STREAM, Uri::class.java)
                else @Suppress("DEPRECATION") i.getParcelableExtra(Intent.EXTRA_STREAM))
            Intent.ACTION_SEND_MULTIPLE ->
                (if (Build.VERSION.SDK_INT >= 33) i.getParcelableArrayListExtra(Intent.EXTRA_STREAM, Uri::class.java)
                 else @Suppress("DEPRECATION") i.getParcelableArrayListExtra(Intent.EXTRA_STREAM)) ?: emptyList()
            else -> return false
        }
        // 글만 공유한 경우: PC 클립보드로
        if (uris.isEmpty()) {
            val text = i.getStringExtra(Intent.EXTRA_TEXT) ?: return false
            sharedText = text
            return true
        }
        pending.addAll(uris)
        i.action = null   // 화면을 돌려도 다시 올리지 않게
        return true
    }
    var sharedText by mutableStateOf<String?>(null)
}

/** 보내는/받는 중인 파일 하나 */
private class Job(val name: String, val up: Boolean, val total: Long) {
    var done by mutableLongStateOf(0L)
    var state by mutableStateOf("대기")   // 대기 · 진행 · 완료 · 실패
    var error by mutableStateOf<String?>(null)
    var saved: Uri? = null
    val started = System.currentTimeMillis()
}

private fun Context.displayName(u: Uri): Pair<String, Long> {
    var name = u.lastPathSegment?.substringAfterLast('/') ?: "file"
    var size = -1L
    try {
        contentResolver.query(u, arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE), null, null, null)?.use { c ->
            if (c.moveToFirst()) {
                c.getString(0)?.let { name = it }
                if (!c.isNull(1)) size = c.getLong(1)
            }
        }
    } catch (_: Exception) {}
    return name to size
}

/** 태블릿 → PC (받은 파일 폴더). 큰 파일도 메모리에 올리지 않고 흘려 보낸다 */
private suspend fun upload(ctx: Context, u: Uri, job: Job) = withContext(Dispatchers.IO) {
    job.state = "진행"
    val body = object : RequestBody() {
        override fun contentType() = "application/octet-stream".toMediaType()
        override fun contentLength() = job.total
        override fun writeTo(sink: BufferedSink) {
            ctx.contentResolver.openInputStream(u)?.use { ins ->
                val buf = ByteArray(256 * 1024)
                while (true) {
                    val n = ins.read(buf); if (n < 0) break
                    sink.write(buf, 0, n); job.done += n
                }
            } ?: throw java.io.IOException("파일을 열 수 없습니다")
        }
    }
    val req = Request.Builder().url(PcClient.url("/api/files/upload?name=${Uri.encode(job.name)}&folder=inbox")).post(body).build()
    PcClient.http.newCall(req).execute().use { r ->
        if (!r.isSuccessful) throw ApiException(r.code, try { JSONObject(r.body?.string() ?: "").optString("error") } catch (_: Exception) { "HTTP ${r.code}" })
    }
    job.state = "완료"
}

/** PC → 태블릿: 다운로드/DeckNow 폴더에 저장 */
private suspend fun download(ctx: Context, name: String, job: Job) = withContext(Dispatchers.IO) {
    job.state = "진행"
    val req = Request.Builder().url(PcClient.url("/api/files/get?box=outbox&name=${Uri.encode(name)}")).build()
    PcClient.http.newCall(req).execute().use { r ->
        if (!r.isSuccessful) throw ApiException(r.code, "HTTP ${r.code}")
        val ins = r.body?.byteStream() ?: throw java.io.IOException("빈 응답")
        val mime = android.webkit.MimeTypeMap.getSingleton().getMimeTypeFromExtension(name.substringAfterLast('.', "").lowercase()) ?: "application/octet-stream"
        val out: java.io.OutputStream
        if (Build.VERSION.SDK_INT >= 29) {
            val cv = ContentValues().apply {
                put(MediaStore.Downloads.DISPLAY_NAME, name)
                put(MediaStore.Downloads.MIME_TYPE, mime)
                put(MediaStore.Downloads.RELATIVE_PATH, Environment.DIRECTORY_DOWNLOADS + "/" + saveFolder(ctx))
                put(MediaStore.Downloads.IS_PENDING, 1)
            }
            val uri = ctx.contentResolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, cv) ?: throw java.io.IOException("저장할 곳을 만들지 못했습니다")
            job.saved = uri
            out = ctx.contentResolver.openOutputStream(uri) ?: throw java.io.IOException("저장할 곳을 열지 못했습니다")
        } else {
            val dir = File(ctx.getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS), saveFolder(ctx)).apply { mkdirs() }
            out = File(dir, name).outputStream()
        }
        try {
            out.use { o ->
                val buf = ByteArray(256 * 1024)
                while (true) { val n = ins.read(buf); if (n < 0) break; o.write(buf, 0, n); job.done += n }
            }
        } catch (e: Exception) {
            // 받다 끊긴 반쪽 파일은 남기지 않는다
            job.saved?.let { try { ctx.contentResolver.delete(it, null, null) } catch (_: Exception) {} }; job.saved = null
            throw e
        }
        if (Build.VERSION.SDK_INT >= 29) job.saved?.let { ctx.contentResolver.update(it, ContentValues().apply { put(MediaStore.Downloads.IS_PENDING, 0) }, null, null) }
    }
    job.state = "완료"
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun FilesScreen() {
    val ctx = LocalContext.current
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    val jobs = remember { mutableStateListOf<Job>() }
    var outbox by remember { mutableStateOf<List<JSONObject>>(emptyList()) }
    var inbox by remember { mutableStateOf<List<JSONObject>>(emptyList()) }
    var paths by remember { mutableStateOf("" to "") }
    var reload by remember { mutableIntStateOf(0) }
    var confirmDel by remember { mutableStateOf<Pair<String, String>?>(null) }

    suspend fun refresh() {
        try {
            val o = PcClient.getJson("/api/files?box=outbox"); outbox = o.optJSONArray("items")?.objects() ?: emptyList()
            val i = PcClient.getJson("/api/files?box=inbox"); inbox = i.optJSONArray("items")?.objects() ?: emptyList()
            paths = o.optString("inbox") to o.optString("outbox")
        } catch (_: Exception) {}
    }
    LaunchedEffect(reload) { while (true) { refresh(); delay(ResLimit.poll(4000)) } }

    fun send(uris: List<Uri>) {
        if (uris.isEmpty()) return
        scope.launch {
            var ok = 0
            for (u in uris) {
                val (name, size) = ctx.displayName(u)
                val j = Job(name, true, size); jobs.add(0, j)
                try { upload(ctx, u, j); ok++ } catch (e: Exception) { j.state = "실패"; j.error = e.message }
            }
            toast.show("PC 로 보냄: ${uris.size}개 중 ${ok}개", ok < uris.size)
            if (ok > 0) refresh()
        }
    }
    fun receive(names: List<String>) {
        scope.launch {
            var ok = 0
            for (n in names) {
                val size = outbox.firstOrNull { it.optString("name") == n }?.optLong("size") ?: -1
                val j = Job(n, false, size); jobs.add(0, j)
                try { download(ctx, n, j); ok++ } catch (e: Exception) { j.state = "실패"; j.error = e.message }
            }
            toast.show(if (ok == names.size) "다운로드/TapDeck 폴더에 저장했습니다 (${ok}개)" else "받기: ${names.size}개 중 ${ok}개 성공", ok < names.size)
        }
    }

    // 공유로 들어온 파일·글
    LaunchedEffect(FileShare.pending.size) {
        if (FileShare.pending.isNotEmpty()) { val l = FileShare.pending.toList(); FileShare.pending.clear(); send(l) }
    }
    LaunchedEffect(FileShare.sharedText) {
        FileShare.sharedText?.let { t ->
            FileShare.sharedText = null
            try { PcClient.post("/api/clipboard", JSONObject().put("type", "text").put("text", t)); toast.show("공유한 글을 PC 클립보드에 넣었습니다") }
            catch (e: Exception) { toast.show("클립보드: ${e.message}", true) }
        }
    }

    val picker = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { send(it) }

    Column(Modifier.fillMaxSize().padding(24.dp)) {
        PageTitle("파일", "이 기기 ↔ PC 파일 주고받기 · 다른 앱에서 '공유 → TapDeck' 로도 보낼 수 있습니다") {
            IconButton(onClick = { reload++ }) { Icon(Icons.Filled.Refresh, "새로 고침") }
        }
        // 칸들: 보내기 · 받기 · 클립보드·기록 (태블릿은 나란히, 폰 세로는 위 탭으로 하나씩)
        val sendPane: @Composable (Modifier) -> Unit = { m ->
            // ── 태블릿 → PC ──
            Column(m) {
                SectionCard("이 기기 → PC") {
                    Text("PC 의 받은 파일 폴더에 저장됩니다." + if (paths.first.isNotEmpty()) "\n${paths.first}" else "", fontSize = 12.sp, color = TextSub)
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.padding(top = 8.dp)) {
                        Button(onClick = { picker.launch(arrayOf("*/*")) }) { Icon(Icons.Filled.Upload, null); Spacer(Modifier.width(6.dp)); Text("파일 골라 보내기") }
                        OutlinedButton(onClick = { scope.launch { try { PcClient.post("/api/files/open?box=inbox") } catch (e: Exception) { toast.show(e.message ?: "", true) } } }) { Text("PC 에서 폴더 열기") }
                    }
                }
                Spacer(Modifier.height(10.dp))
                FileList("PC 가 받은 파일 (${inbox.size})", inbox, Modifier.weight(1f), emptyText = "아직 받은 파일이 없습니다.") { f ->
                    IconButton(onClick = { confirmDel = "inbox" to f.optString("name") }) { Icon(Icons.Filled.Delete, "지우기", tint = Bad) }
                }
            }
        }
        val recvPane: @Composable (Modifier) -> Unit = { m ->
            // ── PC → 태블릿 ──
            Column(m) {
                SectionCard("PC → 이 기기") {
                    Text("PC 의 보낼 파일 폴더에 넣거나, 탐색기에서 파일 오른쪽 클릭 → 보내기 → 'TapDeck (폰·태블릿으로)'. 받은 파일은 이 기기의 다운로드/TapDeck 폴더에 저장됩니다.", fontSize = 12.sp, color = TextSub)
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.padding(top = 8.dp)) {
                        Button(enabled = outbox.isNotEmpty(), onClick = { receive(outbox.map { it.optString("name") }) }) { Icon(Icons.Filled.Download, null); Spacer(Modifier.width(6.dp)); Text("모두 받기") }
                        OutlinedButton(onClick = { scope.launch { try { PcClient.post("/api/files/open?box=outbox") } catch (e: Exception) { toast.show(e.message ?: "", true) } } }) { Text("PC 에서 폴더 열기") }
                        TextButton(onClick = { scope.launch { try { PcClient.post("/api/files/sendto"); toast.show("PC 탐색기 '보내기' 메뉴에 TapDeck 을 넣었습니다") } catch (e: Exception) { toast.show(e.message ?: "", true) } } }) { Text("'보내기' 메뉴 추가") }
                    }
                }
                Spacer(Modifier.height(10.dp))
                FileList("PC 에서 보낼 파일 (${outbox.size})", outbox, Modifier.weight(1f), emptyText = "보낼 파일이 없습니다.") { f ->
                    IconButton(onClick = { receive(listOf(f.optString("name"))) }) { Icon(Icons.Filled.Download, "받기", tint = Accent) }
                    IconButton(onClick = { confirmDel = "outbox" to f.optString("name") }) { Icon(Icons.Filled.Delete, "지우기", tint = Bad) }
                }
            }
        }
        val sidePane: @Composable (Modifier) -> Unit = { m ->
            // ── 진행 · 클립보드 ──
            Column(m.verticalScroll(rememberScrollState())) {
                ClipboardCard()
                Spacer(Modifier.height(10.dp))
                SectionCard("전송 기록", trailing = { if (jobs.any { it.state != "진행" }) TextButton(onClick = { jobs.removeAll { it.state != "진행" } }) { Text("비우기") } }) {
                    if (jobs.isEmpty()) Text("없음", color = TextSub, fontSize = 12.sp)
                    jobs.take(30).forEach { j -> JobRow(j, ctx) }
                }
            }
        }
        if (isNarrow()) {
            var pane by rememberSaveable { mutableIntStateOf(0) }
            val labels = listOf("보내기", "받기 (${outbox.size})", "클립보드")
            SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth().padding(bottom = 10.dp)) {
                labels.forEachIndexed { i, l -> SegmentedButton(pane == i, { pane = i }, SegmentedButtonDefaults.itemShape(i, labels.size)) { Text(l, maxLines = 1, fontSize = 13.sp) } }
            }
            val pm = Modifier.weight(1f).fillMaxWidth()
            when (pane) { 0 -> sendPane(pm); 1 -> recvPane(pm); else -> sidePane(pm) }
        } else Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(14.dp)) {
            sendPane(Modifier.weight(1f).fillMaxHeight()); recvPane(Modifier.weight(1f).fillMaxHeight()); sidePane(Modifier.width(300.dp).fillMaxHeight())
        }
    }

    confirmDel?.let { (box, name) ->
        AlertDialog(onDismissRequest = { confirmDel = null },
            title = { Text("파일 지우기") },
            text = { Text("PC 의 ${if (box == "inbox") "받은 파일" else "보낼 파일"} 폴더에서 '$name' 을 지울까요? 되돌릴 수 없습니다.") },
            confirmButton = { Button(onClick = { confirmDel = null; scope.launch { try { PcClient.post("/api/files/delete?box=$box&name=${Uri.encode(name)}"); refresh() } catch (e: Exception) { toast.show("지우기: ${e.message}", true) } } }) { Text("지우기") } },
            dismissButton = { TextButton(onClick = { confirmDel = null }) { Text("취소") } })
    }
}

@Composable
private fun FileList(title: String, items: List<JSONObject>, modifier: Modifier, emptyText: String, actions: @Composable RowScope.(JSONObject) -> Unit) {
    val fmt = remember { SimpleDateFormat("M/d HH:mm", Locale.getDefault()) }
    SectionCard(title, modifier = modifier) {
        if (items.isEmpty()) Text(emptyText, color = TextSub, fontSize = 12.sp)
        LazyColumn {
            items(items, key = { it.optString("name") }) { f ->
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth().padding(vertical = 2.dp)) {
                    Icon(iconFor(f.optString("name")), null, tint = TextSub, modifier = Modifier.size(22.dp))
                    Column(Modifier.weight(1f).padding(start = 8.dp)) {
                        Text(f.optString("name"), maxLines = 1, overflow = TextOverflow.Ellipsis, fontSize = 14.sp)
                        Text("${fmtBytes(f.optLong("size").toDouble())} · ${fmt.format(Date(f.optLong("modified")))}", fontSize = 11.sp, color = TextSub)
                    }
                    actions(f)
                }
            }
        }
    }
}

private fun iconFor(name: String) = when (name.substringAfterLast('.', "").lowercase()) {
    "jpg", "jpeg", "png", "gif", "webp", "bmp", "heic" -> Icons.Filled.Image
    "mp4", "mkv", "mov", "webm", "avi" -> Icons.Filled.Movie
    "mp3", "wav", "ogg", "flac", "m4a", "aac" -> Icons.Filled.AudioFile
    "zip", "7z", "rar" -> Icons.Filled.FolderZip
    "pdf", "txt", "doc", "docx", "hwp", "xlsx", "pptx" -> Icons.Filled.Description
    "apk" -> Icons.Filled.Android
    else -> Icons.Filled.InsertDriveFile
}

@Composable
private fun JobRow(j: Job, ctx: Context) {
    Column(Modifier.fillMaxWidth().padding(vertical = 4.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(if (j.up) Icons.Filled.Upload else Icons.Filled.Download, null, tint = when (j.state) { "완료" -> Good; "실패" -> Bad; else -> Accent }, modifier = Modifier.size(18.dp))
            Text(j.name, maxLines = 1, overflow = TextOverflow.Ellipsis, fontSize = 13.sp, modifier = Modifier.weight(1f).padding(start = 6.dp))
            if (j.state == "완료" && j.saved != null) TextButton(onClick = {
                try { ctx.startActivity(Intent(Intent.ACTION_VIEW).setDataAndType(j.saved, ctx.contentResolver.getType(j.saved!!)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)) } catch (_: Exception) {}
            }, contentPadding = PaddingValues(horizontal = 6.dp)) { Text("열기", fontSize = 12.sp) }
        }
        val frac = if (j.total > 0) (j.done.toFloat() / j.total).coerceIn(0f, 1f) else if (j.state == "완료") 1f else 0f
        if (j.state == "진행") LinearProgressIndicator(progress = { frac }, modifier = Modifier.fillMaxWidth().padding(top = 3.dp).height(4.dp), color = Accent, trackColor = Surface2)
        val secs = ((System.currentTimeMillis() - j.started) / 1000.0).coerceAtLeast(0.1)
        Text(when (j.state) {
            "진행" -> "${fmtBytes(j.done.toDouble())}${if (j.total > 0) " / " + fmtBytes(j.total.toDouble()) else ""} · ${fmtRate(j.done * 8 / secs)}"
            "실패" -> "실패: ${j.error}"
            "완료" -> "완료 · ${fmtBytes(j.done.toDouble())}"
            else -> j.state
        }, fontSize = 11.sp, color = if (j.state == "실패") Bad else TextSub)
    }
}

/** PC 와 클립보드 주고받기 (글·그림) */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun ClipboardCard() {
    val ctx = LocalContext.current
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    var pc by remember { mutableStateOf<JSONObject?>(null) }
    SectionCard("클립보드") {
        Text("PC 와 이 기기의 복사한 글을 주고받습니다.", fontSize = 12.sp, color = TextSub)
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.padding(top = 8.dp)) {
            OutlinedButton(onClick = {
                scope.launch {
                    try {
                        val o = PcClient.getJson("/api/clipboard"); pc = o
                        val cm = ctx.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                        when (o.optString("type")) {
                            "text" -> { cm.setPrimaryClip(ClipData.newPlainText("PC", o.optString("text"))); toast.show("PC 클립보드를 가져왔습니다") }
                            "image" -> toast.show("PC 클립보드에 그림이 있습니다 (${o.optInt("width")}×${o.optInt("height")}) · 그림은 아직 글만 가져옵니다")
                            "files" -> toast.show("PC 클립보드에 파일이 있습니다 · 보낼 파일 폴더에 넣어 받으세요")
                            else -> toast.show("PC 클립보드가 비어 있습니다")
                        }
                    } catch (e: Exception) { toast.show("클립보드: ${e.message}", true) }
                }
            }) { Text("PC → 이 기기") }
            OutlinedButton(onClick = {
                scope.launch {
                    val cm = ctx.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                    val t = cm.primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(ctx)?.toString()
                    if (t.isNullOrEmpty()) { toast.show("이 기기 클립보드에 글이 없습니다", true); return@launch }
                    try { PcClient.post("/api/clipboard", JSONObject().put("type", "text").put("text", t)); toast.show("PC 클립보드에 넣었습니다") }
                    catch (e: Exception) { toast.show("클립보드: ${e.message}", true) }
                }
            }) { Text("이 기기 → PC") }
        }
        pc?.takeIf { it.optString("type") == "text" }?.let {
            Text(it.optString("text").take(200), fontSize = 12.sp, maxLines = 4, overflow = TextOverflow.Ellipsis,
                modifier = Modifier.padding(top = 8.dp).fillMaxWidth().background(Surface2, RoundedCornerShape(6.dp)).padding(8.dp))
        }
    }
}

/** 다운로드 안의 폴더 이름: 옛 이름(DeckNow) 때부터 PC 를 연결해 쓰던 폰은 그 폴더 그대로 */
private fun saveFolder(ctx: android.content.Context): String {
    val p = ctx.getSharedPreferences("pclink", android.content.Context.MODE_PRIVATE)
    return p.getString("saveFolder", null) ?: (if (p.contains("hosts")) "DeckNow" else "TapDeck").also { p.edit().putString("saveFolder", it).apply() }
}

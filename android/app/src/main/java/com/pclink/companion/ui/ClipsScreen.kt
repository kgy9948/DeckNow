package com.pclink.companion.ui

import android.graphics.Bitmap
import androidx.annotation.OptIn
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.media3.common.MediaItem
import androidx.media3.common.util.UnstableApi
import androidx.media3.datasource.okhttp.OkHttpDataSource
import androidx.media3.exoplayer.ExoPlayer
import androidx.media3.exoplayer.source.ProgressiveMediaSource
import androidx.media3.ui.PlayerView
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import org.json.JSONObject

data class Clip(val id: String, val name: String, val game: String, val size: Long, val created: String, val duration: Double, val tag: String?)

private fun JSONObject.toClip() = Clip(optString("id"), optString("name"), optString("game"), optLong("size"), optString("created"), optDouble("duration", 0.0), optString("tag").takeIf { it.isNotBlank() && it != "null" })

@Composable
fun ClipsScreen() {
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    var status by remember { mutableStateOf<JSONObject?>(null) }
    var clips by remember { mutableStateOf<List<Clip>>(emptyList()) }
    var err by remember { mutableStateOf<String?>(null) }
    var open by remember { mutableStateOf<Clip?>(null) }
    var reload by remember { mutableIntStateOf(0) }
    var busy by remember { mutableStateOf(false) }

    LaunchedEffect(reload) {
        try {
            val a = PcClient.getArray("/api/replay/clips?limit=60")
            clips = (0 until a.length()).map { a.getJSONObject(it).toClip() }
            err = null
        } catch (e: Exception) { err = e.message }
    }
    // ReNow 설치 상태 (꺼져 있을 때만 PC 에 물어봄): running · installed · canInstall · text
    var renow by remember { mutableStateOf<JSONObject?>(null) }
    LaunchedEffect(Unit) {
        var n = 0
        while (true) {
            try { status = PcClient.getJson("/api/replay/status"); renow = null } catch (e: Exception) {
                status = null; err = e.message
                if (n++ % 4 == 0) renow = try { PcClient.getJson("/api/renow") } catch (_: Exception) { null }
            }
            delay(1500)
        }
    }

    val clipPrefs = LocalContext.current.getSharedPreferences("clips", android.content.Context.MODE_PRIVATE)
    var saveSec by remember { mutableIntStateOf(clipPrefs.getInt("saveSec", 30)) }
    var shortSec by remember { mutableIntStateOf(clipPrefs.getInt("shortSec", 15)) }
    fun save(path: String, label: String) = scope.launch {
        busy = true
        try {
            val mode = path.substringAfter("replayMode:", "")
            val r = if (mode.isNotEmpty()) PcClient.post("/api/replay/settings", JSONObject().put("replayMode", mode))
                    else if (path.startsWith("/api/renow")) PcClient.post(path)
                    else PcClient.post(path)
            when {
                // 옛 ReNow(ReplayLite 2.0)는 녹화 방식을 모르고 그냥 무시한다 → 돌아온 설정에 값이 없거나 안 바뀜
                mode.isNotEmpty() && r.optString("replayMode") != mode ->
                    toast.show("PC 의 ReNow 가 옛 버전이라 녹화 방식을 바꾸지 못했습니다. ReNow 를 새 버전으로 바꿔 실행하세요", true)
                path.startsWith("/api/renow") -> toast.show(r.optString("message").ifEmpty { "$label 완료" }, !r.optBoolean("ok", true))
                else -> toast.show(if (r.optBoolean("ok", true)) "$label 완료" else r.optString("message"))
            }
            reload++
        } catch (e: Exception) { toast.show(e.message ?: "실패", true) } finally { busy = false }
    }

    Column(Modifier.fillMaxSize().padding(24.dp)) {
        PageTitle("ReNow 클립", status?.optString("status") ?: (if (err != null) "ReNow 감지 안됨" else "불러오는 중…")) {
            IconButton(onClick = { reload++ }) { Icon(Icons.Filled.Refresh, "새로고침") }
        }
        val st = status
        SectionCard {
            val buffering = st?.optString("state") == "buffering"
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Box(Modifier.size(12.dp).background(if (buffering) Bad else TextSub, RoundedCornerShape(6.dp)))
                Column(Modifier.weight(1f)) {
                    Text(if (st == null) "ReNow 감지 안됨" else if (buffering) "리플레이 버퍼 녹화 중" else "버퍼 꺼짐", fontWeight = FontWeight.SemiBold)
                    if (st == null) Text(when {
                        renow == null -> "PC 에서 ReNow 를 찾는 중…"
                        renow?.optBoolean("installed") == true -> "PC 에 ReNow 가 설치되어 있지만 꺼져 있습니다"
                        renow?.optBoolean("canInstall") == true -> "PC 에 ReNow 가 설치되어 있지 않습니다. 설치하면 리플레이 녹화 · 클립을 쓸 수 있습니다"
                        else -> "PC 에 ReNow 가 설치되어 있지 않습니다 (ReNow 를 받아 설치하세요)"
                    }, fontSize = 12.sp, color = TextSub)
                    if (st != null) Text("${st.optString("target")} · ${st.optString("encoder")} · ${st.optString("resolution")} · ${st.optInt("bitrateKbps") / 1000.0} Mbps · ${st.optString("audio")}", fontSize = 12.sp, color = TextSub, maxLines = 1)
                    if (st != null) LinearProgressIndicator(
                        progress = { (st.optDouble("bufferedSeconds") / st.optDouble("replaySeconds", 30.0).coerceAtLeast(1.0)).toFloat().coerceIn(0f, 1f) },
                        modifier = Modifier.fillMaxWidth().padding(top = 6.dp), color = Bad, trackColor = Surface2
                    )
                }
                val rn = renow
                if (st == null && rn?.optBoolean("installed") == true)
                    Button(enabled = !busy, onClick = { save("/api/renow/launch", "ReNow 실행") }) { Text("PC 에서 ReNow 실행") }
                else if (st == null && rn?.optBoolean("canInstall") == true)
                    Button(enabled = !busy, onClick = { save("/api/renow/install", "ReNow 설치") }) { Text("PC 에 설치…") }
                else OutlinedButton(enabled = st != null, onClick = { save("/api/replay/buffer?action=toggle", if (buffering) "버퍼 끄기" else "버퍼 켜기") }) { Text(if (buffering) "버퍼 끄기" else "버퍼 켜기") }
            }
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.padding(top = 10.dp)) {
                // 저장 길이는 단축키 설정과 따로, 버튼 옆에서 직접 입력 (이 태블릿에 기억)
                Button(enabled = st != null && !busy, onClick = { save("/api/replay/save?seconds=$saveSec", "리플레이 저장 (${saveSec}초)") }, colors = ButtonDefaults.buttonColors(containerColor = Bad)) {
                    Icon(Icons.Filled.FiberManualRecord, null); Spacer(Modifier.width(6.dp)); Text("리플레이 저장")
                }
                SecField(saveSec) { saveSec = it; clipPrefs.edit().putInt("saveSec", it).apply() }
                OutlinedButton(enabled = st != null && !busy, onClick = { save("/api/replay/save?seconds=$shortSec", "짧게 저장 (${shortSec}초)") }) { Text("짧게 저장") }
                SecField(shortSec) { shortSec = it; clipPrefs.edit().putInt("shortSec", it).apply() }
                if (st != null && maxOf(saveSec, shortSec) > st.optInt("replaySeconds", 300))
                    Text("PC 버퍼 길이(${st.optInt("replaySeconds")}초)보다 길면 버퍼만큼만 저장됩니다", fontSize = 11.sp, color = Warn)
            }
            // 녹화 방식: OBS 처럼 버퍼 유지 / NVIDIA·ReLive 처럼 저장 후 새로 시작
            if (st != null) Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(top = 10.dp)) {
                val cut = st.optString("replayMode") == "cut"
                val supported = st.has("replayMode")   // 옛 ReNow(ReplayLite 2.0)는 녹화 방식이 없음
                Text("녹화 방식", fontSize = 13.sp, color = TextSub, modifier = Modifier.padding(end = 10.dp))
                FilterChip(!cut, { if (cut) save("replayMode:keep", "버퍼 유지") }, enabled = supported && !busy, label = { Text("버퍼 유지 (OBS)") })
                Spacer(Modifier.width(6.dp))
                FilterChip(cut, { if (!cut) save("replayMode:cut", "저장 후 새로 시작") }, enabled = supported && !busy, label = { Text("저장 후 새로 시작 (NVIDIA·ReLive)") })
                Text(if (!supported) "  PC 의 ReNow 가 옛 버전이라 바꿀 수 없습니다 (ReNow 업데이트 필요)" else if (cut) "  저장한 구간은 잘라 내고 그 뒤부터 다시 모읍니다" else "  저장해도 버퍼가 그대로 (연달아 저장하면 겹칠 수 있음)", fontSize = 11.sp, color = TextSub, maxLines = 1, overflow = androidx.compose.ui.text.style.TextOverflow.Ellipsis)
            }
            st?.optJSONObject("autoClip")?.takeIf { it.optBoolean("enabled") }?.let { a ->
                Text("자동 클립 켜짐 · 오늘 ${a.optInt("clipsToday")}개" + (a.optString("lastEvent").takeIf { it.isNotBlank() }?.let { " · 최근 이벤트 $it" } ?: ""), fontSize = 12.sp, color = TextSub, modifier = Modifier.padding(top = 8.dp))
            }
        }
        if (st != null) { Spacer(Modifier.height(10.dp)); ReNowMixer() }
        Spacer(Modifier.height(14.dp))
        if (clips.isEmpty()) Text(if (err != null) "클립 목록을 가져오지 못했습니다." else "저장한 클립이 없습니다.", color = TextSub)
        LazyVerticalGrid(GridCells.Adaptive(240.dp), horizontalArrangement = Arrangement.spacedBy(12.dp), verticalArrangement = Arrangement.spacedBy(12.dp), modifier = Modifier.weight(1f)) {
            items(clips, key = { it.id }) { c -> ClipCard(c) { open = c } }
        }
    }

    open?.let { c -> ClipPlayer(c, onClose = { open = null }, onChanged = { reload++ }) }
}

/** ReNow 녹음 믹서: 녹화에 들어가는 소리의 음량·음소거 (PC 의 ReNow 홈 '녹음 믹서'와 같은 값, 바로 적용) */
@Composable
private fun ReNowMixer() {
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    var open by remember { mutableStateOf(true) }
    var channels by remember { mutableStateOf<List<JSONObject>>(emptyList()) }
    val dragging = remember { mutableStateMapOf<String, Float>() }
    LaunchedEffect(open) {
        while (open) {
            try { val a = PcClient.getJson("/api/replay/mixer").optJSONArray("channels"); channels = (0 until (a?.length() ?: 0)).map { a!!.getJSONObject(it) } } catch (_: Exception) {}
            delay(ResLimit.poll(250))
        }
    }
    fun set(id: String, q: String) = scope.launch {
        try { PcClient.post("/api/replay/mixer?id=${android.net.Uri.encode(id)}&$q") } catch (e: Exception) { toast.show("믹서: ${e.message}", true) }
    }
    SectionCard {
        Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.clickable { open = !open }) {
            Icon(Icons.Filled.Tune, null); Spacer(Modifier.width(8.dp))
            Text("녹음 믹서", fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
            Text("녹화에 들어가는 소리 · 바로 적용", fontSize = 12.sp, color = TextSub)
            Icon(if (open) Icons.Filled.ExpandLess else Icons.Filled.ExpandMore, null)
        }
        if (open) channels.forEach { c ->
            val id = c.optString("id")
            val muted = c.optBoolean("muted"); val enabled = c.optBoolean("enabled")
            val v = dragging[id] ?: c.optInt("volume").toFloat()
            Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(top = 6.dp)) {
                Text(c.optString("label").trim() + if (enabled) "" else " (꺼짐)", modifier = Modifier.width(170.dp), maxLines = 1, color = if (enabled) TextMain else TextSub)
                Column(Modifier.weight(1f)) {
                    Slider(v, { dragging[id] = it }, valueRange = 0f..200f,
                        onValueChangeFinished = { dragging.remove(id)?.let { f -> set(id, "volume=${f.toInt()}") } })
                    LinearProgressIndicator(progress = { if (muted) 0f else c.optDouble("peak").toFloat().coerceIn(0f, 1f) },
                        modifier = Modifier.fillMaxWidth().height(4.dp), color = Good, trackColor = Surface2)
                }
                Text("${v.toInt()}%", modifier = Modifier.width(54.dp).padding(start = 8.dp), fontSize = 13.sp)
                IconToggleButton(muted, { set(id, "mute=${if (it) 1 else 0}") }) {
                    Icon(if (muted) (if (id == "mic") Icons.Filled.MicOff else Icons.Filled.VolumeOff) else (if (id == "mic") Icons.Filled.Mic else Icons.Filled.VolumeUp),
                        if (muted) "음소거 해제" else "음소거", tint = if (muted) Bad else TextMain)
                }
            }
        }
    }
}

@Composable
private fun ClipCard(c: Clip, onClick: () -> Unit) {
    var thumb by remember(c.id) { mutableStateOf<Bitmap?>(null) }
    LaunchedEffect(c.id) { thumb = PcClient.image("/api/replay/clips/${c.id}/thumb") }
    Column(Modifier.clip(RoundedCornerShape(12.dp)).background(Surface1).clickable(onClick = onClick)) {
        Box(Modifier.fillMaxWidth().aspectRatio(16f / 9f).background(Color.Black)) {
            thumb?.let { Image(it.asImageBitmap(), null, contentScale = ContentScale.Fit, modifier = Modifier.fillMaxSize()) }
            if (c.duration > 0) Text("%d:%02d".format((c.duration / 60).toInt(), (c.duration % 60).toInt()), color = Color.White, fontSize = 12.sp,
                modifier = Modifier.align(Alignment.BottomEnd).padding(6.dp).background(Color(0xAA000000), RoundedCornerShape(4.dp)).padding(horizontal = 5.dp, vertical = 1.dp))
            c.tag?.let { Text(it, color = Color.White, fontSize = 11.sp, modifier = Modifier.padding(6.dp).background(Accent, RoundedCornerShape(4.dp)).padding(horizontal = 5.dp, vertical = 1.dp)) }
            Icon(Icons.Filled.PlayCircle, null, tint = Color.White.copy(alpha = 0.8f), modifier = Modifier.align(Alignment.Center).size(42.dp))
        }
        Column(Modifier.padding(10.dp)) {
            Text(c.name, fontSize = 13.sp, maxLines = 1)
            Text("${c.game.ifBlank { "" }}${if (c.game.isNotBlank()) " · " else ""}${c.created.replace('T', ' ').take(16)} · ${fmtBytes(c.size.toDouble())}", fontSize = 11.sp, color = TextSub, maxLines = 1)
        }
    }
}

@OptIn(UnstableApi::class)
@Composable
private fun ClipPlayer(c: Clip, onClose: () -> Unit, onChanged: () -> Unit) {
    val ctx = LocalContext.current
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    val player = remember { ExoPlayer.Builder(ctx).build() }
    // 태블릿에서는 PC 가 만든 1280x720·30fps 미리보기로 재생 (잘림 없이, 끊김 적게). 못 만들면 원본
    var preparing by remember { mutableStateOf<String?>("미리보기(1280×720 · 30fps) 준비 중…") }
    LaunchedEffect(c.id) {
        val path = try { PcClient.postLong("/api/replay/clips/${c.id}/preview"); "/api/replay/clips/${c.id}/preview" }
                   catch (e: Exception) { toast.show("미리보기를 못 만들어 원본으로 재생합니다: ${e.message}", true); "/api/replay/clips/${c.id}/file" }
        val ds = OkHttpDataSource.Factory(PcClient.http)
        player.setMediaSource(ProgressiveMediaSource.Factory(ds).createMediaSource(MediaItem.fromUri(PcClient.url(path))))
        player.prepare(); player.playWhenReady = true
        preparing = null
    }
    DisposableEffect(Unit) { onDispose { player.release() } }
    var dur by remember { mutableFloatStateOf(c.duration.toFloat().coerceAtLeast(1f)) }
    var range by remember { mutableStateOf(0f..dur) }
    var working by remember { mutableStateOf<String?>(null) }
    var confirmDelete by remember { mutableStateOf(false) }
    LaunchedEffect(Unit) {
        while (true) {
            val d = player.duration
            if (d > 0 && kotlin.math.abs(d / 1000f - dur) > 0.05f) { dur = d / 1000f; range = 0f..dur }
            delay(500)
        }
    }

    fun op(path: String, label: String, method: String = "POST") = scope.launch {
        working = "$label 중…"
        try {
            val r = if (method == "DELETE") PcClient.delete(path) else PcClient.post(path)
            toast.show("$label 완료" + (r.optString("name").takeIf { it.isNotBlank() }?.let { ": $it" } ?: ""))
            onChanged()
            if (method == "DELETE") onClose()
        } catch (e: Exception) { toast.show("$label 실패: ${e.message}", true) } finally { working = null }
    }

    Dialog(onDismissRequest = onClose, properties = DialogProperties(usePlatformDefaultWidth = false)) {
        Column(Modifier.fillMaxSize(0.94f).background(Bg, RoundedCornerShape(16.dp)).padding(16.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(c.name, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f), maxLines = 1)
                IconButton(onClick = onClose) { Icon(Icons.Filled.Close, "닫기") }
            }
            Box(Modifier.weight(1f).fillMaxWidth().background(Color.Black), contentAlignment = Alignment.Center) {
                AndroidView(factory = { PlayerView(it).apply { this.player = player; useController = true; resizeMode = androidx.media3.ui.AspectRatioFrameLayout.RESIZE_MODE_FIT } }, modifier = Modifier.fillMaxSize())
                preparing?.let { Column(horizontalAlignment = Alignment.CenterHorizontally) { CircularProgressIndicator(); Spacer(Modifier.height(10.dp)); Text(it, color = Color.White) } }
            }
            Spacer(Modifier.height(10.dp))
            Text("다듬기 구간: %.1f초 → %.1f초 (%.1f초)".format(range.start, range.endInclusive, range.endInclusive - range.start), color = TextSub, fontSize = 13.sp)
            RangeSlider(range, { range = it; player.seekTo((it.start * 1000).toLong()) }, valueRange = 0f..dur)
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                Button(enabled = working == null, onClick = { op("/api/replay/clips/${c.id}/trim?start=%.2f&end=%.2f&precise=1".format(java.util.Locale.US, range.start, range.endInclusive), "다듬기") }) { Icon(Icons.Filled.ContentCut, null); Spacer(Modifier.width(6.dp)); Text("이 구간만 저장") }
                OutlinedButton(enabled = working == null, onClick = { op("/api/replay/clips/${c.id}/compress?mb=10", "10MB 압축") }) { Icon(Icons.Filled.Compress, null); Spacer(Modifier.width(6.dp)); Text("10MB로 압축") }
                OutlinedButton(enabled = working == null, onClick = { op("/api/replay/clips/${c.id}/compress?mb=25", "25MB 압축") }) { Text("25MB") }
                Spacer(Modifier.weight(1f))
                working?.let { Text(it, color = TextSub) }
                TextButton(enabled = working == null, onClick = { confirmDelete = true }) { Icon(Icons.Filled.Delete, null, tint = Bad); Text("휴지통", color = Bad) }
            }
        }
    }
    if (confirmDelete) AlertDialog(
        onDismissRequest = { confirmDelete = false },
        title = { Text("클립 삭제") }, text = { Text("${c.name}\nPC의 휴지통으로 옮길까요?") },
        confirmButton = { Button(onClick = { confirmDelete = false; player.stop(); op("/api/replay/clips/${c.id}", "삭제", "DELETE") }) { Text("휴지통으로") } },
        dismissButton = { TextButton(onClick = { confirmDelete = false }) { Text("취소") } }
    )
}

/** 초 직접 입력칸 (1~300) */
@Composable
private fun SecField(value: Int, onChange: (Int) -> Unit) {
    var text by remember(value) { mutableStateOf(value.toString()) }
    Row(verticalAlignment = Alignment.CenterVertically) {
        androidx.compose.foundation.text.BasicTextField(
            text, { t -> val d = t.filter { it.isDigit() }.take(3); text = d; d.toIntOrNull()?.takeIf { it in 1..300 }?.let(onChange) },
            singleLine = true,
            textStyle = androidx.compose.ui.text.TextStyle(color = TextMain, fontSize = 15.sp, textAlign = androidx.compose.ui.text.style.TextAlign.Center),
            keyboardOptions = androidx.compose.foundation.text.KeyboardOptions(keyboardType = androidx.compose.ui.text.input.KeyboardType.Number),
            cursorBrush = androidx.compose.ui.graphics.SolidColor(Accent),
            modifier = Modifier.width(52.dp).background(Surface2, RoundedCornerShape(8.dp)).padding(vertical = 9.dp)
        )
        Text("초", fontSize = 13.sp, color = TextSub, modifier = Modifier.padding(start = 4.dp))
    }
}

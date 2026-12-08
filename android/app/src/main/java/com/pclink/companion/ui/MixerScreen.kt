package com.pclink.companion.ui

import android.graphics.Bitmap
import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.*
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
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONObject

/**
 * PC 볼륨 믹서: 전체 · 앱별 · 마이크 음량을 세로 페이더로, 출력/입력 장치 바꾸기, 사운드보드.
 * 끌고 있는 동안에도 ~70ms 마다 PC 에 보내 바로 들린다.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun MixerScreen() {
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    var mix by remember { mutableStateOf<JSONObject?>(null) }
    var err by remember { mutableStateOf<String?>(null) }
    // 끄는 중인 값: key → 0..100 (key = "master", "app:<id>", "mic:<id>")
    val drag = remember { mutableStateMapOf<String, Float>() }
    // 손을 뗀 뒤 PC 값이 따라올 때까지 잠깐 그 값을 보여 준다 (튀어 돌아가지 않게)
    val hold = remember { mutableStateMapOf<String, Pair<Float, Long>>() }
    val sent = remember { mutableMapOf<String, Int>() }
    // 레벨 미터 (초당 30번): "master" · "app:<id>" · "mic:<id>"
    val lv = remember { mutableStateMapOf<String, Float>() }
    var live by remember { mutableStateOf(false) }
    var inputTab by remember { mutableStateOf(false) }
    var voiceOpen by remember { mutableStateOf(false) }
    if (voiceOpen) VoiceDialog { voiceOpen = false }

    // PC 가 상태(4번/초)와 레벨(30번/초)을 밀어 준다. 옛 호스트면 빠른 확인으로
    DisposableEffect(Unit) {
        val main = android.os.Handler(android.os.Looper.getMainLooper())
        val ws = PcClient.webSocket("/ws/mixer", object : okhttp3.WebSocketListener() {
            override fun onOpen(webSocket: okhttp3.WebSocket, response: okhttp3.Response) { main.post { live = true } }
            override fun onMessage(webSocket: okhttp3.WebSocket, text: String) {
                try {
                    val o = JSONObject(text)
                    if (o.optString("type") == "full") { val m = o.optJSONObject("mix"); main.post { mix = m; err = null }; return }
                    val l = HashMap<String, Float>()
                    l["master"] = o.optDouble("m").toFloat()
                    o.optJSONObject("a")?.let { a -> a.keys().forEach { k -> l["app:$k"] = a.optDouble(k).toFloat() } }
                    o.optJSONObject("i")?.let { a -> a.keys().forEach { k -> l["mic:$k"] = a.optDouble(k).toFloat() } }
                    main.post { lv.putAll(l) }
                } catch (_: Exception) {}
            }
            override fun onFailure(webSocket: okhttp3.WebSocket, t: Throwable, response: okhttp3.Response?) { main.post { live = false } }
            override fun onClosed(webSocket: okhttp3.WebSocket, code: Int, reason: String) { main.post { live = false } }
        })
        onDispose { ws?.close(1000, "bye") }
    }
    LaunchedEffect(live) {
        if (live) return@LaunchedEffect
        if (mix != null) delay(1500)
        while (!live) {
            try { mix = PcClient.getJson("/api/mixer"); err = null } catch (e: Exception) { err = e.message }
            delay(ResLimit.poll(150))
        }
    }
    fun shown(key: String, server: Int): Float {
        drag[key]?.let { return it }
        hold[key]?.let { (v, t) -> if (System.currentTimeMillis() - t < 900 && kotlin.math.abs(v - server) > 1) return v }
        return server.toFloat()
    }
    fun peak(key: String, fallback: Double) = lv[key] ?: fallback.toFloat()
    fun path(key: String, q: String) = when {
        key == "master" -> "/api/mixer/master?$q"
        key.startsWith("app:") -> "/api/mixer/app?id=${Uri.encode(key.removePrefix("app:"))}&$q"
        else -> "/api/mixer/mic?id=${Uri.encode(key.removePrefix("mic:"))}&$q"
    }
    suspend fun push(key: String, v: Int) {
        if (sent[key] == v) return
        sent[key] = v
        try { PcClient.post(path(key, "volume=$v")) } catch (e: Exception) { toast.show("믹서: ${e.message}", true) }
    }
    // 끄는 동안 주기적으로 보내기
    LaunchedEffect(Unit) {
        while (true) {
            for ((k, v) in drag.toMap()) push(k, v.toInt())
            delay(40)
        }
    }
    fun mute(key: String, m: Boolean) = scope.launch {
        try { PcClient.post(path(key, "mute=$m")); mix = PcClient.getJson("/api/mixer") } catch (e: Exception) { toast.show("믹서: ${e.message}", true) }
    }
    fun finish(key: String) = scope.launch { drag.remove(key)?.let { hold[key] = it to System.currentTimeMillis(); push(key, it.toInt()) }; sent.remove(key) }
    fun setDefault(id: String, capture: Boolean) = scope.launch {
        try { val r = PcClient.post("/api/mixer/default?id=${Uri.encode(id)}&capture=$capture"); toast.show("${if (capture) "입력" else "출력"} 장치: ${r.optString("name")}") ; mix = PcClient.getJson("/api/mixer") }
        catch (e: Exception) { toast.show("장치 바꾸기: ${e.message}", true) }
    }

    val m = mix
    Column(Modifier.fillMaxSize().padding(if (isShort() || isNarrow()) 12.dp else 24.dp)) {
        PageTitle("믹서", m?.let { "출력: ${it.optString("device")}" } ?: (err?.let { "PC 에 연결하지 못했습니다 · $it" } ?: "불러오는 중…")) {
            AssistChip(onClick = { voiceOpen = true }, label = { Text("DeckNow 마이크") }, leadingIcon = { Icon(Icons.Filled.SettingsVoice, null) })
            if (Experiments.audio) {
                FilterChip(PcAudio.on, { PcAudio.toggle() }, label = { Text(if (PcAudio.on) "PC 소리 듣는 중" else "PC 소리 이 기기로") },
                    leadingIcon = { Icon(if (PcAudio.on) Icons.Filled.Headphones else Icons.Filled.HeadsetOff, null) })
            }
        }
        if (m == null) return@Column
        val devices = m.optJSONArray("devices")?.objects() ?: emptyList()
        val mics = m.optJSONArray("mics")?.objects() ?: emptyList()
        val apps = m.optJSONArray("apps")?.objects() ?: emptyList()
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically, modifier = Modifier.horizontalScroll(rememberScrollState())) {
            // 출력 · 입력 탭
            SingleChoiceSegmentedButtonRow(Modifier.width(250.dp)) {
                SegmentedButton(!inputTab, { inputTab = false }, SegmentedButtonDefaults.itemShape(0, 2), icon = { Icon(Icons.Filled.VolumeUp, null, Modifier.size(18.dp)) }) { Text("출력 ${apps.size + 1}", maxLines = 1, softWrap = false) }
                SegmentedButton(inputTab, { inputTab = true }, SegmentedButtonDefaults.itemShape(1, 2), icon = { Icon(Icons.Filled.Mic, null, Modifier.size(18.dp)) }) { Text("입력 ${mics.size}", maxLines = 1, softWrap = false) }
            }
            if (inputTab) DevicePicker("기본 입력", Icons.Filled.Mic, mics) { setDefault(it, true) }
            else DevicePicker("기본 출력", Icons.Filled.Speaker, devices) { setDefault(it, false) }
            if (!inputTab) OutlinedButton(onClick = { setDefault("next", false) }) { Icon(Icons.Filled.SwapHoriz, null); Spacer(Modifier.width(4.dp)); Text("다음 출력 장치") }
        }
        Spacer(Modifier.height(if (isShort()) 6.dp else 12.dp))

        // ── 페이더 (사운드보드는 따로 '사운드보드' 탭) ──
        run {
            Row(Modifier.weight(1f).fillMaxWidth().horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                if (inputTab) {
                    if (mics.isEmpty()) Text("마이크가 없습니다.", color = TextSub, modifier = Modifier.padding(16.dp))
                    mics.sortedByDescending { it.optBoolean("default") }.forEach { d ->
                        val key = "mic:" + d.optString("id")
                        Strip(d.optString("name"), if (d.optBoolean("default")) "기본 마이크" else "마이크", null, if (d.optBoolean("muted")) Icons.Filled.MicOff else Icons.Filled.Mic,
                            shown(key, d.optInt("volume")), d.optBoolean("muted"), peak(key, d.optDouble("peak")), d.optBoolean("default"), mic = true,
                            onDrag = { drag[key] = it }, onEnd = { finish(key) }, onMute = { mute(key, it) })
                    }
                } else {
                m.optJSONObject("master")?.let { o ->
                    Strip("전체", "스피커", null, Icons.Filled.VolumeUp, shown("master", o.optInt("volume")), o.optBoolean("muted"), peak("master", o.optDouble("peak")), true,
                        onDrag = { drag["master"] = it }, onEnd = { finish("master") }, onMute = { mute("master", it) })
                }
                Box(Modifier.width(1.dp).fillMaxHeight().background(BorderC))
                if (apps.isEmpty()) Text("지금 소리를 내는 앱이 없습니다.", color = TextSub, modifier = Modifier.padding(16.dp))
                apps.forEach { a ->
                    val key = "app:" + a.optString("id")
                    Strip(a.optString("name"), if (a.optBoolean("active")) "재생 중" else "", a.optInt("pid").takeIf { it > 0 && !a.optBoolean("system") },
                        if (a.optBoolean("system")) Icons.Filled.NotificationsActive else Icons.Filled.Apps,
                        shown(key, a.optInt("volume")), a.optBoolean("muted"), peak(key, a.optDouble("peak")), false,
                        onDrag = { drag[key] = it }, onEnd = { finish(key) }, onMute = { mute(key, it) })
                }
                }
            }
        }
    }
}

/** 사운드보드 탭: PC 의 사운드 폴더 소리를 크게 · DeckNow 마이크(가상 케이블) 바로 가기 */
@Composable
fun SoundScreen() {
    var devices by remember { mutableStateOf<List<JSONObject>>(emptyList()) }
    var err by remember { mutableStateOf<String?>(null) }
    var voiceOpen by remember { mutableStateOf(false) }
    if (voiceOpen) VoiceDialog { voiceOpen = false }
    // 재생 장치 고르기에 쓸 출력 장치 목록 (한 번)
    LaunchedEffect(Unit) {
        try { devices = PcClient.getJson("/api/mixer").optJSONArray("devices")?.objects() ?: emptyList(); err = null } catch (e: Exception) { err = e.message }
    }
    Column(Modifier.fillMaxSize().padding(24.dp)) {
        PageTitle("사운드보드", err?.let { "PC 에 연결하지 못했습니다 · $it" } ?: "PC 의 문서 › DeckNow › 사운드 폴더의 소리를 PC 에서 재생") {
            AssistChip(onClick = { voiceOpen = true }, label = { Text("DeckNow 마이크") }, leadingIcon = { Icon(Icons.Filled.SettingsVoice, null) })
        }
        SoundBoard(devices, Modifier.fillMaxSize(), title = null)
    }
}

/** WoL 탭: PC 깨우기 (Wake-on-LAN / Wake-on-WLAN). PC 가 꺼져 있어도 열림 */
@Composable
fun WolScreen() {
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(24.dp)) {
        PageTitle("WoL", PcClient.host?.let { "${it.name} 깨우기 · Wake-on-LAN" } ?: "먼저 '연결' 탭에서 PC를 한 번 연결하세요")
        WolSection()
    }
}

@Composable
private fun DevicePicker(label: String, icon: ImageVector, items: List<JSONObject>, onPick: (String) -> Unit) {
    var open by remember { mutableStateOf(false) }
    val cur = items.firstOrNull { it.optBoolean("default") }?.optString("name") ?: "없음"
    Box {
        AssistChip(onClick = { open = true }, label = { Text("$label: $cur", maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.widthIn(max = 280.dp)) },
            leadingIcon = { Icon(icon, null) }, trailingIcon = { Icon(Icons.Filled.ArrowDropDown, null) })
        DropdownMenu(open, { open = false }) {
            items.forEach { d ->
                DropdownMenuItem(text = { Text(d.optString("name")) }, onClick = { open = false; onPick(d.optString("id")) },
                    leadingIcon = { if (d.optBoolean("default")) Icon(Icons.Filled.Check, null, tint = Accent) })
            }
        }
    }
}

/** 채널 하나: 아이콘 · 이름 · 세로 페이더(+레벨 미터) · 값 · 음소거 */
@Composable
private fun Strip(name: String, sub: String, pid: Int?, icon: ImageVector, value: Float, muted: Boolean, peak: Float, master: Boolean, mic: Boolean = false,
                  onDrag: (Float) -> Unit, onEnd: () -> Unit, onMute: (Boolean) -> Unit) {
    var bmp by remember(pid) { mutableStateOf<Bitmap?>(null) }
    LaunchedEffect(pid) { if (pid != null) bmp = PcClient.image("/api/mixer/icon?pid=$pid") }
    // 폰 가로처럼 낮은 화면: 아이콘·이름을 한 줄로, 값·음소거도 한 줄로 줄여 페이더 길이를 확보
    val compact = isShort()
    Column(Modifier.width(if (compact) 84.dp else 96.dp).fillMaxHeight().clip(RoundedCornerShape(12.dp)).background(if (master) Accent.copy(alpha = 0.12f) else Surface1)
        .padding(vertical = if (compact) 4.dp else 10.dp, horizontal = 6.dp),
        horizontalAlignment = Alignment.CenterHorizontally) {
        if (compact) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                bmp?.let { Image(it.asImageBitmap(), null, Modifier.size(18.dp)) } ?: Icon(icon, null, tint = if (master) Accent else TextSub, modifier = Modifier.size(16.dp))
                Text(name, fontSize = 11.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(start = 3.dp))
            }
            Spacer(Modifier.height(4.dp))
        } else {
            Box(Modifier.size(36.dp), contentAlignment = Alignment.Center) {
                bmp?.let { Image(it.asImageBitmap(), null, Modifier.size(32.dp)) } ?: Icon(icon, null, tint = if (master) Accent else TextSub, modifier = Modifier.size(28.dp))
            }
            Text(name, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, maxLines = 2, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center, lineHeight = 14.sp, modifier = Modifier.height(30.dp))
            Text(sub, fontSize = 10.sp, color = if (sub == "재생 중") Good else if (mic) Accent else TextSub, maxLines = 1)
            Spacer(Modifier.height(6.dp))
        }
        Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            Fader(value, muted, onDrag, onEnd, Modifier.width(44.dp).fillMaxHeight())
            Meter(if (muted) 0f else peak, Modifier.width(8.dp).fillMaxHeight())
        }
        val muteIcon: @Composable () -> Unit = {
            Icon(if (mic) (if (muted) Icons.Filled.MicOff else Icons.Filled.Mic) else if (muted) Icons.Filled.VolumeOff else Icons.Filled.VolumeUp, if (muted) "음소거 해제" else "음소거", tint = if (muted) Bad else TextMain)
        }
        if (compact) Row(verticalAlignment = Alignment.CenterVertically) {
            Text("${value.toInt()}", fontSize = 13.sp, fontWeight = FontWeight.Bold, color = if (muted) TextSub else TextMain)
            IconToggleButton(muted, onMute, Modifier.size(36.dp)) { muteIcon() }
        } else {
            Text("${value.toInt()}", fontSize = 15.sp, fontWeight = FontWeight.Bold, color = if (muted) TextSub else TextMain, modifier = Modifier.padding(top = 4.dp))
            IconToggleButton(muted, onMute) { muteIcon() }
        }
    }
}

/** 세로 페이더: 누른 곳으로 바로 이동, 위아래로 끌기. 두 번 누르면 100 */
@Composable
private fun Fader(value: Float, muted: Boolean, onDrag: (Float) -> Unit, onEnd: () -> Unit, modifier: Modifier) {
    var h by remember { mutableIntStateOf(1) }
    val cur by rememberUpdatedState(value)
    fun at(y: Float) = ((1f - y / h) * 100f).coerceIn(0f, 100f)
    Box(modifier.onSizeChanged { h = it.height.coerceAtLeast(1) }
        .pointerInput(Unit) {
            detectTapGestures(onDoubleTap = { onDrag(100f); onEnd() }, onTap = { onDrag(at(it.y)); onEnd() })
        }
        .pointerInput(Unit) {
            var v = 0f
            detectVerticalDragGestures(onDragStart = { v = cur }, onDragEnd = onEnd, onDragCancel = onEnd) { ch, dy ->
                ch.consume(); v = (v - dy / h * 100f).coerceIn(0f, 100f); onDrag(v)
            }
        }) {
        // 홈
        Box(Modifier.align(Alignment.Center).width(8.dp).fillMaxHeight().clip(RoundedCornerShape(4.dp)).background(Surface2))
        Box(Modifier.align(Alignment.BottomCenter).width(8.dp).fillMaxHeight(value / 100f).clip(RoundedCornerShape(4.dp)).background(if (muted) TextSub else Accent))
        // 손잡이
        BoxWithConstraints(Modifier.fillMaxSize()) {
            // 폰 가로처럼 페이더가 손잡이(22dp)보다 짧아도 범위가 뒤집히지 않게 (예전: 여기서 앱이 튕김)
            val room = (maxHeight - 22.dp).coerceAtLeast(0.dp)
            val y = (maxHeight * (1f - value / 100f) - 11.dp).coerceIn(0.dp, room)
            Box(Modifier.offset(y = y).align(Alignment.TopCenter).size(40.dp, 22.dp)
                .clip(RoundedCornerShape(6.dp)).background(TextMain).border(1.dp, BorderC, RoundedCornerShape(6.dp))) {
                Box(Modifier.align(Alignment.Center).size(24.dp, 2.dp).background(Bg))
            }
        }
    }
}

@Composable
private fun Meter(peak: Float, modifier: Modifier) {
    val p = peak.coerceIn(0f, 1f)
    Box(modifier.clip(RoundedCornerShape(4.dp)).background(Surface2)) {
        Box(Modifier.align(Alignment.BottomCenter).fillMaxWidth().fillMaxHeight(p)
            .background(when { p > 0.9f -> Bad; p > 0.7f -> Warn; else -> Good }))
    }
}

/** 사운드보드 음량 · 재생 장치: 탭을 옮겨도 그대로 (앱을 켜 둔 동안) */
private object SoundPrefs {
    var vol by mutableFloatStateOf(80f)
    var device by mutableStateOf("")
}

/** 사운드보드: PC 의 문서/DeckNow/사운드 폴더의 소리를 PC 에서 재생 */
@Composable
private fun SoundBoard(devices: List<JSONObject>, modifier: Modifier, title: String? = "사운드보드") {
    val ctx = LocalContext.current
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    var sounds by remember { mutableStateOf<List<JSONObject>>(emptyList()) }
    var reload by remember { mutableIntStateOf(0) }
    var vol by SoundPrefs::vol
    var device by SoundPrefs::device
    // 가상 케이블 끝점(DeckNow Speaker · CABLE In 16ch)은 고르지 않게 — 'DeckNow 마이크로만' 이 그 길 (섞기 · 음량 · 같이 듣기 포함)
    val outs = devices.filter { !it.optString("name").contains("VB-Audio Virtual Cable", ignoreCase = true) }
    var devOpen by remember { mutableStateOf(false) }
    LaunchedEffect(reload) { try { sounds = PcClient.getJson("/api/sounds").optJSONArray("items")?.objects() ?: emptyList() } catch (_: Exception) {} }
    val pick = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { uris ->
        scope.launch {
            var n = 0
            for (u in uris) try {
                val name = ctx.contentResolver.query(u, arrayOf(android.provider.OpenableColumns.DISPLAY_NAME), null, null, null)?.use { c -> if (c.moveToFirst()) c.getString(0) else null } ?: "sound.mp3"
                val bytes = withContext(Dispatchers.IO) { ctx.contentResolver.openInputStream(u)?.use { it.readBytes() } } ?: continue
                withContext(Dispatchers.IO) {
                    PcClient.http.newCall(Request.Builder().url(PcClient.url("/api/files/upload?name=${Uri.encode(name)}&folder=sounds"))
                        .post(bytes.toRequestBody("application/octet-stream".toMediaType())).build()).execute().use { if (!it.isSuccessful) error("HTTP ${it.code}") }
                }
                n++
            } catch (e: Exception) { toast.show("소리 올리기: ${e.message}", true) }
            if (n > 0) { toast.show("소리 ${n}개를 PC 에 넣었습니다"); reload++ }
        }
    }
    val actions: @Composable () -> Unit = {
        IconButton(onClick = { pick.launch(arrayOf("audio/*")) }) { Icon(Icons.Filled.Add, "소리 추가") }
        IconButton(onClick = { scope.launch { try { PcClient.post("/api/files/open?box=sounds") } catch (_: Exception) {} } }) { Icon(Icons.Filled.FolderOpen, "PC 에서 폴더 열기") }
    }
    // 제목이 없으면 (사운드보드 탭) 카드 머리가 없어 + · 폴더 버튼을 음량 줄 끝에
    SectionCard(title, modifier, trailing = if (title != null) actions else null) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("음량", fontSize = 12.sp, color = TextSub); Slider(vol, { vol = it }, valueRange = 0f..100f, modifier = Modifier.weight(1f).padding(horizontal = 6.dp)); Text("${vol.toInt()}", fontSize = 12.sp)
            if (title == null) { Spacer(Modifier.width(8.dp)); actions() }
        }
        Box {
            TextButton(onClick = { devOpen = true }, contentPadding = PaddingValues(0.dp)) {
                Text("재생 장치: " + (if (device == "decknow") "DeckNow 마이크" else devices.firstOrNull { it.optString("id") == device }?.optString("name") ?: "기본"), fontSize = 12.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            DropdownMenu(devOpen, { devOpen = false }) {
                DropdownMenuItem(text = { Text("기본 장치 (DeckNow 마이크가 켜져 있으면 마이크로)") }, onClick = { device = ""; devOpen = false })
                DropdownMenuItem(text = { Text("DeckNow 마이크로만") }, onClick = { device = "decknow"; devOpen = false })
                outs.forEach { d -> DropdownMenuItem(text = { Text(d.optString("name")) }, onClick = { device = d.optString("id"); devOpen = false }) }
            }
        }
        Text("위쪽 'DeckNow 마이크' 를 켜면 사운드보드가 Discord 등의 마이크(DeckNow)로도 들어갑니다.", fontSize = 11.sp, color = TextSub)
        Spacer(Modifier.height(6.dp))
        // 넓을수록 칸을 더 (한 칸 최소 150dp, 2~8칸)
        var cols by remember { mutableIntStateOf(2) }
        val density = androidx.compose.ui.platform.LocalDensity.current
        Column(Modifier.weight(1f, fill = false).fillMaxWidth()
            .onSizeChanged { cols = (with(density) { it.width.toDp() } / 150.dp).toInt().coerceIn(2, 8) }
            .verticalScroll(rememberScrollState())) {
            if (sounds.isEmpty()) Text("소리가 없습니다. + 로 이 기기의 소리 파일을 넣거나, PC 의 사운드 폴더에 mp3·wav 를 넣으세요.", fontSize = 12.sp, color = TextSub)
            sounds.chunked(cols).forEach { row ->
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.padding(bottom = 6.dp)) {
                    row.forEach { s ->
                        val n = s.optString("name")
                        Box(Modifier.weight(1f).height(72.dp).clip(RoundedCornerShape(12.dp)).background(Surface2)
                            .clickable { scope.launch { try { PcClient.post("/api/sounds/play?name=${Uri.encode(n)}&volume=${vol.toInt()}" + if (device.isNotEmpty()) "&device=${Uri.encode(device)}" else "") } catch (e: Exception) { toast.show("재생: ${e.message}", true) } } }
                            .padding(horizontal = 8.dp), contentAlignment = Alignment.Center) {
                            Text(n.substringBeforeLast('.'), fontSize = 14.sp, maxLines = 2, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center)
                        }
                    }
                    repeat(cols - row.size) { Spacer(Modifier.weight(1f)) }
                }
            }
        }
        OutlinedButton(onClick = { scope.launch { try { PcClient.post("/api/sounds/stop") } catch (_: Exception) {} } }, modifier = Modifier.fillMaxWidth().padding(top = 6.dp)) {
            Icon(Icons.Filled.Stop, null); Spacer(Modifier.width(4.dp)); Text("모두 멈추기")
        }
    }
}

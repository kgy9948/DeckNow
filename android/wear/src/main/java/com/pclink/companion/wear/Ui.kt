package com.pclink.companion.wear

import android.widget.Toast
import androidx.compose.foundation.background
import androidx.compose.foundation.focusable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.rotary.onRotaryScrollEvent
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.navigation.NavHostController
import androidx.wear.compose.foundation.lazy.ScalingLazyColumn
import androidx.wear.compose.foundation.rememberActiveFocusRequester
import androidx.wear.compose.foundation.lazy.ScalingLazyListScope
import androidx.wear.compose.foundation.lazy.items
import androidx.wear.compose.foundation.lazy.rememberScalingLazyListState
import androidx.wear.compose.material.*
import androidx.wear.compose.navigation.SwipeDismissableNavHost
import androidx.wear.compose.navigation.composable
import androidx.wear.compose.navigation.rememberSwipeDismissableNavController
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import org.json.JSONObject
import java.net.URLEncoder

val Accent = Color(0xFFB87FDB)
val Good = Color(0xFF3DDC97)
val Bad = Color(0xFFFF6B6B)

private val WearColors = Colors(
    primary = Accent, primaryVariant = Color(0xFF8A35BF), secondary = Good, secondaryVariant = Color(0xFF22A06B),
    error = Bad, onPrimary = Color(0xFF101114), onSecondary = Color.Black, surface = Color(0xFF26232F), onSurface = Color.White,
    onSurfaceVariant = Color(0xFFC9C5D6), background = Color.Black, onBackground = Color.White,
)

@Composable
fun WearApp(startRoute: String? = null) {
    MaterialTheme(colors = WearColors) {
        val nav = rememberSwipeDismissableNavController()
        SwipeDismissableNavHost(navController = nav, startDestination = "home") {
            composable("home") { HomeScreen(nav) }
            composable("deck/{page}") { DeckScreen(nav, it.arguments?.getString("page")?.takeIf { p -> p != "_" }) }
            composable("media") { MediaScreen() }
            composable("sounds") { SoundsScreen() }
            composable("quick") { QuickScreen() }
            composable("connect") { ConnectScreen(nav) }
            composable("scan") { ScanScreen(nav) }
            composable("addr") { AddrScreen(nav) }
            composable("pin") { PinScreen(nav) }
        }
        LaunchedEffect(startRoute) {
            if (startRoute != null && startRoute != "home") nav.navigate(if (startRoute == "deck") "deck/_" else startRoute)
        }
    }
}

/** 목록 화면 틀: 시간 · 스크롤 표시 · 회전 크라운 스크롤 */
@Composable
fun ListScreen(content: ScalingLazyListScope.() -> Unit) {
    val state = rememberScalingLazyListState()
    Scaffold(
        timeText = { TimeText() },
        vignette = { Vignette(vignettePosition = VignettePosition.TopAndBottom) },
        positionIndicator = { PositionIndicator(scalingLazyListState = state) },
    ) {
        ScalingLazyColumn(
            modifier = Modifier.fillMaxSize(), state = state,
            contentPadding = PaddingValues(horizontal = 10.dp, vertical = 28.dp),
            verticalArrangement = Arrangement.spacedBy(6.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            content = content,
        )
    }
}

@Composable
fun NavChip(label: String, icon: ImageVector, secondary: String? = null, color: Color? = null, onClick: () -> Unit) {
    Chip(
        onClick = onClick, modifier = Modifier.fillMaxWidth(),
        label = { Text(label, maxLines = 1, overflow = TextOverflow.Ellipsis) },
        secondaryLabel = secondary?.let { { Text(it, maxLines = 1, overflow = TextOverflow.Ellipsis) } },
        icon = { Icon(icon, null, Modifier.size(ChipDefaults.IconSize), tint = color ?: LocalContentColor.current) },
        colors = ChipDefaults.secondaryChipColors(),
    )
}

@Composable
fun Note(text: String, color: Color = MaterialTheme.colors.onSurfaceVariant) {
    Text(text, color = color, fontSize = 12.sp, textAlign = TextAlign.Center, modifier = Modifier.fillMaxWidth().padding(horizontal = 6.dp))
}

/** 요청을 보내고 결과를 짧게 알림 (+ 진동) */
@Composable
fun rememberRunner(): (suspend () -> String?) -> Unit {
    val ctx = LocalContext.current
    val haptic = LocalHapticFeedback.current
    val scope = rememberCoroutineScope()
    return remember {
        { block ->
            scope.launch {
                try {
                    val msg = block()
                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                    if (!msg.isNullOrBlank()) Toast.makeText(ctx, msg, Toast.LENGTH_SHORT).show()
                } catch (e: Exception) {
                    Toast.makeText(ctx, e.message ?: t("실패", "Failed"), Toast.LENGTH_LONG).show()
                }
            }
        }
    }
}

private fun enc(s: String) = URLEncoder.encode(s, "UTF-8").replace("+", "%20")

// ───────────── 홈 ─────────────

@Composable
fun HomeScreen(nav: NavHostController) {
    val st = Conn.status
    val ctx = androidx.compose.ui.platform.LocalContext.current
    var boot by androidx.compose.runtime.remember { androidx.compose.runtime.mutableStateOf(NowBoot.wanted(ctx)) }
    LaunchedEffect(Conn.pc, Conn.mode) { if (Conn.status is Status.Idle || Conn.status is Status.Fail) Conn.check() }
    ListScreen {
        item { ListHeader { Text("TapDeck", fontWeight = FontWeight.Bold) } }
        item { StatusChip(st) { nav.navigate("connect") } }
        item { NavChip(t("덱", "Deck"), Icons.Filled.GridView) { nav.navigate("deck/_") } }
        item { NavChip(t("미디어 · 볼륨", "Media"), Icons.Filled.MusicNote) { nav.navigate("media") } }
        item { NavChip(t("사운드보드", "Sound board"), Icons.Filled.LibraryMusic) { nav.navigate("sounds") } }
        item { NavChip(t("빠른 동작", "Quick actions"), Icons.Filled.Bolt) { nav.navigate("quick") } }
        item { NavChip(t("연결 설정", "Connection"), Icons.Filled.Settings) { nav.navigate("connect") } }
        item { NavChip(t("부팅 애니메이션", "Startup animation"), Icons.Filled.Settings, if (boot) t("켜짐", "On") else t("꺼짐", "Off")) { boot = !boot; NowBoot.setWanted(ctx, boot) } }
    }
}

@Composable
fun StatusChip(st: Status, onClick: () -> Unit) {
    val (label, sub, color) = when (st) {
        is Status.Ok -> Triple(st.name, (if (st.via == Via.PHONE) t("폰 경유", "Via phone") else t("PC 직접", "Direct")) + " · " + t("연결됨", "connected"), Good)
        is Status.Fail -> Triple(Conn.pc?.name ?: t("PC 연결", "Connect a PC"), st.message, Bad)
        Status.Checking -> Triple(Conn.pc?.name ?: "PC", t("확인 중…", "Checking…"), MaterialTheme.colors.onSurfaceVariant)
        Status.Idle -> Triple(Conn.pc?.name ?: t("PC 연결", "Connect a PC"), t("눌러서 설정", "Tap to set up"), MaterialTheme.colors.onSurfaceVariant)
    }
    Chip(
        onClick = onClick, modifier = Modifier.fillMaxWidth(),
        label = { Text(label, maxLines = 1, overflow = TextOverflow.Ellipsis, fontWeight = FontWeight.SemiBold) },
        secondaryLabel = { Text(sub, maxLines = 2, overflow = TextOverflow.Ellipsis, color = color) },
        icon = { Icon(if (st is Status.Ok) Icons.Filled.Computer else Icons.Filled.LinkOff, null, Modifier.size(ChipDefaults.IconSize), tint = color) },
        colors = ChipDefaults.gradientBackgroundChipColors(),
    )
}

// ───────────── 덱 ─────────────

@Composable
fun DeckScreen(nav: NavHostController, pageId: String?) {
    var deck by remember { mutableStateOf<String?>(null) }
    var error by remember { mutableStateOf<String?>(null) }
    var rev by remember { mutableIntStateOf(-1) }
    val run = rememberRunner()
    suspend fun load() {
        try { deck = Conn.get("/api/deck?device=" + enc(Conn.deviceName())); error = null }
        catch (e: Exception) { error = e.message }
    }
    LaunchedEffect(Unit) {
        load()
        // PC · 태블릿에서 덱을 바꾸면 따라감
        while (true) {
            delay(3000)
            val r = runCatching { JSONObject(Conn.get("/api/deck/rev")).optInt("rev") }.getOrNull() ?: continue
            if (rev >= 0 && r != rev) load()
            rev = r
        }
    }
    val pages = remember(deck) { deck?.let { runCatching { DeckParse.pages(it) }.getOrNull() } ?: emptyList() }
    val hidden = remember(deck) { deck?.let { runCatching { DeckParse.hiddenCount(it) }.getOrDefault(0) } ?: 0 }
    val page = pages.firstOrNull { it.id == pageId } ?: pages.firstOrNull()
    ListScreen {
        item { ListHeader { Text(page?.name ?: t("덱", "Deck"), maxLines = 1, overflow = TextOverflow.Ellipsis) } }
        when {
            error != null -> item { Note(error!!, Bad) }
            deck == null -> item { CircularProgressIndicator(Modifier.size(32.dp)) }
            page == null || page.buttons.isEmpty() -> item { Note(t("버튼이 없습니다", "No buttons")) }
            else -> items(page.buttons.chunked(2)) { row ->
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceEvenly) {
                    row.forEach { b ->
                        DeckTile(b) {
                            when (b.kind) {
                                "folder" -> nav.navigate("deck/" + b.page)
                                "page" -> if (b.page != null && pages.any { it.id == b.page }) nav.navigate("deck/" + b.page) else nav.popBackStack()
                                else -> run {
                                    val o = JSONObject(Conn.post("/api/deck/run/" + enc(b.id) + (b.part?.let { "?part=$it" } ?: "")))
                                    if (b.kind == "toggle") load()
                                    o.optString("message").takeIf { it.isNotBlank() && it != "null" }
                                }
                            }
                        }
                    }
                    if (row.size == 1) Spacer(Modifier.width(76.dp))
                }
            }
        }
        // 다른 페이지로 (폴더가 아닌 최상위 페이지들)
        // 폴더로 여는 페이지는 빼고
        val folderPages = pages.flatMap { pg -> pg.buttons.filter { it.kind == "folder" }.mapNotNull { it.page } }.toSet()
        val others = pages.drop(1).filter { it.id !in folderPages }
        if (pageId == null && others.isNotEmpty()) items(others) { p ->
            CompactChip(onClick = { nav.navigate("deck/" + p.id) }, label = { Text(p.name, maxLines = 1, overflow = TextOverflow.Ellipsis) },
                icon = { Icon(Icons.Filled.Layers, null, Modifier.size(ChipDefaults.SmallIconSize)) }, colors = ChipDefaults.secondaryChipColors())
        }
        if (hidden > 0 && pageId == null) item { Note(t("슬라이더 등 ${hidden}개는 태블릿 전용", "Sliders etc. ($hidden) are tablet-only")) }
    }
}

@Composable
fun DeckTile(b: DeckBtn, onClick: () -> Unit) {
    val bg = parseColor(b.color)
    val fg = b.textColor?.let { Color(parseColor(it)) } ?: if (isLight(bg)) Color.Black else Color.White
    Column(Modifier.width(76.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        Box {
            Button(onClick = onClick, modifier = Modifier.size(52.dp), colors = ButtonDefaults.buttonColors(backgroundColor = Color(bg), contentColor = fg)) {
                Icon(deckIcon(b.icon), b.label, Modifier.size(26.dp))
            }
            if (b.kind == "toggle") Box(Modifier.align(Alignment.TopEnd).size(12.dp).background(if (b.on) Good else Color(0x88FFFFFF), CircleShape))
            if (b.kind == "folder") Icon(Icons.Filled.FolderOpen, null, Modifier.align(Alignment.BottomEnd).size(14.dp), tint = Color.White)
        }
        Text(b.label, fontSize = 11.sp, maxLines = 1, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center, modifier = Modifier.fillMaxWidth().padding(top = 2.dp))
    }
}

// ───────────── 미디어 · 볼륨 ─────────────

@OptIn(androidx.wear.compose.foundation.ExperimentalWearFoundationApi::class)
@Composable
fun MediaScreen() {
    var title by remember { mutableStateOf<String?>(null) }
    var artist by remember { mutableStateOf("") }
    var playing by remember { mutableStateOf(false) }
    var level by remember { mutableIntStateOf(-1) }
    var muted by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    val scope = rememberCoroutineScope()
    val run = rememberRunner()
    var pending by remember { mutableStateOf<Int?>(null) }

    suspend fun refresh() {
        try {
            val np = Conn.getJson("/api/media/now")
            if (np.optBoolean("active")) { title = np.optString("title"); artist = np.optString("artist"); playing = np.optBoolean("playing") }
            else { title = ""; artist = ""; playing = false }
            if (pending == null) { val v = Conn.getJson("/api/volume"); level = v.optInt("level", -1); muted = v.optBoolean("muted") }
            error = null
        } catch (e: Exception) { error = e.message }
    }
    LaunchedEffect(Unit) { while (true) { refresh(); delay(2000) } }
    // 볼륨: 크라운 · 버튼으로 바꾼 값을 0.15초 모아서 한 번에 보냄
    LaunchedEffect(pending) {
        val p = pending ?: return@LaunchedEffect
        delay(150)
        try { val v = JSONObject(Conn.post("/api/volume?level=$p")); level = v.optInt("level", p); muted = v.optBoolean("muted") } catch (e: Exception) { error = e.message }
        if (pending == p) pending = null
    }
    fun bump(d: Int) { val base = pending ?: level; if (base < 0) return; val n = (base + d).coerceIn(0, 100); pending = n; level = n }
    fun media(a: String) = run { Conn.post("/api/media/$a"); refresh(); null }

    // 내비게이션 화면이 활성화될 때 포커스를 받는 요청자 (그래야 크라운 이벤트가 옴)
    val focus = rememberActiveFocusRequester()
    var acc by remember { mutableFloatStateOf(0f) }
    Scaffold(timeText = { TimeText() }) {
        Box(
            Modifier.fillMaxSize()
                .onRotaryScrollEvent { e -> acc += e.verticalScrollPixels; val steps = (acc / 60f).toInt(); if (steps != 0) { acc -= steps * 60f; bump(steps) }; true }
                .focusRequester(focus).focusable(),
            contentAlignment = Alignment.Center,
        ) {
            // 오른쪽 테두리: 볼륨
            if (level >= 0) CircularProgressIndicator(
                progress = level / 100f, modifier = Modifier.fillMaxSize().padding(3.dp).graphicsLayer(scaleY = -1f), startAngle = 300f, endAngle = 60f,   // 아래에서 위로 차오름
                indicatorColor = if (muted) MaterialTheme.colors.onSurfaceVariant else Good, trackColor = Color(0x33FFFFFF), strokeWidth = 4.dp,
            )
            Column(Modifier.fillMaxWidth(0.8f).padding(top = 18.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                Text(when { error != null -> error!!; title == null -> "…"; title!!.isEmpty() -> t("재생 중인 미디어 없음", "Nothing playing"); else -> title!! },
                    fontSize = 14.sp, fontWeight = FontWeight.SemiBold, maxLines = if (error != null) 3 else 1, overflow = TextOverflow.Ellipsis,
                    textAlign = TextAlign.Center, color = if (error != null) Bad else Color.White)
                if (artist.isNotBlank() && error == null) Text(artist, fontSize = 11.sp, maxLines = 1, overflow = TextOverflow.Ellipsis, color = MaterialTheme.colors.onSurfaceVariant)
                Spacer(Modifier.height(8.dp))
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    Button(onClick = { media("prev") }, modifier = Modifier.size(ButtonDefaults.SmallButtonSize), colors = ButtonDefaults.secondaryButtonColors()) { Icon(Icons.Filled.SkipPrevious, t("이전", "Previous")) }
                    Button(onClick = { media("playpause") }, modifier = Modifier.size(ButtonDefaults.DefaultButtonSize)) { Icon(if (playing) Icons.Filled.Pause else Icons.Filled.PlayArrow, t("재생/일시정지", "Play/pause"), Modifier.size(28.dp)) }
                    Button(onClick = { media("next") }, modifier = Modifier.size(ButtonDefaults.SmallButtonSize), colors = ButtonDefaults.secondaryButtonColors()) { Icon(Icons.Filled.SkipNext, t("다음", "Next")) }
                }
                Spacer(Modifier.height(8.dp))
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                    Button(onClick = { bump(-5) }, modifier = Modifier.size(ButtonDefaults.ExtraSmallButtonSize), colors = ButtonDefaults.secondaryButtonColors()) { Icon(Icons.Filled.Remove, t("볼륨 내리기", "Volume down"), Modifier.size(16.dp)) }
                    CompactChip(
                        onClick = { scope.launch { try { val v = JSONObject(Conn.post("/api/volume?mute=${!muted}")); muted = v.optBoolean("muted") } catch (e: Exception) { error = e.message } } },
                        label = { Text(if (level < 0) "–" else "$level", fontSize = 12.sp) },
                        icon = { Icon(if (muted) Icons.Filled.VolumeOff else Icons.Filled.VolumeUp, t("음소거", "Mute"), Modifier.size(14.dp), tint = if (muted) Bad else Color.White) },
                        colors = ChipDefaults.secondaryChipColors(), modifier = Modifier.width(66.dp),
                    )
                    Button(onClick = { bump(5) }, modifier = Modifier.size(ButtonDefaults.ExtraSmallButtonSize), colors = ButtonDefaults.secondaryButtonColors()) { Icon(Icons.Filled.Add, t("볼륨 올리기", "Volume up"), Modifier.size(16.dp)) }
                }
            }
        }
    }
}

// ───────────── 사운드보드 ─────────────

@Composable
fun SoundsScreen() {
    var items by remember { mutableStateOf<List<String>?>(null) }
    var error by remember { mutableStateOf<String?>(null) }
    val run = rememberRunner()
    LaunchedEffect(Unit) {
        try {
            val a = Conn.getJson("/api/sounds").optJSONArray("items")
            items = (0 until (a?.length() ?: 0)).mapNotNull { a!!.optJSONObject(it)?.optString("name") }
        } catch (e: Exception) { error = e.message }
    }
    ListScreen {
        item { ListHeader { Text(t("사운드보드", "Sound board")) } }
        item {
            CompactChip(onClick = { run { val n = JSONObject(Conn.post("/api/sounds/stop")).optInt("stopped"); t("${n}개 정지", "Stopped $n") } },
                label = { Text(t("모두 정지", "Stop all")) }, icon = { Icon(Icons.Filled.Stop, null, Modifier.size(ChipDefaults.SmallIconSize)) },
                colors = ChipDefaults.chipColors(backgroundColor = Color(0xFF5A2330)))
        }
        when {
            error != null -> item { Note(error!!, Bad) }
            items == null -> item { CircularProgressIndicator(Modifier.size(32.dp)) }
            items!!.isEmpty() -> item { Note(t("PC 의 문서\\TapDeck\\사운드 폴더에 소리 파일을 넣으세요", "Put sound files in Documents\\TapDeck\\사운드 on the PC")) }
            else -> items(items!!) { name ->
                NavChip(soundTitle(name), Icons.Filled.MusicNote) {
                    run { Conn.post("/api/sounds/play?name=" + enc(name)); null }
                }
            }
        }
    }
}

// ───────────── 빠른 동작 ─────────────

@Composable
fun QuickScreen() {
    val run = rememberRunner()
    var confirm by remember { mutableStateOf<String?>(null) }
    fun power(a: String) = run { JSONObject(Conn.post("/api/power/$a")).optString("message") }
    LaunchedEffect(confirm) { if (confirm != null) { delay(4000); confirm = null } }   // 4초 안에 다시 눌러야 함
    ListScreen {
        item { ListHeader { Text(t("빠른 동작", "Quick actions")) } }
        item { NavChip(t("리플레이 저장", "Save replay"), Icons.Filled.FiberManualRecord, color = Bad) {
            run { JSONObject(Conn.post("/api/action", JSONObject().put("type", "replay").put("op", "save").toString())).optString("message") } } }
        item { NavChip(t("음소거 전환", "Toggle mute"), Icons.Filled.VolumeOff) {
            run { val m = Conn.getJson("/api/volume").optBoolean("muted"); val v = JSONObject(Conn.post("/api/volume?mute=${!m}")); if (v.optBoolean("muted")) t("음소거", "Muted") else t("소리 켬", "Unmuted") } } }
        item { NavChip(t("PC 잠금", "Lock PC"), Icons.Filled.Lock) { power("lock") } }
        item { NavChip(t("모니터 끄기", "Display off"), Icons.Filled.DesktopAccessDisabled) { power("display_off") } }
        item { NavChip(t("절전", "Sleep"), Icons.Filled.Bedtime, secondary = t("두 번 눌러 확인", "Tap twice")) {
            if (confirm == "sleep") { confirm = null; power("sleep") } else confirm = "sleep" } }
        if (confirm != null) item { Note(t("절전하려면 한 번 더 누르세요", "Tap Sleep again to confirm"), Bad) }
    }
}

// ───────────── 연결 ─────────────

@Composable
fun ConnectScreen(nav: NavHostController) {
    val scope = rememberCoroutineScope()
    var phone by remember { mutableStateOf<String?>("…") }
    LaunchedEffect(Unit) { phone = Conn.phoneInfo(); Conn.check() }
    ListScreen {
        item { ListHeader { Text(t("연결", "Connection")) } }
        item { StatusChip(Conn.status) { scope.launch { Conn.check() } } }
        item { Note(t("방식", "Mode")) }
        listOf(
            Mode.AUTO to (t("자동", "Auto") to t("PC 직접, 안 되면 폰", "Direct, then phone")),
            Mode.DIRECT to (t("PC 직접", "Direct to PC") to t("Wi-Fi · 폰 없이", "Wi-Fi, no phone")),
            Mode.PHONE to (t("폰 경유", "Via phone") to t("폰의 TapDeck 앱", "Phone app")),
        ).forEach { (m, l) ->
            item {
                ToggleChip(
                    checked = Conn.mode == m, onCheckedChange = { Conn.changeMode(m); scope.launch { Conn.check() } },
                    label = { Text(l.first, maxLines = 1) }, secondaryLabel = { Text(l.second, maxLines = 1, overflow = TextOverflow.Ellipsis) },
                    toggleControl = { RadioButton(selected = Conn.mode == m) }, modifier = Modifier.fillMaxWidth(),
                )
            }
        }
        item { NavChip(t("PC 찾아 페어링", "Pair a PC"), Icons.Filled.Search) { nav.navigate("scan") } }
        Conn.pc?.let { p ->
            item { NavChip(t("이 PC 잊기", "Forget this PC"), Icons.Filled.LinkOff, secondary = "${p.name} · ${p.address}", color = Bad) { Conn.save(null); scope.launch { Conn.check() } } }
        }
        item {
            Note(when (phone) {
                "…" -> t("폰 확인 중…", "Checking phone…")
                null -> t("폰 경유: 안 됨 (폰에 TapDeck 1.0.6+ 설치 · PC 페어링 필요)", "Via phone: unavailable (needs TapDeck 1.0.6+ paired on the phone)")
                else -> t("폰 경유 가능: ", "Via phone OK: ") + phone
            })
        }
        item { Note("TapDeck Watch " + BuildConfig.VERSION_NAME) }
    }
}

@Composable
fun ScanScreen(nav: NavHostController) {
    var found by remember { mutableStateOf<List<Pc>?>(null) }
    var round by remember { mutableIntStateOf(0) }
    LaunchedEffect(round) { found = null; delay(400); found = Conn.discover() }
    ListScreen {
        item { ListHeader { Text(t("PC 찾기", "Find PC")) } }
        when {
            found == null -> item { CircularProgressIndicator(Modifier.size(32.dp)) }
            found!!.isEmpty() -> item { Note(t("같은 Wi-Fi 에서 TapDeck 이 켜진 PC 가 없습니다", "No TapDeck PC found on this Wi-Fi")) }
            else -> items(found!!) { p -> NavChip(p.name, Icons.Filled.Computer, secondary = "${p.address}:${p.port}") { Pending.pc = p; nav.navigate("pin") } }
        }
        item { NavChip(t("다시 찾기", "Search again"), Icons.Filled.Refresh) { round++ } }
        item { NavChip(t("주소 입력", "Enter address"), Icons.Filled.Dialpad) { nav.navigate("addr") } }
    }
}

/** 페어링할 PC (찾기 → PIN 화면) */
object Pending { var pc: Pc? = null }

@Composable
fun AddrScreen(nav: NavHostController) {
    var busy by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    val scope = rememberCoroutineScope()
    Keypad(
        hint = error ?: t("PC 주소 (IP[:포트])", "PC address (IP[:port])"), hintColor = if (error != null) Bad else null,
        extraKeys = listOf(".", ":"), maxLen = 21, busy = busy,
    ) { text ->
        val host = text.substringBefore(':'); val port = text.substringAfter(':', "48101").toIntOrNull() ?: 48101
        busy = true
        scope.launch {
            try { Pending.pc = Conn.hello(host, port); nav.navigate("pin") { popUpTo("scan") } }
            catch (e: Exception) { error = e.message ?: t("응답 없음", "No answer") }
            busy = false
        }
    }
}

@Composable
fun PinScreen(nav: NavHostController) {
    val p = Pending.pc
    var busy by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    val scope = rememberCoroutineScope()
    val ctx = LocalContext.current
    var attempt by remember { mutableIntStateOf(0) }
    key(attempt) { Keypad(
        hint = error ?: (t("PC 화면의 PIN", "PIN shown on the PC") + (p?.let { " · ${it.name}" } ?: "")), hintColor = if (error != null) Bad else null,
        extraKeys = emptyList(), maxLen = 6, mask = false, busy = busy, autoSubmitAt = 6,
    ) { pin ->
        val target = p ?: return@Keypad
        busy = true
        scope.launch {
            try {
                val saved = Conn.pair(target, pin)
                if (Conn.mode == Mode.PHONE) Conn.changeMode(Mode.AUTO)
                Toast.makeText(ctx, t("${saved.name} 에 연결됨", "Paired with ${saved.name}"), Toast.LENGTH_SHORT).show()
                Conn.check()
                nav.popBackStack("home", inclusive = false)
            } catch (e: Exception) {   // 틀리면 입력을 비우고 다시. PC 문구는 PC 언어라 PIN 오류는 시계 언어로
                error = if (e is ApiError && (e.code == 403 || e.code == 401)) t("PIN 이 맞지 않습니다", "Wrong PIN") else e.message ?: t("실패", "Failed")
                attempt++
            }
            busy = false
        }
    } }
}

/**
 * 원형 · 사각 화면에 들어가는 숫자 키패드: 위에 안내 · 입력값, 5개씩 두 줄 숫자, 아래 줄에 추가 키 · 지우기 · 확인.
 * 키 크기는 화면 폭의 15% (192dp 원형에서 바깥 줄이 테두리에 걸리지 않게).
 */
@Composable
fun Keypad(
    hint: String, hintColor: Color?, extraKeys: List<String>, maxLen: Int, busy: Boolean,
    mask: Boolean = false, autoSubmitAt: Int = 0, onSubmit: (String) -> Unit,
) {
    var text by remember { mutableStateOf("") }
    BoxWithConstraints(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
        val w = minOf(maxWidth, maxHeight)
        val key = w * 0.15f
        val gap = w * 0.02f
        fun press(k: String) {
            if (busy) return
            if (text.length < maxLen) text += k
            if (autoSubmitAt > 0 && text.length == autoSubmitAt) onSubmit(text)
        }
        Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(gap)) {
            Text(hint, fontSize = 11.sp, color = hintColor ?: MaterialTheme.colors.onSurfaceVariant, maxLines = 2, overflow = TextOverflow.Ellipsis,
                textAlign = TextAlign.Center, modifier = Modifier.width(w * 0.66f))
            Box(Modifier.height(w * 0.13f), contentAlignment = Alignment.Center) {
                if (busy) CircularProgressIndicator(Modifier.size(w * 0.11f))
                else Text(if (text.isEmpty()) "—" else if (mask) "•".repeat(text.length) else text, fontSize = if (maxLen > 8) 16.sp else 22.sp,
                    fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.widthIn(max = w * 0.8f))
            }
            listOf(listOf("1", "2", "3", "4", "5"), listOf("6", "7", "8", "9", "0")).forEach { row ->
                Row(horizontalArrangement = Arrangement.spacedBy(gap)) { row.forEach { k -> Key(k, key) { press(k) } } }
            }
            Row(horizontalArrangement = Arrangement.spacedBy(gap)) {
                extraKeys.forEach { k -> Key(k, key) { press(k) } }
                Key("⌫", key, color = ButtonDefaults.secondaryButtonColors()) { if (!busy && text.isNotEmpty()) text = text.dropLast(1) }
                Key("✓", key, color = ButtonDefaults.primaryButtonColors()) { if (!busy && text.isNotEmpty()) onSubmit(text) }
            }
        }
    }
}

@Composable
private fun Key(label: String, size: androidx.compose.ui.unit.Dp, color: ButtonColors = ButtonDefaults.secondaryButtonColors(), onClick: () -> Unit) {
    Button(onClick = onClick, modifier = Modifier.size(size), colors = color, shape = CircleShape) {
        Text(label, fontSize = (size.value * 0.45f).sp, fontWeight = FontWeight.SemiBold)
    }
}

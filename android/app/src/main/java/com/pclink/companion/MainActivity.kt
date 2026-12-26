package com.pclink.companion

import android.content.Context
import android.os.Bundle
import android.view.KeyEvent
import android.view.MotionEvent
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.animation.*
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.systemGestureExclusion
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.zIndex
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.PointerInputScope
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.input.pointer.positionChange
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import com.pclink.companion.net.PcClient
import com.pclink.companion.ui.*
import com.pclink.companion.ui.Text
import kotlin.math.roundToInt

enum class Tab(val label: String, val icon: ImageVector) {
    Deck("덱", Icons.Filled.GridView),
    Remote("리모컨", Icons.Filled.Mouse),
    Monitor("모니터", Icons.Filled.DesktopWindows),
    Mixer("믹서", Icons.Filled.Tune),
    Sound("사운드보드", Icons.Filled.LibraryMusic),
    Wol("WoL", Icons.Filled.PowerSettingsNew),
    Gamepad("게임패드", Icons.Filled.SportsEsports),
    Stats("PC 상태", Icons.Filled.Speed),
    Now("Now 앱", Icons.Filled.Apps),
    Clips("Rewynd", Icons.Filled.VideoLibrary),
    Files("파일", Icons.Filled.SwapHoriz),
    Connect("연결", Icons.Filled.Link),
    Settings("설정", Icons.Filled.Settings)
}

/** 메뉴: 항상 표시 / 플로팅(떠 있는 버튼으로 열기) / 숨기기(가장자리 손잡이로 열기) */
enum class NavMode(val label: String, val icon: ImageVector) {
    Pinned("항상 표시", Icons.Filled.PushPin),
    Floating("플로팅", Icons.Filled.Menu),
    Hidden("숨기기", Icons.Filled.VisibilityOff)
}

/** 메뉴가 나오는 쪽 */
enum class MenuSide(val label: String, val icon: ImageVector) {
    Left("왼쪽", Icons.Filled.KeyboardArrowLeft),
    Right("오른쪽", Icons.Filled.KeyboardArrowRight),
    Top("위", Icons.Filled.KeyboardArrowUp),
    Bottom("아래", Icons.Filled.KeyboardArrowDown);
    val vertical get() = this == Left || this == Right
}

object UiPrefs {
    private lateinit var p: android.content.SharedPreferences
    var navMode by mutableStateOf(NavMode.Pinned)
    var side by mutableStateOf(MenuSide.Left)
    /** 플로팅 버튼 위치 (화면 비율 0..1) */
    var fabX by mutableFloatStateOf(0.02f)
    var fabY by mutableFloatStateOf(0.86f)
    /** 숨김 손잡이 위치 (가장자리를 따라 0..1) */
    var handle by mutableFloatStateOf(0.5f)
    /** 전체 화면 (모니터 화면 등에서 메뉴·상태 표시줄을 숨김) */
    var immersive by mutableStateOf(false)
    fun init(ctx: Context) {
        p = ctx.getSharedPreferences("pclink", Context.MODE_PRIVATE)
        navMode = NavMode.entries.firstOrNull { it.name == p.getString("navMode", null) } ?: NavMode.Pinned
        side = MenuSide.entries.firstOrNull { it.name == p.getString("menuSide", null) } ?: MenuSide.Left
        fabX = p.getFloat("fabX", 0.02f); fabY = p.getFloat("fabY", 0.86f); handle = p.getFloat("handle", 0.5f)
        loadTabs()
    }
    fun setNav(m: NavMode) { navMode = m; p.edit().putString("navMode", m.name).apply() }
    fun changeSide(s: MenuSide) { side = s; p.edit().putString("menuSide", s.name).apply() }
    fun saveFab() { p.edit().putFloat("fabX", fabX).putFloat("fabY", fabY).apply() }
    fun saveHandle() { p.edit().putFloat("handle", handle).apply() }
    fun lastTab(): String? = p.getString("lastTab", null)
    /** 앱이 튕기면 다음 실행은 마지막 탭이 아니라 처음 화면에서 (같은 탭에서 다시 튕기지 않게) */
    fun forgetTabNow() { if (::p.isInitialized) p.edit().remove("lastTab").commit() }
    /** 폰의 화면 방향: auto(돌리는 대로) · portrait · landscape. 태블릿은 늘 가로 */
    fun saveTab(t: Tab) { p.edit().putString("lastTab", t.name).apply() }

    // ── 메뉴 순서 · 숨기기 (메뉴 버튼을 꾹 눌러 바꿈) ──
    /** 메뉴 순서 (전부, 숨긴 것 포함) */
    var tabOrder by mutableStateOf(Tab.entries.toList())
    /** 숨긴 메뉴 ('설정'은 숨길 수 없음 — 다시 보이게 할 곳이 없어짐) */
    var hiddenTabs by mutableStateOf(emptySet<Tab>())
    /** 메뉴 편집 창 열림 */
    var menuEditing by mutableStateOf(false)
    /** 메뉴에 보이는 탭 (순서대로) */
    val menuTabs: List<Tab> get() = tabOrder.filter { it !in hiddenTabs }
    fun canHide(t: Tab) = t != Tab.Settings

    private fun loadTabs() {
        val saved = p.getString("tabOrder", null)?.split(',')?.mapNotNull { n -> Tab.entries.firstOrNull { it.name == n } }?.distinct() ?: emptyList()
        // 새 버전에서 생긴 탭은 기본 순서 자리에 끼워 넣음
        val order = saved.toMutableList()
        Tab.entries.forEachIndexed { i, t -> if (t !in order) order.add(i.coerceAtMost(order.size), t) }
        tabOrder = order
        hiddenTabs = p.getString("tabHidden", "")!!.split(',').mapNotNull { n -> Tab.entries.firstOrNull { it.name == n } }.filter(::canHide).toSet()
    }
    private fun saveTabs() { p.edit().putString("tabOrder", tabOrder.joinToString(",") { it.name }).putString("tabHidden", hiddenTabs.joinToString(",") { it.name }).apply() }
    /** 메뉴에 보이는 것 기준으로 앞(-1)/뒤(+1)로 한 칸 */
    fun moveTab(t: Tab, delta: Int) {
        val vis = menuTabs; val i = vis.indexOf(t); val j = i + delta
        if (i < 0 || j !in vis.indices) return
        val other = vis[j]
        val o = tabOrder.toMutableList(); val a = o.indexOf(t); val b = o.indexOf(other)
        o[a] = other; o[b] = t; tabOrder = o; saveTabs()
    }
    /** 편집 창에서 끌어 옮기기: 전체 목록의 i ↔ j */
    fun swapTabs(i: Int, j: Int) {
        if (i !in tabOrder.indices || j !in tabOrder.indices) return
        val o = tabOrder.toMutableList(); val x = o[i]; o[i] = o[j]; o[j] = x; tabOrder = o
    }
    fun commitTabs() = saveTabs()
    fun setHidden(t: Tab, hide: Boolean) {
        if (hide && !canHide(t)) return
        hiddenTabs = if (hide) hiddenTabs + t else hiddenTabs - t; saveTabs()
    }
    fun resetTabs() { tabOrder = Tab.entries.toList(); hiddenTabs = emptySet(); saveTabs() }
}

class MainActivity : ComponentActivity() {
    private var swallow = false

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState); AfterUpdate.korean = { com.pclink.companion.ui.I18n.t("열기") == "열기" }; AfterUpdate.seen(this)
        // 튕기면 마지막 탭을 잊는다 → 다시 켜도 같은 화면에서 또 튕기지 않음
        val prev = Thread.getDefaultUncaughtExceptionHandler()
        Thread.setDefaultUncaughtExceptionHandler { th, e -> try { UiPrefs.forgetTabNow() } catch (_: Throwable) {}; prev?.uncaughtException(th, e) }
        PcClient.init(applicationContext)
        I18n.init(applicationContext)
        Themes.init(applicationContext)
        UiPrefs.init(applicationContext)
        DisplayPrefs.init(applicationContext)
        MonitorPrefs.init(applicationContext)
        Experiments.init(applicationContext)
        com.pclink.companion.ui.ClaNotiNowLab.start(applicationContext)   // 실험실 'Claude Code 알림'을 켰을 때만 PC 에 물어봄
        ResLimit.init(applicationContext)
        com.pclink.companion.net.UpdateCheck.init(applicationContext)
        devUpdate(intent)
        com.pclink.companion.ui.SetupState.init(applicationContext)
        // adb shell am start -n com.pclink.companion/.MainActivity --ez setup true → 초기 설정 다시 열기 (확인용)
        if (intent?.getBooleanExtra("setup", false) == true) com.pclink.companion.ui.SetupState.open()
        DeckSource.init(applicationContext)
        com.pclink.companion.ui.DrawerPrefs.init(applicationContext)
        // Xiaomi Smart Band 의 DeckNow 요청을 PC 로 대신 보냄 (Mi Fitness 가 있고 AAR 을 넣어 빌드했을 때만)
        com.pclink.companion.watch.BandBridge.start(applicationContext)
        WindowCompat.setDecorFitsSystemWindows(window, false)
        if (FileShare.take(intent)) intent.putExtra("tab", "Files")
        val start = intent?.getStringExtra("tab")?.let { n -> Tab.entries.firstOrNull { it.name.equals(n, true) } }
            ?: UiPrefs.lastTab()?.let { n -> Tab.entries.firstOrNull { it.name == n } }
        setContent { PcTheme { App(start, this) } }
        NowBoot.play(this, savedInstanceState, Themes.cur.dark)
        FreeDroidWarn.korean = { !I18n.en }
        // PC 화면을 보는 중(모니터 탭) · 전체 화면 · 화면 보호기 · 처음 설정에서는 기다림
        FreeDroidWarn.attach(this, savedInstanceState, { com.pclink.companion.ui.warnLook() }, ready = {
            !com.pclink.companion.ui.SetupState.show && !NowBoot.showing && !Idle.saverOn && !UiPrefs.immersive && !DeckSource.expanded && !(PcClient.host != null && UiPrefs.lastTab() == Tab.Monitor.name)
        })
    }

    // 다른 앱에 있다가(또는 화면이 꺼졌다가) 돌아오면 보호기 시간을 처음부터 다시 센다.
    // 안 하면 마지막 터치가 오래전이라 돌아오자마자 보호기가 뜬다.
    override fun onResume() {
        super.onResume()
        Idle.lastTouch = System.currentTimeMillis()
        Idle.saverOn = false
        com.pclink.companion.ui.LabSys.onResume(this)   // 실험실 'Wi-Fi 지연 줄이기' (켰을 때만)
    }

    override fun onPause() {
        com.pclink.companion.ui.LabSys.onPause()
        super.onPause()
    }

    override fun onNewIntent(intent: android.content.Intent) {
        super.onNewIntent(intent); FreeDroidWarn.newIntent(this, intent)
        setIntent(intent)
        if (FileShare.take(intent)) FileShare.openTab = "Files"
        else intent.getStringExtra("tab")?.let { FileShare.openTab = it }
        devUpdate(intent)
    }

    /** 개발용: adb shell am start -n com.pclink.companion/.MainActivity --es dev_update_as 1.0.0
     *  → 지금 버전을 1.0.0 으로 여기고 바로 확인 (새 버전 알림 카드 · 받아서 설치 시험) */
    private fun devUpdate(i: android.content.Intent?) {
        val v = i?.getStringExtra("dev_update_as") ?: return
        com.pclink.companion.net.UpdateCheck.devCurrent = v
        com.pclink.companion.net.UpdateCheck.checkRequest++
    }

    /** 터치마다 화면 보호기 타이머를 되돌린다. 보호기가 켜져 있으면 그 터치는 깨우기만 하고 앱에 보내지 않는다. */
    override fun dispatchTouchEvent(ev: MotionEvent): Boolean {
        if (ev.actionMasked == MotionEvent.ACTION_DOWN) { if (Idle.touch()) { swallow = true; return true } }
        else Idle.lastTouch = System.currentTimeMillis()
        if (swallow) { if (ev.actionMasked == MotionEvent.ACTION_UP || ev.actionMasked == MotionEvent.ACTION_CANCEL) swallow = false; return true }
        return super.dispatchTouchEvent(ev)
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        if (event.action == KeyEvent.ACTION_DOWN && Idle.touch()) return true
        return super.dispatchKeyEvent(event)
    }

    override fun dispatchGenericMotionEvent(ev: MotionEvent): Boolean {
        Idle.lastTouch = System.currentTimeMillis()
        return super.dispatchGenericMotionEvent(ev)
    }
}

@Composable
fun App(startTab: Tab?, activity: ComponentActivity) {
    var tab by remember { mutableStateOf(if (PcClient.host == null) Tab.Connect else startTab ?: Tab.Deck) }
    var hostName by remember { mutableStateOf(PcClient.host?.name) }
    val toaster = remember { Toaster() }
    val wide = LocalConfiguration.current.screenWidthDp >= 600
    var overlayOpen by remember { mutableStateOf(false) }
    val t = Themes.cur
    val immersive = UiPrefs.immersive || Idle.saverOn
    // 덱 크게 보기: 상태·내비게이션 막대도 숨겨 넓게 (메뉴 버튼은 그대로)
    // 성능 탭 대시보드도 같은 전체 화면
    val deckBig = (DeckSource.expanded && tab == Tab.Deck) || (com.pclink.companion.ui.DashState.on && tab == Tab.Stats)
    LaunchedEffect(tab) { UiPrefs.saveTab(tab) }
    // 다른 앱에서 '공유 → TapDeck' 로 들어오면 파일 탭으로
    LaunchedEffect(FileShare.openTab) {
        FileShare.openTab?.let { n -> FileShare.openTab = null; Tab.entries.firstOrNull { it.name.equals(n, true) }?.let { if (PcClient.host != null || it == Tab.Settings || it == Tab.Wol) tab = it } }
    }
    DisplayEffects(activity, onMonitor = tab == Tab.Monitor)

    // 상태 표시줄 색 · 아이콘 밝기 · 전체 화면
    SideEffect {
        val w = activity.window
        @Suppress("DEPRECATION")
        run { w.statusBarColor = t.window.toArgb(); w.navigationBarColor = t.window.toArgb() }
        val c = WindowCompat.getInsetsController(w, w.decorView)
        c.isAppearanceLightStatusBars = !t.dark; c.isAppearanceLightNavigationBars = !t.dark
        if (immersive || deckBig) {
            c.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            c.hide(WindowInsetsCompat.Type.systemBars())
        } else c.show(WindowInsetsCompat.Type.systemBars())
    }
    ResLimitWatcher(activity)
    // 업데이트 확인: 켤 때 하루 한 번 (조금 뒤에 · 시작을 느리게 하지 않게). 개발용 요청이면 바로
    val appCtx = activity.applicationContext
    LaunchedEffect(com.pclink.companion.net.UpdateCheck.checkRequest) {
        val force = com.pclink.companion.net.UpdateCheck.checkRequest > 0
        if (!force) kotlinx.coroutines.delay(5_000)
        com.pclink.companion.net.UpdateCheck.autoCheck(appCtx, force)
    }
    // PC 의 DeckNow 와 버전 맞춤: 연결된 PC 가 바뀌면 바로, 아니면 2분마다 (PC 를 업데이트하면 안내가 사라지게)
    LaunchedEffect(Unit) {
        var lastId: String? = null; var lastAt = 0L
        while (true) {
            val h = PcClient.host
            val now = System.currentTimeMillis()
            if (h == null) { lastId = null; com.pclink.companion.net.VersionMatch.pc = null }
            else if (h.id != lastId || now - lastAt > (if (com.pclink.companion.net.VersionMatch.pc == null) 15_000L else 120_000L)) {
                if (h.id != lastId) com.pclink.companion.net.VersionMatch.pc = null
                lastId = h.id; lastAt = now
                com.pclink.companion.net.VersionMatch.refresh()
            }
            kotlinx.coroutines.delay(5_000)
        }
    }
    // 이 기기의 밝은/어두운 모드
    val sysDark = androidx.compose.foundation.isSystemInDarkTheme()
    SideEffect { if (Themes.systemDark != sysDark) Themes.systemDark = sysDark }
    // PC 테마 따라가기 (PC 가 Windows 모드를 따라 바뀌어도 맞추도록 30초마다 확인)
    LaunchedEffect(Themes.followPc, PcClient.host) {
        while (Themes.followPc && PcClient.host != null) {
            try {
                val j = PcClient.getJson("/api/theme")
                val name = j.optString("active").ifEmpty { j.optString("name") }
                if (name.isNotEmpty() && name != Themes.base.name) Themes.set(Themes.get(name))
            } catch (_: Exception) {}
            kotlinx.coroutines.delay(30_000)
        }
    }

    val select: (Tab) -> Unit = { tab = it; overlayOpen = false }
    val onConnected = { hostName = PcClient.host?.name; tab = Tab.Deck }
    // 번인 방지 이동은 전체 화면(PC 화면 보기) 중엔 끈다: 화면이 몇 픽셀 밀려 가장자리가 잘려 보였다
    val burn = rememberBurnInShift()
    val shift = if (UiPrefs.immersive) IntOffset.Zero else burn

    CompositionLocalProvider(LocalToaster provides toaster) {
        Surface(color = Bg, modifier = Modifier.fillMaxSize()) {
            Box(Modifier.fillMaxSize().then(if (immersive || deckBig) Modifier else Modifier.systemBarsPadding()).imePadding().offset { shift }) {   // 화상 키보드가 뜨면 그만큼 줄어 적는 칸과 단추가 가려지지 않게
                // 붙박이 메뉴: 전체 화면일 때는 메뉴만 숨기고 화면 구조는 그대로 둔다.
                // (구조가 바뀌면 탭 화면이 통째로 새로 만들어져, 미니 모니터의 전체 화면이 바로 풀리고
                //  모니터 목록 요청이 취소되어 'PC 정보를 가져오지 못했습니다' 가 떴다)
                val pinned = UiPrefs.navMode == NavMode.Pinned
                val showPin = !UiPrefs.immersive
                // 좁은 화면(휴대폰 세로)에서 붙박이 메뉴는 아래 막대로
                val pinSide = if (!wide && UiPrefs.side.vertical) MenuSide.Bottom else UiPrefs.side
                val content: @Composable (Modifier) -> Unit = { m -> Box(m) { Content(tab, onConnected) { n -> Tab.entries.firstOrNull { it.name == n }?.let(select) } } }
                if (pinned) when (pinSide) {
                    MenuSide.Left -> Row(Modifier.fillMaxSize()) { if (showPin) SideMenu(tab, hostName, select, Modifier.fillMaxHeight()); content(Modifier.weight(1f).fillMaxHeight()) }
                    MenuSide.Right -> Row(Modifier.fillMaxSize()) { content(Modifier.weight(1f).fillMaxHeight()); if (showPin) SideMenu(tab, hostName, select, Modifier.fillMaxHeight()) }
                    MenuSide.Top -> Column(Modifier.fillMaxSize()) { if (showPin) BarMenu(tab, hostName, select, Modifier.fillMaxWidth()); content(Modifier.weight(1f).fillMaxWidth()) }
                    MenuSide.Bottom -> Column(Modifier.fillMaxSize()) { content(Modifier.weight(1f).fillMaxWidth()); if (showPin) BarMenu(tab, hostName, select, Modifier.fillMaxWidth()) }
                } else content(Modifier.fillMaxSize())

                if (!pinned && !UiPrefs.immersive) {
                    val side = UiPrefs.side
                    if (UiPrefs.navMode == NavMode.Floating) FloatingMenuButton(tab) { overlayOpen = true }
                    if (UiPrefs.navMode == NavMode.Hidden && !overlayOpen) EdgeHandle(side) { overlayOpen = true }
                    AnimatedVisibility(overlayOpen, enter = fadeIn(), exit = fadeOut()) {
                        Box(Modifier.fillMaxSize().background(Color.Black.copy(alpha = 0.35f)).clickable(remember { MutableInteractionSource() }, null) { overlayOpen = false })
                    }
                    val (enter, exit) = when (side) {
                        MenuSide.Left -> slideInHorizontally { -it } to slideOutHorizontally { -it }
                        MenuSide.Right -> slideInHorizontally { it } to slideOutHorizontally { it }
                        MenuSide.Top -> slideInVertically { -it } to slideOutVertically { -it }
                        MenuSide.Bottom -> slideInVertically { it } to slideOutVertically { it }
                    }
                    val align = when (side) { MenuSide.Left -> Alignment.CenterStart; MenuSide.Right -> Alignment.CenterEnd; MenuSide.Top -> Alignment.TopCenter; MenuSide.Bottom -> Alignment.BottomCenter }
                    AnimatedVisibility(overlayOpen, enter = enter, exit = exit, modifier = Modifier.align(align)) {
                        val m = Modifier.padding(10.dp).shadow(18.dp, RoundedCornerShape(t.cardRadius)).clip(RoundedCornerShape(t.cardRadius))
                        if (side.vertical) SideMenu(tab, hostName, select, m.fillMaxHeight())
                        else BarMenu(tab, hostName, select, m.fillMaxWidth())
                    }
                }
                // 미니 모니터 '작은 창': 다른 탭 위에도 떠 있음
                if (MonitorPrefs.mode == ViewMode.Small && tab != Tab.Monitor && PcClient.host != null && !UiPrefs.immersive)
                    FloatingMonitor(onExpand = { select(Tab.Monitor) })
                // 덱 서랍: 다른 화면을 떠나지 않고 덱을 꺼내 쓰기 (메뉴가 오른쪽에 있으면 왼쪽에서)
                if (PcClient.host != null && tab !in setOf(Tab.Deck, Tab.Connect, Tab.Settings, Tab.Wol) && !Idle.saverOn && !com.pclink.companion.ui.SetupState.show) DeckDrawer(UiPrefs.side != MenuSide.Right)
                // 처음 실행: 초기 설정 (언어 · 테마 · 메뉴 · PC 연결)
                if (com.pclink.companion.ui.SetupState.show) com.pclink.companion.ui.SetupWizard(onConnected)
                if (UiPrefs.menuEditing) MenuEditDialog { UiPrefs.menuEditing = false }
                // 새 버전 알림 카드 (초기 설정 · 전체 화면 중에는 숨김 → 끝나면 보임)
                if (!com.pclink.companion.ui.SetupState.show && !immersive) com.pclink.companion.ui.TopNotices(Modifier.align(Alignment.TopCenter))
                toaster.Host(Modifier.align(Alignment.BottomCenter))
            }
            if (Idle.saverOn) ScreenSaver()
        }
    }
}

/** 메뉴 맨 위(PC 이름)를 누르면 나오는 빠른 설정: 표시 방식 · 위치 · (수동이면) 밝기 */
@Composable
private fun MenuOptions(open: Boolean, onDismiss: () -> Unit) {
    DropdownMenu(open, onDismiss) {
        Text("메뉴 표시 방식", fontSize = 12.sp, color = TextSub, modifier = Modifier.padding(horizontal = 14.dp, vertical = 4.dp))
        NavMode.entries.forEach { m ->
            DropdownMenuItem(text = { Text(m.label) }, leadingIcon = { Icon(m.icon, null) },
                trailingIcon = { if (UiPrefs.navMode == m) Icon(Icons.Filled.Check, null, tint = Accent) },
                onClick = { UiPrefs.setNav(m); onDismiss() })
        }
        DropdownMenuItem(text = { Text("메뉴 편집 (순서 · 숨기기)") }, leadingIcon = { Icon(Icons.Filled.Edit, null) },
            onClick = { UiPrefs.menuEditing = true; onDismiss() })
        HorizontalDivider()
        Text("메뉴 위치", fontSize = 12.sp, color = TextSub, modifier = Modifier.padding(horizontal = 14.dp, vertical = 4.dp))
        Row(Modifier.padding(horizontal = 10.dp), horizontalArrangement = Arrangement.spacedBy(4.dp)) {
            MenuSide.entries.forEach { s ->
                FilterChip(UiPrefs.side == s, { UiPrefs.changeSide(s); onDismiss() }, label = { Text(s.label, fontSize = 12.sp) })
            }
        }
        if (DisplayPrefs.brightMode == BrightMode.Manual) {
            HorizontalDivider(Modifier.padding(top = 6.dp))
            Row(Modifier.width(280.dp).padding(horizontal = 14.dp), verticalAlignment = Alignment.CenterVertically) {
                Icon(Icons.Filled.BrightnessMedium, "밝기", tint = TextSub)
                Slider(DisplayPrefs.brightness, { DisplayPrefs.brightness = it }, valueRange = 0.02f..1f,
                    onValueChangeFinished = { DisplayPrefs.save() }, modifier = Modifier.padding(start = 8.dp).weight(1f))
            }
        }
    }
}

@Composable
private fun MenuHeader(hostName: String?, compact: Boolean) {
    val t = Themes.cur
    var menu by remember { mutableStateOf(false) }
    Box {
        val inner: @Composable () -> Unit = {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Icon(Icons.Filled.Computer, null, tint = if (t.chrome == Chrome.XP) Color.White else t.accent, modifier = Modifier.size(24.dp))
                Icon(UiPrefs.navMode.icon, "메뉴 설정", tint = t.sidebarText.copy(alpha = 0.7f), modifier = Modifier.padding(start = 4.dp).size(14.dp))
            }
            Text(hostName ?: "연결 안 됨", fontSize = 10.sp, color = t.sidebarText, maxLines = 1, modifier = Modifier.widthIn(max = 80.dp))
        }
        Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
            modifier = Modifier.then(if (compact) Modifier.width(84.dp).fillMaxHeight() else Modifier.height(66.dp))
                .clip(RoundedCornerShape(10.dp)).clickable { menu = true }.padding(4.dp)) { inner() }
        MenuOptions(menu) { menu = false }
    }
}

@Composable
private fun SideMenu(tab: Tab, hostName: String?, select: (Tab) -> Unit, modifier: Modifier) {
    val t = Themes.cur
    BoxWithConstraints(modifier.width(92.dp).background(SidebarBrush)) {
        // 메뉴 10개가 화면 높이에 다 들어가게 칸 높이를 맞춘다 (너무 낮으면 스크롤)
        val tabs = UiPrefs.menuTabs
        val itemH = ((maxHeight - 74.dp) / tabs.size.coerceAtLeast(1)).coerceIn(if (maxHeight < 480.dp) 40.dp else 44.dp, 68.dp)   // 폰 가로: 조금 더 낮게
        Column(
            Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(vertical = 4.dp),
            horizontalAlignment = Alignment.CenterHorizontally
        ) {
            MenuHeader(hostName, compact = false)
            tabs.forEach { e -> key(e) {
                val sel = tab == e
                MenuItemBox(e, vertical = true, select = select,
                    modifier = Modifier.height(itemH).padding(horizontal = 6.dp, vertical = 2.dp).fillMaxWidth()
                        .clip(RoundedCornerShape(if (t.chrome == Chrome.Win10) 0.dp else 12.dp))
                        .background(if (sel) t.sidebarSel else Color.Transparent)
                ) {
                    Icon(e.icon, e.label, tint = if (sel) t.sidebarSelText else t.sidebarText, modifier = Modifier.size(if (itemH < 54.dp) 20.dp else 24.dp))
                    Text(e.label, fontSize = 11.sp, lineHeight = 13.sp, color = if (sel) t.sidebarSelText else t.sidebarText, fontWeight = if (sel) FontWeight.Bold else FontWeight.Normal, maxLines = 1)
                }
            } }
        }
    }
}

/** 위·아래 가로 메뉴 막대 */
@Composable
private fun BarMenu(tab: Tab, hostName: String?, select: (Tab) -> Unit, modifier: Modifier) {
    val t = Themes.cur
    BoxWithConstraints(modifier.height(64.dp).background(SidebarBrush)) {
        // 세로 화면처럼 좁으면 칸을 줄여 모든 탭이 스크롤 없이 보이게 (글자도 조금 작게)
        val tabs = UiPrefs.menuTabs
        val itemW = ((maxWidth - 92.dp) / tabs.size.coerceAtLeast(1)).coerceIn(46.dp, 120.dp)
        val small = itemW < 64.dp
        Row(Modifier.fillMaxSize().padding(horizontal = 4.dp, vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
            MenuHeader(hostName, compact = true)
            Row(Modifier.weight(1f).horizontalScroll(rememberScrollState())) {
                tabs.forEach { e -> key(e) {
                    val sel = tab == e
                    MenuItemBox(e, vertical = false, select = select,
                        modifier = Modifier.width(itemW).fillMaxHeight().padding(horizontal = 2.dp)
                            .clip(RoundedCornerShape(if (t.chrome == Chrome.Win10) 0.dp else 12.dp))
                            .background(if (sel) t.sidebarSel else Color.Transparent)
                    ) {
                        Icon(e.icon, e.label, tint = if (sel) t.sidebarSelText else t.sidebarText, modifier = Modifier.size(if (small) 20.dp else 22.dp))
                        Text(e.label, fontSize = if (small) 9.5.sp else 11.sp, color = if (sel) t.sidebarSelText else t.sidebarText, fontWeight = if (sel) FontWeight.Bold else FontWeight.Normal, maxLines = 1, softWrap = false)
                    }
                } }
            }
        }
    }
}

/**
 * 메뉴 버튼 하나: 누르면 이동, 꾹 누르면 그 자리에서 작은 메뉴 (앞/뒤로 옮기기 · 숨기기 · 메뉴 편집).
 * vertical: 세로 메뉴(위/아래로) · 가로 막대(왼쪽/오른쪽으로)
 */
@OptIn(androidx.compose.foundation.ExperimentalFoundationApi::class)
@Composable
private fun MenuItemBox(e: Tab, vertical: Boolean, select: (Tab) -> Unit, modifier: Modifier, content: @Composable ColumnScope.() -> Unit) {
    var open by remember { mutableStateOf(false) }
    val haptic = LocalHapticFeedback.current
    Box {
        Column(
            horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
            modifier = modifier.combinedClickable(onClick = { select(e) }, onLongClick = { haptic.performHapticFeedback(HapticFeedbackType.LongPress); open = true }),
            content = content
        )
        DropdownMenu(open, { open = false }) {
            val vis = UiPrefs.menuTabs; val i = vis.indexOf(e)
            Text(e.label, fontSize = 12.sp, color = TextSub, modifier = Modifier.padding(horizontal = 14.dp, vertical = 4.dp))
            DropdownMenuItem(text = { Text(if (vertical) "위로 옮기기" else "왼쪽으로 옮기기") }, enabled = i > 0,
                leadingIcon = { Icon(if (vertical) Icons.Filled.KeyboardArrowUp else Icons.Filled.KeyboardArrowLeft, null) },
                onClick = { UiPrefs.moveTab(e, -1) })   // 열어 둔 채로 여러 번 옮길 수 있게
            DropdownMenuItem(text = { Text(if (vertical) "아래로 옮기기" else "오른쪽으로 옮기기") }, enabled = i in 0 until vis.lastIndex,
                leadingIcon = { Icon(if (vertical) Icons.Filled.KeyboardArrowDown else Icons.Filled.KeyboardArrowRight, null) },
                onClick = { UiPrefs.moveTab(e, +1) })
            DropdownMenuItem(text = { Text(if (UiPrefs.canHide(e)) "이 메뉴 숨기기" else "설정은 숨길 수 없습니다") }, enabled = UiPrefs.canHide(e),
                leadingIcon = { Icon(Icons.Filled.VisibilityOff, null) },
                onClick = { UiPrefs.setHidden(e, true); open = false })
            HorizontalDivider()
            DropdownMenuItem(text = { Text("메뉴 편집 (순서 · 숨긴 메뉴 보이기)") }, leadingIcon = { Icon(Icons.Filled.Edit, null) },
                onClick = { open = false; UiPrefs.menuEditing = true })
        }
    }
}

/** 메뉴 편집: 손잡이를 끌거나 화살표로 순서 바꾸기 · 눈 아이콘으로 보이기/숨기기 · 기본값 */
@Composable
fun MenuEditDialog(onDismiss: () -> Unit) {
    val rowH = 52.dp
    val rowPx = with(LocalDensity.current) { rowH.toPx() }
    var dragTab by remember { mutableStateOf<Tab?>(null) }
    var dragDy by remember { mutableFloatStateOf(0f) }
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text("메뉴 편집") },
        text = {
            Column {
                Text("손잡이(≡)를 끌거나 화살표로 순서를 바꾸고, 눈 아이콘으로 메뉴를 숨기거나 다시 보이게 합니다. 메뉴 버튼을 꾹 눌러도 바로 바꿀 수 있습니다.",
                    color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(bottom = 8.dp))
                Column(Modifier.heightIn(max = 520.dp).verticalScroll(rememberScrollState())) {
                    UiPrefs.tabOrder.forEachIndexed { idx, e ->
                        key(e) {
                            val hidden = e in UiPrefs.hiddenTabs
                            val dragging = dragTab == e
                            Row(
                                Modifier.fillMaxWidth().height(rowH)
                                    .zIndex(if (dragging) 1f else 0f)
                                    .graphicsLayer { translationY = if (dragging) dragDy else 0f }
                                    .background(if (dragging) Surface2 else Color.Transparent, RoundedCornerShape(10.dp)),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Icon(Icons.Filled.DragHandle, "끌어서 옮기기", tint = TextSub,
                                    modifier = Modifier.padding(horizontal = 4.dp).size(28.dp).pointerInput(e) {
                                        detectDragGestures(
                                            onDragStart = { dragTab = e; dragDy = 0f },
                                            onDragEnd = { dragTab = null; dragDy = 0f; UiPrefs.commitTabs() },
                                            onDragCancel = { dragTab = null; dragDy = 0f; UiPrefs.commitTabs() }
                                        ) { ch, d ->
                                            ch.consume(); dragDy += d.y
                                            val i = UiPrefs.tabOrder.indexOf(e)
                                            if (dragDy > rowPx / 2 && i < UiPrefs.tabOrder.lastIndex) { UiPrefs.swapTabs(i, i + 1); dragDy -= rowPx }
                                            else if (dragDy < -rowPx / 2 && i > 0) { UiPrefs.swapTabs(i, i - 1); dragDy += rowPx }
                                        }
                                    })
                                Icon(e.icon, null, tint = if (hidden) TextSub.copy(alpha = 0.5f) else Accent, modifier = Modifier.padding(horizontal = 6.dp))
                                Text(e.label, color = if (hidden) TextSub else TextMain, modifier = Modifier.weight(1f), maxLines = 1)
                                IconButton(onClick = { UiPrefs.swapTabs(idx, idx - 1); UiPrefs.commitTabs() }, enabled = idx > 0) { Icon(Icons.Filled.KeyboardArrowUp, "위로") }
                                IconButton(onClick = { UiPrefs.swapTabs(idx, idx + 1); UiPrefs.commitTabs() }, enabled = idx < UiPrefs.tabOrder.lastIndex) { Icon(Icons.Filled.KeyboardArrowDown, "아래로") }
                                IconButton(onClick = { UiPrefs.setHidden(e, !hidden) }, enabled = UiPrefs.canHide(e)) {
                                    Icon(if (hidden) Icons.Filled.VisibilityOff else Icons.Filled.Visibility, if (hidden) "보이기" else "숨기기", tint = if (hidden || !UiPrefs.canHide(e)) TextSub.copy(alpha = if (UiPrefs.canHide(e)) 1f else 0.4f) else Accent)
                                }
                            }
                        }
                    }
                }
            }
        },
        confirmButton = { Button(onClick = onDismiss) { Text("완료") } },
        dismissButton = { TextButton(onClick = { UiPrefs.resetTabs() }) { Text("기본값으로") } }
    )
}

/**
 * 누르기 = onTap, 밀기 = onSwipe, 꾹 누른 뒤 끌기 = onDrag (위치 옮기기).
 * 꾹 누름은 시스템 길게 누름 시간(약 0.4초)을 쓴다.
 */
private suspend fun PointerInputScope.tapSwipeOrLongDrag(
    onTap: () -> Unit, onSwipe: (Offset) -> Unit, onLongStart: () -> Unit, onDrag: (Offset) -> Unit, onDragEnd: () -> Unit
) = awaitEachGesture {
    val down = awaitFirstDown(requireUnconsumed = false)
    var total = Offset.Zero
    val res = withTimeoutOrNull(viewConfiguration.longPressTimeoutMillis) {
        while (true) {
            val ev = awaitPointerEvent()
            val c = ev.changes.firstOrNull { it.id == down.id } ?: return@withTimeoutOrNull "up"
            if (!c.pressed) return@withTimeoutOrNull "up"
            total += c.positionChange()
            if (total.getDistance() > viewConfiguration.touchSlop) return@withTimeoutOrNull "swipe"
        }
        @Suppress("UNREACHABLE_CODE") "up"
    }
    when (res) {
        "up" -> onTap()
        "swipe" -> onSwipe(total)
        null -> {
            onLongStart()
            while (true) {
                val ev = awaitPointerEvent()
                val c = ev.changes.firstOrNull { it.id == down.id } ?: break
                if (!c.pressed) break
                onDrag(c.positionChange()); c.consume()
            }
            onDragEnd()
        }
    }
}

/** 플로팅 메뉴 버튼: 누르면 메뉴, 꾹 눌러 끌면 위치 옮기기 (저장됨) */
@Composable
private fun BoxScope.FloatingMenuButton(tab: Tab, onClick: () -> Unit) {
    val t = Themes.cur
    val haptic = LocalHapticFeedback.current
    var dragging by remember { mutableStateOf(false) }
    BoxWithConstraints(Modifier.matchParentSize()) {
        val d = LocalDensity.current
        val size = 52.dp
        val wPx = with(d) { (maxWidth - size).toPx() }.coerceAtLeast(1f)
        val hPx = with(d) { (maxHeight - size).toPx() }.coerceAtLeast(1f)
        Box(
            Modifier.offset { IntOffset((UiPrefs.fabX * wPx).roundToInt(), (UiPrefs.fabY * hPx).roundToInt()) }
                .padding(4.dp).scale(if (dragging) 1.15f else 1f).alpha(if (dragging) 1f else 0.88f)
                .size(size - 8.dp).shadow(8.dp, CircleShape).clip(CircleShape).background(t.accent)
                .pointerInput(wPx, hPx) {
                    tapSwipeOrLongDrag(
                        onTap = onClick, onSwipe = { },
                        onLongStart = { dragging = true; haptic.performHapticFeedback(HapticFeedbackType.LongPress) },
                        onDrag = { o -> UiPrefs.fabX = (UiPrefs.fabX + o.x / wPx).coerceIn(0f, 1f); UiPrefs.fabY = (UiPrefs.fabY + o.y / hPx).coerceIn(0f, 1f) },
                        onDragEnd = { dragging = false; UiPrefs.saveFab() })
                },
            contentAlignment = Alignment.Center
        ) { Icon(if (dragging) Icons.Filled.OpenWith else tab.icon, "메뉴 (꾹 눌러 옮기기)", tint = t.accentText) }
    }
}

/**
 * 숨김 모드 손잡이. 가장자리에 붙은 작은 탭을 누르거나 안쪽으로 밀면 메뉴가 열린다.
 * 왼쪽·오른쪽은 안드로이드 '뒤로' 제스처와 겹치지 않게 systemGestureExclusion 으로 손잡이 영역만 제외한다.
 * 꾹 눌러 끌면 가장자리를 따라 위치를 옮길 수 있다.
 */
@Composable
private fun BoxScope.EdgeHandle(side: MenuSide, open: () -> Unit) {
    val t = Themes.cur
    val haptic = LocalHapticFeedback.current
    var dragging by remember { mutableStateOf(false) }
    BoxWithConstraints(Modifier.matchParentSize()) {
        val d = LocalDensity.current
        val long = 96.dp; val thick = 22.dp
        val travel = with(d) { ((if (side.vertical) maxHeight else maxWidth) - long).toPx() }.coerceAtLeast(1f)
        val along = (UiPrefs.handle * travel).roundToInt()
        val (w, h) = if (side.vertical) thick to long else long to thick
        val align = when (side) { MenuSide.Left -> Alignment.TopStart; MenuSide.Right -> Alignment.TopEnd; MenuSide.Top -> Alignment.TopStart; MenuSide.Bottom -> Alignment.BottomStart }
        Box(
            Modifier.align(align)
                .offset { if (side.vertical) IntOffset(0, along) else IntOffset(along, 0) }
                .size(w, h)
                .systemGestureExclusion()
                .pointerInput(side, travel) {
                    tapSwipeOrLongDrag(
                        onTap = open,
                        onSwipe = { o ->
                            val inward = when (side) { MenuSide.Left -> o.x > 0; MenuSide.Right -> o.x < 0; MenuSide.Top -> o.y > 0; MenuSide.Bottom -> o.y < 0 }
                            if (inward) open()
                        },
                        onLongStart = { dragging = true; haptic.performHapticFeedback(HapticFeedbackType.LongPress) },
                        onDrag = { o -> UiPrefs.handle = (UiPrefs.handle + (if (side.vertical) o.y else o.x) / travel).coerceIn(0f, 1f) },
                        onDragEnd = { dragging = false; UiPrefs.saveHandle() })
                },
            contentAlignment = when (side) { MenuSide.Left -> Alignment.CenterStart; MenuSide.Right -> Alignment.CenterEnd; MenuSide.Top -> Alignment.TopCenter; MenuSide.Bottom -> Alignment.BottomCenter }
        ) {
            val pill = if (side.vertical) Modifier.width(if (dragging) 10.dp else 7.dp).height(64.dp) else Modifier.height(if (dragging) 10.dp else 7.dp).width(64.dp)
            val r = RoundedCornerShape(50)
            Box(pill.padding(when (side) { MenuSide.Left -> PaddingValues(start = 2.dp); MenuSide.Right -> PaddingValues(end = 2.dp); MenuSide.Top -> PaddingValues(top = 2.dp); MenuSide.Bottom -> PaddingValues(bottom = 2.dp) })
                .clip(r).background(t.accent.copy(alpha = if (dragging) 0.95f else 0.6f)))
        }
    }
}

@Composable
private fun Content(tab: Tab, onConnected: () -> Unit, openTab: (String) -> Unit) {
    // WoL 은 PC 가 꺼져 있을 때 쓰는 탭이라 연결 전에도 열림 (PC 를 고르지 않았으면 그 안에서 안내)
    if (tab != Tab.Connect && tab != Tab.Settings && tab != Tab.Wol && PcClient.host == null) {
        Box(Modifier.fillMaxSize().background(Bg), contentAlignment = Alignment.Center) {
            Text("먼저 '연결' 탭에서 PC를 연결하세요.", color = TextSub)
        }
        return
    }
    when (tab) {
        Tab.Connect -> ConnectScreen(onConnected)
        Tab.Deck -> DeckScreen()
        Tab.Remote -> RemoteScreen()
        Tab.Monitor -> MonitorScreen(openTab)
        Tab.Mixer -> MixerScreen()
        Tab.Sound -> SoundScreen()
        Tab.Wol -> WolScreen()
        Tab.Gamepad -> GamepadScreen()
        Tab.Stats -> StatsScreen()
        Tab.Now -> NowAppsScreen()
        Tab.Clips -> ClipsScreen()
        Tab.Files -> FilesScreen()
        Tab.Settings -> SettingsScreen()
    }
}

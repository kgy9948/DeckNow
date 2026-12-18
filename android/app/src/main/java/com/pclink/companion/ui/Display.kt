package com.pclink.companion.ui

import android.app.Activity
import android.content.Context
import android.graphics.Bitmap
import android.view.WindowManager
import androidx.compose.animation.core.*
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import com.pclink.companion.ui.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.delay
import org.json.JSONObject
import java.util.Calendar
import kotlin.math.*

/* ─────────────────────────────────────────────────────────────
 *  화면 설정: 밝기 · 화면 켜짐 · 화면 보호기 · 번인 방지
 * ───────────────────────────────────────────────────────────── */

enum class BrightMode(val label: String, val desc: String) {
    Auto("자동", "이 기기(안드로이드)의 밝기 설정을 그대로 따릅니다. 자동 밝기가 켜져 있으면 주변 밝기에 맞춰집니다."),
    Fixed("고정", "아래에서 고른 밝기로 항상 고정합니다. 다른 곳에서는 바꿀 수 없습니다."),
    Manual("수동", "메뉴 맨 위(PC 이름)를 누르면 나오는 밝기 막대로 언제든 바로 조절합니다.")
}

enum class ScreenMode(val label: String, val desc: String) {
    KeepOn("항상 켜짐", "DeckNow 를 보는 동안 화면이 꺼지지 않습니다."),
    System("시스템 따름", "이 기기의 화면 자동 꺼짐 시간을 그대로 따릅니다."),
    Saver("화면 보호기", "고른 시간 동안 만지지 않으면 화면 보호기로 바뀝니다. 화면을 터치하면 돌아옵니다.")
}

enum class SaverStyle(val label: String) {
    DeckNow("DeckNow"), Analog("아날로그 시계"), Digital("디지털 시계"), StandBy("스탠바이 (달력)"), Bounce("DVD 스타일")
}

object DisplayPrefs {
    private lateinit var p: android.content.SharedPreferences
    var brightMode by mutableStateOf(BrightMode.Auto)
    var brightness by mutableFloatStateOf(0.6f)
    var screenMode by mutableStateOf(ScreenMode.Saver)
    var saverMinutes by mutableIntStateOf(5)
    var saverStyle by mutableStateOf(SaverStyle.DeckNow)
    var saverDim by mutableStateOf(true)          // 보호기에서 밝기 낮추기
    var saverOnMonitor by mutableStateOf(false)   // 미니 모니터 화면에서도 보호기
    var saverOffAfter by mutableIntStateOf(60)    // 보호기 시작 뒤 N분 지나면 시스템이 화면을 끌 수 있게 (0 = 안 함)
    var clock24 by mutableStateOf(true)
    var standByNight by mutableStateOf(true)      // 밤(22~6시)에는 스탠바이를 붉은색으로
    var burnIn by mutableStateOf(true)            // 번인 방지 (기본 켜짐)

    fun init(ctx: Context) {
        p = ctx.getSharedPreferences("pclink", Context.MODE_PRIVATE)
        brightMode = BrightMode.entries.firstOrNull { it.name == p.getString("d_bright", null) } ?: BrightMode.Auto
        brightness = p.getFloat("d_level", 0.6f)
        screenMode = ScreenMode.entries.firstOrNull { it.name == p.getString("d_screen", null) } ?: ScreenMode.Saver
        saverMinutes = p.getInt("d_saverMin", 5)
        saverStyle = SaverStyle.entries.firstOrNull { it.name == p.getString("d_saver", null) } ?: SaverStyle.DeckNow
        saverDim = p.getBoolean("d_saverDim", true); saverOnMonitor = p.getBoolean("d_saverMon", false)
        saverOffAfter = p.getInt("d_saverOff", 60); clock24 = p.getBoolean("d_24h", true)
        standByNight = p.getBoolean("d_night", true); burnIn = p.getBoolean("d_burn", true)
    }

    fun save() {
        p.edit().putString("d_bright", brightMode.name).putFloat("d_level", brightness).putString("d_screen", screenMode.name)
            .putInt("d_saverMin", saverMinutes).putString("d_saver", saverStyle.name).putBoolean("d_saverDim", saverDim)
            .putBoolean("d_saverMon", saverOnMonitor).putInt("d_saverOff", saverOffAfter).putBoolean("d_24h", clock24)
            .putBoolean("d_night", standByNight).putBoolean("d_burn", burnIn).apply()
    }
}

/** 마지막 터치 시각 + 화면 보호기 켜짐 상태. MainActivity.dispatchTouchEvent 가 알려 준다. */
object Idle {
    @Volatile var lastTouch = System.currentTimeMillis()
    var saverOn by mutableStateOf(false)
    var saverSince = 0L
    /** 터치 시작. 보호기가 켜져 있었으면 끄고 true (이 터치는 앱으로 보내지 않는다) */
    fun touch(): Boolean {
        lastTouch = System.currentTimeMillis()
        if (saverOn) { saverOn = false; return true }
        return false
    }
    fun start() { saverSince = System.currentTimeMillis(); saverOn = true }
}

/** 밝기 · 화면 켜짐 · 보호기 타이머를 창에 적용한다. App 맨 위에서 한 번 부른다. */
@Composable
fun DisplayEffects(activity: Activity, onMonitor: Boolean) {
    val d = DisplayPrefs
    var allowOff by remember { mutableStateOf(false) }
    // 밝기
    LaunchedEffect(d.brightMode, d.brightness, Idle.saverOn, d.saverDim) {
        val w = activity.window
        val a = w.attributes
        var level = when (d.brightMode) {
            BrightMode.Auto -> WindowManager.LayoutParams.BRIGHTNESS_OVERRIDE_NONE
            else -> d.brightness.coerceIn(0.01f, 1f)
        }
        if (Idle.saverOn && d.saverDim) level = if (level < 0f) 0.08f else min(level, 0.08f)
        a.screenBrightness = level
        w.attributes = a
    }
    // 화면 켜짐
    LaunchedEffect(d.screenMode, allowOff) {
        val keep = when (d.screenMode) { ScreenMode.KeepOn -> true; ScreenMode.System -> false; ScreenMode.Saver -> !allowOff }
        if (keep) activity.window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        else activity.window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
    }
    // 보호기 타이머
    LaunchedEffect(d.screenMode, d.saverMinutes, onMonitor, d.saverOnMonitor, d.saverOffAfter) {
        if (d.screenMode != ScreenMode.Saver) { Idle.saverOn = false; allowOff = false; return@LaunchedEffect }
        while (true) {
            delay(1000)
            val now = System.currentTimeMillis()
            if (!Idle.saverOn) {
                allowOff = false
                if ((!onMonitor || d.saverOnMonitor) && now - Idle.lastTouch > d.saverMinutes * 60_000L) Idle.start()
            } else if (d.saverOffAfter > 0 && now - Idle.saverSince > d.saverOffAfter * 60_000L) allowOff = true
        }
    }
    LaunchedEffect(Idle.saverOn) { if (!Idle.saverOn) allowOff = false }
    ProximityWakeEffect()   // 실험실 '손을 가까이 대면 깨우기' (켰을 때만 센서 등록)
}

/** 번인 방지: 화면 전체를 90초마다 몇 픽셀씩 옮긴다 (눈에 거의 안 띔) */
@Composable
fun rememberBurnInShift(): IntOffset {
    if (!DisplayPrefs.burnIn) return IntOffset.Zero
    val pattern = remember { listOf(0 to 0, 2 to 1, 1 to -2, -2 to -1, -1 to 2, 2 to -2, -2 to 2, 1 to 1, -1 to -1) }
    var i by remember { mutableIntStateOf(0) }
    LaunchedEffect(Unit) { while (true) { delay(90_000); i = (i + 1) % pattern.size } }
    val px = with(LocalDensity.current) { 1.dp.roundToPx() }
    return IntOffset(pattern[i].first * px, pattern[i].second * px)
}

/** 시계: periodMs 마다 바뀌는 지금 시각 */
@Composable
private fun rememberNow(periodMs: Long): Long {
    var now by remember { mutableLongStateOf(System.currentTimeMillis()) }
    LaunchedEffect(periodMs) { while (true) { now = System.currentTimeMillis(); delay(periodMs - now % periodMs) } }
    return now
}

/** 번인 방지용 천천히 떠다니는 위치 (-1..1) */
@Composable
private fun rememberDrift(): Offset {
    if (!DisplayPrefs.burnIn) return Offset.Zero
    val t = rememberNow(2000) / 1000.0
    return Offset(sin(t / 97.0).toFloat(), cos(t / 131.0).toFloat())
}

private val dayNames = listOf("일", "월", "화", "수", "목", "금", "토")
private fun Calendar.dateLine() = "${get(Calendar.MONTH) + 1}월 ${get(Calendar.DAY_OF_MONTH)}일 ${dayNames[get(Calendar.DAY_OF_WEEK) - 1]}요일"
private fun Calendar.timeText(h24: Boolean): String {
    val h = get(Calendar.HOUR_OF_DAY); val m = get(Calendar.MINUTE)
    return if (h24) "%02d:%02d".format(h, m) else "%d:%02d".format(if (h % 12 == 0) 12 else h % 12, m)
}

/** 화면 보호기 (전체 화면). 터치는 Activity 에서 받아 끈다. */
@Composable
fun ScreenSaver(style: SaverStyle = DisplayPrefs.saverStyle) {
    var hint by remember { mutableStateOf(true) }
    LaunchedEffect(Unit) { delay(3500); hint = false }
    Box(Modifier.fillMaxSize().background(Color.Black)) {
        when (style) {
            SaverStyle.Analog -> AnalogSaver()
            SaverStyle.Digital -> DigitalSaver()
            SaverStyle.StandBy -> StandBySaver()
            SaverStyle.Bounce -> BounceSaver()
            SaverStyle.DeckNow -> DeckNowSaver()
        }
        val a by animateFloatAsState(if (hint) 0.7f else 0f, tween(800), label = "hint")
        Text("화면을 터치하면 돌아갑니다", color = Color.White, fontSize = 13.sp,
            modifier = Modifier.align(Alignment.BottomCenter).padding(bottom = 28.dp).alpha(a))
    }
}

@Composable
private fun BoxScope.Drifting(range: Float = 0.12f, content: @Composable () -> Unit) {
    val drift = rememberDrift()
    BoxWithConstraints(Modifier.fillMaxSize()) {
        val dx = with(LocalDensity.current) { (maxWidth * range).toPx() * drift.x }
        val dy = with(LocalDensity.current) { (maxHeight * range).toPx() * drift.y }
        Box(Modifier.align(Alignment.Center).offset { IntOffset(dx.roundToInt(), dy.roundToInt()) }) { content() }
    }
}

@Composable
private fun BoxScope.AnalogSaver() {
    val now = rememberNow(50)
    val cal = Calendar.getInstance().apply { timeInMillis = now }
    val accent = Themes.cur.accent
    Drifting {
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Canvas(Modifier.size(380.dp)) {
                val r = size.minDimension / 2f
                val c = center
                drawCircle(Color(0xFF151515), r)
                drawCircle(Color(0xFF2A2A2A), r, style = Stroke(2.dp.toPx()))
                for (i in 0 until 60) {
                    val big = i % 5 == 0
                    val a = i * 6.0 * PI / 180
                    val r1 = r * (if (big) 0.84f else 0.9f); val r2 = r * 0.95f
                    drawLine(if (big) Color(0xFFDDDDDD) else Color(0xFF555555),
                        Offset(c.x + (r1 * sin(a)).toFloat(), c.y - (r1 * cos(a)).toFloat()),
                        Offset(c.x + (r2 * sin(a)).toFloat(), c.y - (r2 * cos(a)).toFloat()),
                        strokeWidth = if (big) 4.dp.toPx() else 1.5f.dp.toPx(), cap = StrokeCap.Round)
                }
                val sec = cal.get(Calendar.SECOND) + cal.get(Calendar.MILLISECOND) / 1000f
                val min = cal.get(Calendar.MINUTE) + sec / 60f
                val hr = cal.get(Calendar.HOUR) + min / 60f
                fun hand(deg: Float, len: Float, w: Float, col: Color) = rotate(deg, c) {
                    drawLine(col, Offset(c.x, c.y + r * 0.08f), Offset(c.x, c.y - r * len), strokeWidth = w, cap = StrokeCap.Round)
                }
                hand(hr * 30f, 0.5f, 9.dp.toPx(), Color(0xFFEEEEEE))
                hand(min * 6f, 0.75f, 6.dp.toPx(), Color(0xFFEEEEEE))
                hand(sec * 6f, 0.85f, 2.dp.toPx(), accent)
                drawCircle(accent, 6.dp.toPx(), c)
            }
            Spacer(Modifier.height(18.dp))
            Text(cal.dateLine(), color = Color(0xFFAAAAAA), fontSize = 22.sp)
        }
    }
}

@Composable
private fun BoxScope.DigitalSaver() {
    val now = rememberNow(1000)
    val cal = Calendar.getInstance().apply { timeInMillis = now }
    Drifting(0.15f) {
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Row(verticalAlignment = Alignment.Bottom) {
                Text(cal.timeText(DisplayPrefs.clock24), color = Color(0xFFEDEDED), fontSize = 150.sp, fontWeight = FontWeight.Thin, letterSpacing = (-4).sp)
                Text("%02d".format(cal.get(Calendar.SECOND)), color = Themes.cur.accent, fontSize = 44.sp, fontWeight = FontWeight.Light, modifier = Modifier.padding(start = 10.dp, bottom = 34.dp))
            }
            if (!DisplayPrefs.clock24) Text(if (cal.get(Calendar.AM_PM) == 0) "오전" else "오후", color = Color(0xFF888888), fontSize = 24.sp)
            Text(cal.dateLine(), color = Color(0xFF9A9A9A), fontSize = 26.sp)
        }
    }
}

/** iPhone 스탠바이 느낌: 왼쪽 큰 시계 · 오른쪽 이번 달 달력. 밤에는 붉게. */
@Composable
private fun BoxScope.StandBySaver() {
    val now = rememberNow(1000)
    val cal = Calendar.getInstance().apply { timeInMillis = now }
    val hour = cal.get(Calendar.HOUR_OF_DAY)
    val night = DisplayPrefs.standByNight && (hour >= 22 || hour < 6)
    val fg = if (night) Color(0xFFB3261E) else Color.White
    val sub = if (night) Color(0xFF7A1A14) else Color(0xFF8E8E93)
    val red = if (night) Color(0xFFB3261E) else Color(0xFFFF453A)
    val card = if (night) Color(0xFF0A0000) else Color(0xFF1C1C1E)
    val drift = rememberDrift()
    Row(
        Modifier.fillMaxSize().padding(28.dp).offset((drift.x * 8).dp, (drift.y * 8).dp),
        horizontalArrangement = Arrangement.spacedBy(24.dp)
    ) {
        Box(Modifier.weight(1f).fillMaxHeight().clip(RoundedCornerShape(36.dp)).background(card), contentAlignment = Alignment.Center) {
            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                Text(cal.dateLine(), color = sub, fontSize = 24.sp, fontWeight = FontWeight.SemiBold)
                Text(cal.timeText(DisplayPrefs.clock24), color = fg, fontSize = 168.sp, fontWeight = FontWeight.Bold, letterSpacing = (-6).sp, lineHeight = 170.sp)
            }
        }
        Box(Modifier.weight(1f).fillMaxHeight().clip(RoundedCornerShape(36.dp)).background(card).padding(28.dp)) {
            val m = (cal.clone() as Calendar).apply { set(Calendar.DAY_OF_MONTH, 1) }
            val first = m.get(Calendar.DAY_OF_WEEK) - 1
            val days = m.getActualMaximum(Calendar.DAY_OF_MONTH)
            val today = cal.get(Calendar.DAY_OF_MONTH)
            Column(Modifier.fillMaxSize()) {
                Text("${cal.get(Calendar.MONTH) + 1}월", color = red, fontSize = 30.sp, fontWeight = FontWeight.Bold)
                Spacer(Modifier.height(10.dp))
                Row(Modifier.fillMaxWidth()) { dayNames.forEachIndexed { i, n -> Text(n, color = if (i == 0) red.copy(alpha = 0.8f) else sub, fontSize = 18.sp, fontWeight = FontWeight.SemiBold, textAlign = TextAlign.Center, modifier = Modifier.weight(1f)) } }
                Spacer(Modifier.height(6.dp))
                val rows = (first + days + 6) / 7
                for (r in 0 until rows) {
                    Row(Modifier.fillMaxWidth().weight(1f), verticalAlignment = Alignment.CenterVertically) {
                        for (c in 0 until 7) {
                            val day = r * 7 + c - first + 1
                            Box(Modifier.weight(1f), contentAlignment = Alignment.Center) {
                                if (day in 1..days) {
                                    val isToday = day == today
                                    Box(Modifier.size(44.dp).clip(CircleShape).background(if (isToday) red else Color.Transparent), contentAlignment = Alignment.Center) {
                                        Text("$day", color = if (isToday) (if (night) Color.Black else Color.White) else fg, fontSize = 22.sp, fontWeight = if (isToday) FontWeight.Bold else FontWeight.Medium)
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}

/** 튕기는 로고 (DVD 화면 보호기 스타일) — 벽에 닿을 때마다 색이 바뀐다 */
@Composable
private fun BoxScope.BounceSaver() {
    val colors = remember { listOf(Color(0xFF7C5CFF), Color(0xFF2ECC71), Color(0xFFFF5370), Color(0xFFFFC83D), Color(0xFF22B8F0), Color(0xFFFF8A3D), Color(0xFFE056FD)) }
    BoxWithConstraints(Modifier.fillMaxSize()) {
        val density = LocalDensity.current
        val wPx = with(density) { maxWidth.toPx() }; val hPx = with(density) { maxHeight.toPx() }
        val lw = with(density) { 260.dp.toPx() }; val lh = with(density) { 120.dp.toPx() }
        var pos by remember { mutableStateOf(Offset(wPx * 0.3f, hPx * 0.2f)) }
        var vel by remember { mutableStateOf(Offset(1f, 1f)) }
        var ci by remember { mutableIntStateOf(0) }
        LaunchedEffect(wPx, hPx) {
            val speed = with(density) { 110.dp.toPx() } // 초당
            var last = 0L
            while (true) {
                withFrameNanos { t ->
                    if (last != 0L) {
                        val dt = (t - last) / 1e9f
                        var p = pos + vel * (speed * dt); var v = vel; var hit = false
                        if (p.x <= 0f) { p = p.copy(x = 0f); v = v.copy(x = abs(v.x)); hit = true }
                        if (p.x + lw >= wPx) { p = p.copy(x = wPx - lw); v = v.copy(x = -abs(v.x)); hit = true }
                        if (p.y <= 0f) { p = p.copy(y = 0f); v = v.copy(y = abs(v.y)); hit = true }
                        if (p.y + lh >= hPx) { p = p.copy(y = hPx - lh); v = v.copy(y = -abs(v.y)); hit = true }
                        if (hit) ci = (ci + 1) % colors.size
                        pos = p; vel = v
                    }
                    last = t
                }
            }
        }
        val col = colors[ci]
        Box(
            Modifier.offset { IntOffset(pos.x.roundToInt(), pos.y.roundToInt()) }.size(260.dp, 120.dp),
            contentAlignment = Alignment.Center
        ) {
            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                Text("DeckNow", color = col, fontSize = 52.sp, fontWeight = FontWeight.Black, fontStyle = FontStyle.Italic, letterSpacing = (-2).sp)
                Box(Modifier.width(200.dp).height(22.dp).clip(RoundedCornerShape(50)).background(col), contentAlignment = Alignment.Center) {
                    Text("STREAM · DECK", color = Color.Black, fontSize = 12.sp, fontWeight = FontWeight.Bold, letterSpacing = 4.sp)
                }
            }
        }
    }
}

/** DeckNow 보호기: 시계 + PC 상태 링 + 지금 재생 중 */
@Composable
private fun BoxScope.DeckNowSaver() {
    val now = rememberNow(1000)
    val cal = Calendar.getInstance().apply { timeInMillis = now }
    var live by remember { mutableStateOf<JSONObject?>(null) }
    var art by remember { mutableStateOf<Bitmap?>(null) }
    var artRev by remember { mutableIntStateOf(-1) }
    LaunchedEffect(PcClient.host) {
        if (PcClient.host == null) return@LaunchedEffect
        while (true) {
            try {
                val j = PcClient.getJson("/api/live"); live = j
                val m = j.optJSONObject("media")
                val rev = m?.optInt("artRev", -1) ?: -1
                if (m?.optBoolean("art") == true && rev != artRev) { artRev = rev; art = PcClient.image("/api/media/art?rev=$rev") }
                if (m?.optBoolean("art") != true) art = null
            } catch (_: Exception) {}
            delay(ResLimit.poll(3000))
        }
    }
    val accent = Themes.cur.accent
    Drifting(0.08f) {
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Text(cal.timeText(DisplayPrefs.clock24), color = Color(0xFFF0F0F0), fontSize = 120.sp, fontWeight = FontWeight.ExtraLight, letterSpacing = (-3).sp)
            Text(cal.dateLine() + (PcClient.host?.let { "  ·  ${it.name}" } ?: ""), color = Color(0xFF8A8A8A), fontSize = 22.sp)
            val l = live
            if (l != null) {
                Spacer(Modifier.height(34.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(34.dp)) {
                    SaverRing("CPU", l.optDouble("cpu", Double.NaN), l.optDouble("cpuTemp", Double.NaN), accent)
                    SaverRing("GPU", l.optDouble("gpu", Double.NaN), l.optDouble("gpuTemp", Double.NaN), Color(0xFF2ECC71))
                    SaverRing("RAM", l.optDouble("ram", Double.NaN), Double.NaN, Color(0xFFFFB02E))
                    SaverRing("볼륨", l.optInt("volume", -1).toDouble().let { if (it < 0) Double.NaN else it }, Double.NaN, Color(0xFF22B8F0), if (l.optBoolean("muted")) "음소거" else null)
                }
                val m = l.optJSONObject("media")
                if (m != null && m.optBoolean("active") && m.optString("title").isNotEmpty()) {
                    Spacer(Modifier.height(30.dp))
                    Row(Modifier.widthIn(max = 640.dp).clip(RoundedCornerShape(20.dp)).background(Color(0xFF141414)).padding(14.dp), verticalAlignment = Alignment.CenterVertically) {
                        val b = art
                        if (b != null) Image(b.asImageBitmap(), null, contentScale = ContentScale.Crop, modifier = Modifier.size(64.dp).clip(RoundedCornerShape(12.dp)))
                        else Box(Modifier.size(64.dp).clip(RoundedCornerShape(12.dp)).background(Color(0xFF262626)))
                        Spacer(Modifier.width(14.dp))
                        Column(Modifier.weight(1f, fill = false)) {
                            Text(m.optString("title"), color = Color(0xFFEAEAEA), fontSize = 18.sp, maxLines = 1, fontWeight = FontWeight.SemiBold)
                            Text(listOf(m.optString("artist"), m.optString("app")).filter { it.isNotBlank() }.joinToString(" · "), color = Color(0xFF8A8A8A), fontSize = 14.sp, maxLines = 1)
                        }
                        Spacer(Modifier.width(10.dp))
                        Text(if (m.optBoolean("playing")) "재생 중" else "일시정지", color = if (m.optBoolean("playing")) accent else Color(0xFF777777), fontSize = 13.sp)
                    }
                }
            }
        }
    }
}

@Composable
private fun SaverRing(label: String, value: Double, temp: Double, color: Color, override: String? = null) {
    Column(horizontalAlignment = Alignment.CenterHorizontally) {
        Box(Modifier.size(96.dp), contentAlignment = Alignment.Center) {
            Canvas(Modifier.fillMaxSize()) {
                val sw = 8.dp.toPx()
                val sz = Size(size.width - sw, size.height - sw)
                drawArc(Color(0xFF242424), 135f, 270f, false, Offset(sw / 2, sw / 2), sz, style = Stroke(sw, cap = StrokeCap.Round))
                if (!value.isNaN()) drawArc(color, 135f, 270f * (value / 100.0).coerceIn(0.0, 1.0).toFloat(), false, Offset(sw / 2, sw / 2), sz, style = Stroke(sw, cap = StrokeCap.Round))
            }
            Text(override ?: if (value.isNaN()) "-" else "${value.roundToInt()}%", color = Color(0xFFE0E0E0), fontSize = if (override != null) 14.sp else 22.sp, fontWeight = FontWeight.Medium)
        }
        Text(label + if (!temp.isNaN()) " · ${temp.roundToInt()}°" else "", color = Color(0xFF8A8A8A), fontSize = 14.sp)
    }
}

/** 설정 화면의 작은 미리보기 칸 */
@Composable
fun SaverThumb(style: SaverStyle, selected: Boolean, modifier: Modifier, onClick: () -> Unit) {
    val shape = RoundedCornerShape(12.dp)
    Column(modifier.clip(shape).border(if (selected) 3.dp else 1.dp, if (selected) Accent else BorderC, shape).background(Color.Black)
        .then(Modifier.clickableNoRipple(onClick)), horizontalAlignment = Alignment.CenterHorizontally) {
        Box(Modifier.fillMaxWidth().height(70.dp), contentAlignment = Alignment.Center) {
            when (style) {
                SaverStyle.Analog -> Canvas(Modifier.size(50.dp)) {
                    drawCircle(Color(0xFF2A2A2A), size.minDimension / 2, style = Stroke(2f))
                    drawLine(Color.White, center, Offset(center.x, center.y - 16.dp.toPx()), 3.dp.toPx(), StrokeCap.Round)
                    drawLine(Color.White, center, Offset(center.x + 11.dp.toPx(), center.y + 4.dp.toPx()), 3.dp.toPx(), StrokeCap.Round)
                }
                SaverStyle.Digital -> Text("12:34", color = Color.White, fontSize = 26.sp, fontWeight = FontWeight.Thin)
                SaverStyle.StandBy -> Row(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                    Box(Modifier.size(52.dp, 44.dp).clip(RoundedCornerShape(8.dp)).background(Color(0xFF1C1C1E)), contentAlignment = Alignment.Center) { Text("9:41", color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.Bold) }
                    Box(Modifier.size(52.dp, 44.dp).clip(RoundedCornerShape(8.dp)).background(Color(0xFF1C1C1E)), contentAlignment = Alignment.Center) { Text("12월", color = Color(0xFFFF453A), fontSize = 12.sp, fontWeight = FontWeight.Bold) }
                }
                SaverStyle.Bounce -> Text("DeckNow", color = Color(0xFF7C5CFF), fontSize = 18.sp, fontWeight = FontWeight.Black, fontStyle = FontStyle.Italic, maxLines = 1, modifier = Modifier.offset(6.dp, (-10).dp))
                SaverStyle.DeckNow -> Row(horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                    listOf(Accent, Color(0xFF2ECC71), Color(0xFFFFB02E)).forEach { c -> Canvas(Modifier.size(22.dp)) { drawArc(c, 135f, 200f, false, style = Stroke(3.dp.toPx(), cap = StrokeCap.Round)) } }
                }
            }
        }
        Text(style.label, color = if (selected) Color.White else Color(0xFFAAAAAA), fontSize = 12.sp, modifier = Modifier.padding(bottom = 6.dp), maxLines = 1)
    }
}

@Composable
private fun Modifier.clickableNoRipple(onClick: () -> Unit): Modifier =
    this.clickable(remember { androidx.compose.foundation.interaction.MutableInteractionSource() }, null, onClick = onClick)

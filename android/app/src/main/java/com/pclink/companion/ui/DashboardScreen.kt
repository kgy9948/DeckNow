package com.pclink.companion.ui

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.Icon
import com.pclink.companion.ui.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.input.pointer.PointerEventPass
import androidx.compose.ui.input.pointer.PointerEventType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import org.json.JSONArray
import org.json.JSONObject

/**
 * PC 상태 대시보드: 스크롤·회전 없이 한 화면에 전부.
 * 테마 계열마다 다른 모양 (밝은·다크 짝은 같은 모양, 색만 다름):
 *  Win7·XP = 옛 작업 관리자(검정·초록 그래프), Win10 = 작업 관리자 성능 탭, Win11 = 새 작업 관리자,
 *  Mac = Liquid Glass + 활성 상태 보기, Ubuntu = 시스템 감시 '리소스', Modern = 단순 타일.
 */

/** 화면이 바뀌어도 이어지는 기록 */
/** 대시보드가 화면에 떠 있는지 (MainActivity 가 상단 알림 바를 숨기는 데 씀) */
object DashState { var on by mutableStateOf(false) }

class StatsData {
    var json by mutableStateOf<JSONObject?>(null)
    var err by mutableStateOf<String?>(null)
    val cpu = Series(100f); val gpu = Series(100f); val ram = Series(100f); val vram = Series(100f)
    val cpuT = Series(); val gpuT = Series()
    val down = Series(); val up = Series()
    val cores = mutableStateListOf<Series>()

    fun push(o: JSONObject) {
        json = o; err = null
        val c = o.optJSONObject("cpu"); val g = o.optJSONArray("gpus")?.optJSONObject(0); val r = o.optJSONObject("ram"); val n = o.optJSONObject("net")
        cpu.add(c?.fv("load")); cpuT.add(c?.fv("temp"))
        gpu.add(g?.fv("load")); gpuT.add(g?.fv("temp"))
        ram.add(r?.fv("load"))
        vram.add(g?.fv("memUsedMB")?.let { u -> g.fv("memTotalMB")?.takeIf { it > 0 }?.let { u / it * 100f } })
        down.add(n?.optDouble("downBps")?.toFloat()); up.add(n?.optDouble("upBps")?.toFloat())
        val ca = c?.optJSONArray("cores")
        val k = ca?.length() ?: 0
        while (cores.size < k) cores.add(Series(100f))
        for (i in 0 until k) cores[i].add(ca!!.optDouble(i, 0.0).toFloat())
    }
}

private fun JSONObject.fv(k: String): Float? = if (has(k) && !isNull(k)) optDouble(k).toFloat() else null
private fun Float?.pct() = this?.let { "${it.toInt()}%" } ?: "—"
private fun Number.f1() = "%.1f".format(this.toDouble())
private fun JSONArray?.objs(): List<JSONObject> = if (this == null) emptyList() else (0 until length()).mapNotNull { optJSONObject(it) }
private fun uptime(sec: Long) = "%d:%02d:%02d:%02d".format(sec / 86400, (sec % 86400) / 3600, (sec % 3600) / 60, sec % 60)

/** 지금 값 모음 (모든 모양이 같이 씀) */
private class Now(o: JSONObject) {
    val c = o.optJSONObject("cpu"); val g = o.optJSONArray("gpus")?.optJSONObject(0); val r = o.optJSONObject("ram"); val n = o.optJSONObject("net")
    val host = o.optString("host"); val up = o.optLong("uptimeSec")
    val cpuName = c?.optString("name") ?: ""; val cpuLoad = c?.fv("load"); val cpuTemp = c?.fv("temp"); val cpuGhz = c?.fv("clockMhz")?.div(1000f)
    val gpuName = g?.optString("name") ?: ""; val gpuLoad = g?.fv("load"); val gpuTemp = g?.fv("temp"); val gpuW = g?.fv("powerW"); val gpuMhz = g?.fv("clockMhz")
    val vramUsed = g?.fv("memUsedMB")?.div(1024f); val vramTotal = g?.fv("memTotalMB")?.div(1024f)
    val ramLoad = r?.fv("load"); val ramUsed = r?.fv("usedGB"); val ramTotal = r?.fv("totalGB")
    val down = n?.optDouble("downBps") ?: 0.0; val upB = n?.optDouble("upBps") ?: 0.0
    val nic = n?.optJSONArray("interfaces")?.optJSONObject(0)?.optString("name") ?: "네트워크"
    val vols = o.optJSONArray("volumes").objs()
    val top = o.optJSONArray("top").objs()
    val cores = c?.optJSONArray("cores")?.length() ?: 0
}

@Composable
fun Dashboard(d: StatsData, onExit: () -> Unit) {
    val o = d.json
    // '원래대로' 버튼: 아무 곳이나 탭하면 나타나고, 마지막 탭에서 5초 뒤 숨는다 (처음 열 때도 5초 보임)
    var btnTap by remember { mutableLongStateOf(System.currentTimeMillis()) }
    var showBtn by remember { mutableStateOf(true) }
    LaunchedEffect(btnTap) { showBtn = true; kotlinx.coroutines.delay(5000); showBtn = false }
    Box(Modifier.fillMaxSize().pointerInput(Unit) {
        // 안쪽 버튼·스크롤은 그대로 동작하게 소비하지 않고 보기만 한다
        awaitPointerEventScope {
            while (true) {
                val e = awaitPointerEvent(PointerEventPass.Initial)
                if (e.type == PointerEventType.Press) btnTap = System.currentTimeMillis()
            }
        }
    }) {
        if (o == null) Text(d.err?.let { "연결 오류: $it" } ?: "불러오는 중…", color = TextSub, modifier = Modifier.align(Alignment.Center))
        else {
            val now = Now(o)
            when (Themes.cur.chrome) {
                Chrome.Win7, Chrome.XP -> ClassicTaskMgr(d, now, xp = Themes.cur.chrome == Chrome.XP)
                Chrome.Win10 -> Win10TaskMgr(d, now)
                Chrome.Win11 -> Win11TaskMgr(d, now)
                Chrome.Mac -> GlassDash(d, now)
                Chrome.Ubuntu -> GnomeMonitor(d, now)
                Chrome.Modern -> ModernDash(d, now)
            }
        }
        // 원래대로 (모든 모양 공통, 오른쪽 위) · 탭하면 5초 동안 보임
        AnimatedVisibility(showBtn, Modifier.align(Alignment.TopEnd), enter = fadeIn(), exit = fadeOut()) {
            Row(Modifier.padding(8.dp).clip(RoundedCornerShape(20.dp)).background(Color(0xAA000000))
                .clickable(onClick = onExit).padding(horizontal = 14.dp, vertical = 9.dp), verticalAlignment = Alignment.CenterVertically) {
                Icon(Icons.Filled.CloseFullscreen, null, tint = Color.White, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(6.dp))
                Text("원래대로", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
            }
        }
    }
}


// ─────────────────────────────────────────────────────────────
//  공용 그래프
// ─────────────────────────────────────────────────────────────

/** 선 그래프. gridX/gridY = 격자 칸 수, scroll = 격자가 시간 따라 흐름 (옛 작업 관리자) */
@Composable
private fun Graph(series: List<Pair<Series, Color>>, modifier: Modifier, bg: Color, grid: Color, max: Float? = 100f,
                  fill: Float = 0f, stroke: Dp = 1.5.dp, gridX: Int = 10, gridY: Int = 10, border: Color? = null, scroll: Boolean = false) {
    val tick = series.firstOrNull()?.first?.values?.size ?: 0
    Canvas(modifier.background(bg).then(if (border != null) Modifier.border(1.dp, border) else Modifier)) {
        val w = size.width; val h = size.height
        val step = w / gridX
        val off = if (scroll) (step * ((tick % 3) / 3f)) else 0f
        for (i in 0..gridX + 1) { val x = i * step - off; if (x in 0f..w) drawLine(grid, Offset(x, 0f), Offset(x, h), 1f) }
        for (j in 1 until gridY) drawLine(grid, Offset(0f, h * j / gridY), Offset(w, h * j / gridY), 1f)
        val all = series.flatMap { it.first.values }.filter { !it.isNaN() }
        val m = max ?: ((all.maxOrNull() ?: 1f).coerceAtLeast(1f) * 1.15f)
        series.forEach { (s, col) -> drawSeries(s, col, m, fill, stroke.toPx()) }
    }
}

private fun DrawScope.drawSeries(s: Series, col: Color, max: Float, fill: Float, stroke: Float) {
    val v = s.values
    if (v.size < 2) return
    val path = Path(); var started = false; var first = 0f; var last = 0f
    v.forEachIndexed { i, y ->
        if (y.isNaN()) return@forEachIndexed
        val x = size.width * (i + 60 - v.size) / 59f
        val py = size.height * (1 - (y / max).coerceIn(0f, 1f))
        if (!started) { path.moveTo(x, py); started = true; first = x } else path.lineTo(x, py)
        last = x
    }
    if (!started) return
    if (fill > 0f) drawPath(Path().apply { addPath(path); lineTo(last, size.height); lineTo(first, size.height); close() }, col.copy(alpha = fill))
    drawPath(path, col, style = Stroke(width = stroke))
}

@Composable
private fun Ring(value: Float?, color: Color, track: Color, modifier: Modifier, width: Dp = 10.dp, content: @Composable BoxScope.() -> Unit) {
    Box(modifier, contentAlignment = Alignment.Center) {
        Canvas(Modifier.fillMaxSize().padding(width / 2)) {
            val sw = width.toPx()
            // 칸이 정사각형이 아니어도 원이 찌그러지지 않게: 짧은 변 기준 가운데 정사각형에 그린다
            val d = minOf(size.width, size.height)
            val tl = Offset((size.width - d) / 2f, (size.height - d) / 2f); val sz = Size(d, d)
            drawArc(track, 135f, 270f, false, tl, sz, style = Stroke(sw, cap = StrokeCap.Round))
            drawArc(color, 135f, 270f * ((value ?: 0f) / 100f).coerceIn(0f, 1f), false, tl, sz, style = Stroke(sw, cap = StrokeCap.Round))
        }
        content()
    }
}

@Composable
private fun T(text: String, size: TextUnit = 12.sp, color: Color = TextMain, weight: FontWeight? = null, modifier: Modifier = Modifier, mono: Boolean = false, align: TextAlign? = null) =
    Text(text, fontSize = size, color = color, fontWeight = weight, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = modifier,
        fontFamily = if (mono) FontFamily.Monospace else null, textAlign = align, lineHeight = size * 1.15f)

// ─────────────────────────────────────────────────────────────
//  Windows 7 · XP: 옛 작업 관리자 '성능' 탭
// ─────────────────────────────────────────────────────────────
private val G_BG = Color.Black
private val G_GRID = Color(0xFF008040)
private val G_LINE = Color(0xFF00FF00)
private val G_LINE2 = Color(0xFFFFFF00)

@Composable
private fun ClassicTaskMgr(d: StatsData, n: Now, xp: Boolean) {
    val face = if (xp) Color(0xFFECE9D8) else Color(0xFFF0F0F0)
    val ink = Color.Black
    Column(Modifier.fillMaxSize().background(face)) {
        // 제목 막대
        Row(Modifier.fillMaxWidth().height(30.dp).background(
            if (xp) Brush.verticalGradient(listOf(Color(0xFF0997FF), Color(0xFF0053EE), Color(0xFF0050EE), Color(0xFF0058E6)))
            else Brush.verticalGradient(listOf(Color(0xFFDDE9F6), Color(0xFFBFD3EB), Color(0xFFAFC6E3)))).padding(horizontal = 8.dp),
            verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Filled.Monitor, null, tint = if (xp) Color.White else Color(0xFF1E395B), modifier = Modifier.size(16.dp))
            T("  Windows 작업 관리자 — ${n.host}", 13.sp, if (xp) Color.White else Color(0xFF1E395B), FontWeight.SemiBold)
        }
        // 메뉴 · 탭
        Row(Modifier.padding(start = 6.dp, top = 2.dp)) { listOf("파일(F)", "옵션(O)", "보기(V)", "도움말(H)").forEach { T(it, 11.sp, ink, modifier = Modifier.padding(horizontal = 6.dp)) } }
        Row(Modifier.padding(start = 8.dp, top = 4.dp), verticalAlignment = Alignment.Bottom) {
            listOf("응용 프로그램", "프로세스", "서비스", "성능", "네트워킹", "사용자").forEach { t ->
                val sel = t == "성능"
                Box(Modifier.padding(end = 1.dp).then(if (sel) Modifier.background(Color.White) else Modifier.background(face))
                    .border(1.dp, Color(0xFF898C95)).padding(horizontal = 10.dp, vertical = if (sel) 4.dp else 2.dp)) { T(t, 11.sp, ink) }
            }
        }
        Column(Modifier.weight(1f).fillMaxWidth().padding(horizontal = 8.dp).background(Color.White).border(1.dp, Color(0xFF898C95)).padding(8.dp),
            verticalArrangement = Arrangement.spacedBy(6.dp)) {
            @Composable fun Group(title: String, modifier: Modifier, content: @Composable BoxScope.() -> Unit) {
                Box(modifier.padding(top = 7.dp)) {
                    Box(Modifier.fillMaxSize().border(1.dp, if (xp) Color(0xFFD0D0BF) else Color(0xFFD5DFE5), RoundedCornerShape(if (xp) 4.dp else 2.dp)).padding(start = 6.dp, end = 6.dp, top = 10.dp, bottom = 6.dp), content = content)
                    T(" $title ", 11.sp, if (xp) Color(0xFF0046D5) else Color(0xFF1E395B), modifier = Modifier.offset(x = 8.dp, y = (-7).dp).background(Color.White))
                }
            }
            @Composable fun Row3(gTitle: String, gauge: Float?, gText: String, hTitle: String, hist: @Composable () -> Unit) {
                Row(Modifier.weight(1f).fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Group(gTitle, Modifier.width(96.dp).fillMaxHeight()) { Led(gauge, gText, Modifier.fillMaxSize()) }
                    Group(hTitle, Modifier.weight(1f).fillMaxHeight()) { hist() }
                }
            }
            Row3("CPU 사용", n.cpuLoad, n.cpuLoad.pct(), "CPU 사용 기록 (논리 프로세서 ${n.cores}개)") {
                // 코어마다 작은 그래프 (Windows 7 처럼)
                val cs = d.cores.toList()
                if (cs.isEmpty()) Graph(listOf(d.cpu to G_LINE), Modifier.fillMaxSize(), G_BG, G_GRID, scroll = true)
                else {
                    // 세로 화면에서 코어가 많으면 두 줄로 (너무 가늘어지지 않게)
                    val rows = if (isPortrait() && cs.size > 6) cs.chunked((cs.size + 1) / 2) else listOf(cs)
                    Column(Modifier.fillMaxSize(), verticalArrangement = Arrangement.spacedBy(3.dp)) {
                        rows.forEach { r ->
                            Row(Modifier.weight(1f).fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(3.dp)) {
                                r.forEach { s -> Graph(listOf(s to G_LINE), Modifier.weight(1f).fillMaxHeight(), G_BG, G_GRID, gridX = 4, gridY = 6, scroll = true) }
                            }
                        }
                    }
                }
            }
            Row3("GPU 사용", n.gpuLoad, n.gpuLoad.pct(), "GPU 사용 기록 · ${n.gpuName}") {
                Graph(listOf(d.vram to G_LINE2, d.gpu to G_LINE), Modifier.fillMaxSize(), G_BG, G_GRID, scroll = true)
            }
            Row3("메모리", n.ramLoad, n.ramUsed?.let { "${it.f1()} GB" } ?: "—", "실제 메모리 사용 기록") {
                Graph(listOf(d.ram to G_LINE), Modifier.fillMaxSize(), G_BG, G_GRID, scroll = true)
            }
            Row(Modifier.height(112.dp).fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Group("실제 메모리 (GB)", Modifier.weight(1f).fillMaxHeight()) {
                    KV(listOf("합계" to (n.ramTotal?.f1() ?: "—"), "사용 중" to (n.ramUsed?.f1() ?: "—"), "사용 가능" to (n.ramTotal?.let { t -> n.ramUsed?.let { (t - it).f1() } } ?: "—"),
                        "GPU 메모리" to "${n.vramUsed?.f1() ?: "—"} / ${n.vramTotal?.f1() ?: "—"}"), ink)
                }
                Group("시스템", Modifier.weight(1f).fillMaxHeight()) {
                    KV(listOf("가동 시간" to uptime(n.up), "CPU 온도" to (n.cpuTemp?.let { "${it.toInt()}°C" } ?: "—"), "GPU 온도" to (n.gpuTemp?.let { "${it.toInt()}°C" } ?: "—"),
                        "GPU 전력" to (n.gpuW?.let { "${it.toInt()} W" } ?: "—")), ink)
                }
                Group("네트워킹 · ${n.nic}", Modifier.weight(1f).fillMaxHeight()) {
                    Column {
                        Graph(listOf(d.down to G_LINE, d.up to G_LINE2), Modifier.fillMaxWidth().weight(1f), G_BG, G_GRID, max = null, scroll = true)
                        T("받기 ${fmtRate(n.down)} · 보내기 ${fmtRate(n.upB)}", 10.sp, ink)
                    }
                }
                Group("디스크", Modifier.weight(1f).fillMaxHeight()) {
                    Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                        n.vols.take(4).forEach { v ->
                            val t = v.optDouble("totalGB"); val used = ((t - v.optDouble("freeGB")) / t).toFloat()
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                T(v.optString("name"), 10.sp, ink, modifier = Modifier.width(22.dp))
                                Box(Modifier.weight(1f).height(10.dp).border(1.dp, Color(0xFFBCBCBC)).padding(1.dp)) {
                                    Row(Modifier.fillMaxHeight().fillMaxWidth(used.coerceIn(0f, 1f))) {
                                        // XP·7 진행 막대 칸
                                        repeat(12) { Box(Modifier.weight(1f).fillMaxHeight().padding(end = 1.dp).background(if (used > 0.9f) Color(0xFFDA2626) else Color(0xFF06B025))) }
                                    }
                                }
                                T(" ${v.optDouble("freeGB").toInt()}G", 10.sp, ink, modifier = Modifier.width(40.dp))
                            }
                        }
                    }
                }
            }
        }
        // 상태 표시줄
        Row(Modifier.fillMaxWidth().padding(horizontal = 8.dp, vertical = 3.dp), horizontalArrangement = Arrangement.spacedBy(28.dp)) {
            T("프로세스: ${n.top.size}+", 11.sp, ink); T("CPU 사용: ${n.cpuLoad.pct()}", 11.sp, ink); T("실제 메모리: ${n.ramLoad.pct()}", 11.sp, ink)
            T("GPU: ${n.gpuLoad.pct()}", 11.sp, ink)
        }
    }
}

/** 옛 작업 관리자의 초록 LED 막대 */
@Composable
private fun Led(v: Float?, text: String, modifier: Modifier) {
    Column(modifier.background(G_BG).padding(6.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        Canvas(Modifier.weight(1f).width(44.dp)) {
            val rows = 22; val gap = 1.5.dp.toPx()
            val rh = (size.height - gap * (rows - 1)) / rows
            val lit = (((v ?: 0f) / 100f) * rows).toInt()
            for (i in 0 until rows) {
                val y = size.height - (i + 1) * rh - i * gap
                val col = if (i < lit) G_LINE else Color(0xFF004000)
                drawRect(col, Offset(0f, y), Size(size.width / 2 - gap, rh))
                drawRect(col, Offset(size.width / 2 + gap, y), Size(size.width / 2 - gap, rh))
            }
        }
        T(text, 12.sp, G_LINE, mono = true, modifier = Modifier.padding(top = 4.dp))
    }
}

@Composable
private fun KV(items: List<Pair<String, String>>, ink: Color, size: TextUnit = 11.sp) {
    Column(verticalArrangement = Arrangement.spacedBy(1.dp)) {
        items.forEach { (k, v) -> Row { T(k, size, ink, modifier = Modifier.weight(1f)); T(v, size, ink, align = TextAlign.End) } }
    }
}

// ─────────────────────────────────────────────────────────────
//  Windows 10: 작업 관리자 성능 탭 (네모난 그래프 · 얇은 테두리)
// ─────────────────────────────────────────────────────────────
private val W10_CPU = Color(0xFF117DBB); private val W10_MEM = Color(0xFF8B12AE); private val W10_DISK = Color(0xFF4DA60C)
private val W10_NET = Color(0xFFA74F01); private val W10_GPU = Color(0xFF0E9AA7)

@Composable
private fun Win10TaskMgr(d: StatsData, n: Now) {
    val dark = Themes.cur.dark
    val bg = if (dark) Color(0xFF191919) else Color.White
    val ink = if (dark) Color(0xFFF0F0F0) else Color.Black
    val sub = if (dark) Color(0xFFA0A0A0) else Color(0xFF6D6D6D)
    Column(Modifier.fillMaxSize().background(bg).padding(14.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            listOf("프로세스", "성능", "앱 기록", "시작프로그램", "사용자", "세부 정보", "서비스").forEach { t ->
                Column(Modifier.padding(end = 18.dp)) { T(t, 13.sp, if (t == "성능") ink else sub); if (t == "성능") Box(Modifier.padding(top = 3.dp).height(2.dp).width(30.dp).background(W10_CPU)) }
            }
            Spacer(Modifier.weight(1f)); T("${n.host} · 작동 시간 ${uptime(n.up)}", 12.sp, sub, modifier = Modifier.padding(end = 40.dp))
        }
        Spacer(Modifier.height(10.dp))
        @Composable fun Panel(title: String, name: String, col: Color, modifier: Modifier, label: String, series: List<Pair<Series, Color>>, max: Float?, stats: List<Pair<String, String>>) {
            Column(modifier) {
                Row(verticalAlignment = Alignment.Bottom) { T(title, 22.sp, ink, FontWeight.Light); Spacer(Modifier.weight(1f)); T(name, 12.sp, ink, modifier = Modifier.widthIn(max = 220.dp)) }
                Row { T(label, 10.sp, sub, modifier = Modifier.weight(1f)); T(if (max == 100f) "100%" else "", 10.sp, sub) }
                Graph(series, Modifier.weight(1f).fillMaxWidth(), col.copy(alpha = if (dark) 0.06f else 0.03f), col.copy(alpha = 0.18f), max, fill = 0.12f, border = col)
                Row { T("60초", 10.sp, sub, modifier = Modifier.weight(1f)); T("0", 10.sp, sub) }
                Row(Modifier.padding(top = 2.dp), horizontalArrangement = Arrangement.spacedBy(16.dp)) {
                    stats.forEach { (k, v) -> Column { T(k, 10.sp, sub); T(v, 17.sp, ink) } }
                }
            }
        }
        Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(18.dp)) {
            Panel("CPU", n.cpuName, W10_CPU, Modifier.weight(1f), "% 사용률", listOf(d.cpu to W10_CPU), 100f,
                listOf("사용률" to n.cpuLoad.pct(), "속도" to (n.cpuGhz?.let { "${"%.2f".format(it)}GHz" } ?: "—"), "온도" to (n.cpuTemp?.let { "${it.toInt()}°C" } ?: "—")))
            Panel("메모리", "${n.ramTotal?.f1() ?: "—"}GB", W10_MEM, Modifier.weight(1f), "메모리 사용량", listOf(d.ram to W10_MEM), 100f,
                listOf("사용 중" to "${n.ramUsed?.f1() ?: "—"}GB", "사용 가능" to (n.ramTotal?.let { t -> n.ramUsed?.let { "${(t - it).f1()}GB" } } ?: "—"), "사용률" to n.ramLoad.pct()))
            Panel("GPU 0", n.gpuName, W10_GPU, Modifier.weight(1f), "3D", listOf(d.gpu to W10_GPU), 100f,
                listOf("사용률" to n.gpuLoad.pct(), "GPU 메모리" to "${n.vramUsed?.f1() ?: "—"}/${n.vramTotal?.f1() ?: "—"}GB", "온도" to (n.gpuTemp?.let { "${it.toInt()}°C" } ?: "—")))
        }
        Spacer(Modifier.height(12.dp))
        Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(18.dp)) {
            Panel("이더넷", n.nic, W10_NET, Modifier.weight(1f), "처리량", listOf(d.down to W10_NET, d.up to W10_NET.copy(alpha = 0.55f)), null,
                listOf("보내기" to fmtRate(n.upB), "받기" to fmtRate(n.down)))
            Column(Modifier.weight(1f)) {
                Row(verticalAlignment = Alignment.Bottom) { T("디스크", 22.sp, ink, FontWeight.Light) }
                Spacer(Modifier.height(6.dp))
                Column(Modifier.weight(1f).fillMaxWidth().border(1.dp, W10_DISK).padding(10.dp), verticalArrangement = Arrangement.SpaceEvenly) {
                    n.vols.take(5).forEach { v ->
                        val t = v.optDouble("totalGB"); val used = ((t - v.optDouble("freeGB")) / t).toFloat()
                        Column {
                            Row { T("${v.optString("name")} ${v.optString("label")}", 11.sp, ink, modifier = Modifier.weight(1f)); T("${v.optDouble("freeGB").toInt()}GB 사용 가능 / ${t.toInt()}GB", 10.sp, sub) }
                            Box(Modifier.fillMaxWidth().height(8.dp).background(W10_DISK.copy(alpha = 0.12f))) { Box(Modifier.fillMaxHeight().fillMaxWidth(used.coerceIn(0f, 1f)).background(if (used > 0.9f) Color(0xFFDA2626) else W10_DISK)) }
                        }
                    }
                }
            }
            // 프로세스 탭처럼: 많이 쓸수록 진한 노랑 칸
            Column(Modifier.weight(1f)) {
                T("프로세스", 22.sp, ink, FontWeight.Light)
                Spacer(Modifier.height(6.dp))
                Column(Modifier.weight(1f).fillMaxWidth().border(1.dp, if (dark) Color(0xFF3A3A3A) else Color(0xFFE5E5E5))) {
                    Row(Modifier.fillMaxWidth().padding(horizontal = 6.dp, vertical = 3.dp)) {
                        T("이름", 11.sp, sub, modifier = Modifier.weight(1f)); Column(Modifier.width(56.dp), horizontalAlignment = Alignment.End) { T(n.cpuLoad.pct(), 11.sp, ink); T("CPU", 10.sp, sub) }; T("메모리", 10.sp, sub, modifier = Modifier.width(70.dp), align = TextAlign.End)
                    }
                    n.top.take(8).forEach { p ->
                        val cpu = p.optDouble("cpu").toFloat(); val mem = p.optLong("memMB")
                        Row(Modifier.fillMaxWidth().weight(1f), verticalAlignment = Alignment.CenterVertically) {
                            T(p.optString("name"), 11.sp, ink, modifier = Modifier.weight(1f).padding(start = 6.dp))
                            Box(Modifier.width(56.dp).fillMaxHeight().background(heat(cpu / 60f, dark)), contentAlignment = Alignment.CenterEnd) { T("${cpu.f1()}%", 11.sp, ink, modifier = Modifier.padding(end = 4.dp)) }
                            Box(Modifier.width(70.dp).fillMaxHeight().background(heat(mem / 4000f, dark)), contentAlignment = Alignment.CenterEnd) { T("$mem MB", 11.sp, ink, modifier = Modifier.padding(end = 4.dp)) }
                        }
                    }
                }
            }
        }
    }
}

/** 작업 관리자 프로세스 탭의 노란 칸 (많이 쓸수록 진하게) */
private fun heat(x: Float, dark: Boolean): Color {
    val a = x.coerceIn(0f, 1f)
    return if (dark) Color(0xFF7A5A00).copy(alpha = 0.25f + a * 0.6f) else Color(0xFFFFF4C4).let { lerpColor(it, Color(0xFFFFB900), a) }
}
private fun lerpColor(a: Color, b: Color, t: Float) = Color(a.red + (b.red - a.red) * t, a.green + (b.green - a.green) * t, a.blue + (b.blue - a.blue) * t, 1f)

// ─────────────────────────────────────────────────────────────
//  Windows 11: 새 작업 관리자 (왼쪽 탐색 · 자원 목록 · 둥근 그래프)
// ─────────────────────────────────────────────────────────────
@Composable
private fun Win11TaskMgr(d: StatsData, n: Now) {
    val dark = Themes.cur.dark
    val bg = if (dark) Color(0xFF202020) else Color(0xFFF3F3F3)
    val card = if (dark) Color(0xFF2B2B2B) else Color(0xFFFBFBFB)
    val ink = if (dark) Color.White else Color(0xFF1B1B1B)
    val sub = if (dark) Color(0xFFB8B8B8) else Color(0xFF616161)
    val cpuC = Color(0xFF3A96DD); val memC = Color(0xFFB146C2); val gpuC = Color(0xFF00B294); val netC = Color(0xFFE3812B); val diskC = Color(0xFF6CCB5F)
    Row(Modifier.fillMaxSize().background(bg)) {
        // 탐색 막대
        Column(Modifier.width(52.dp).fillMaxHeight().padding(top = 10.dp), horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(6.dp)) {
            listOf(Icons.Filled.Menu, Icons.Filled.GridView, Icons.Filled.ShowChart, Icons.Filled.History, Icons.Filled.RocketLaunch, Icons.Filled.People, Icons.Filled.List, Icons.Filled.Extension).forEachIndexed { i, ic ->
                Box(Modifier.size(40.dp).clip(RoundedCornerShape(6.dp)).background(if (i == 2) card else Color.Transparent), contentAlignment = Alignment.Center) {
                    if (i == 2) Box(Modifier.align(Alignment.CenterStart).width(3.dp).height(16.dp).clip(RoundedCornerShape(2.dp)).background(Accent))
                    Icon(ic, null, tint = ink, modifier = Modifier.size(18.dp))
                }
            }
        }
        // 자원 목록 (작은 그래프)
        Column(Modifier.width(210.dp).fillMaxHeight().padding(vertical = 10.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            T("성능", 18.sp, ink, FontWeight.SemiBold, modifier = Modifier.padding(start = 6.dp, bottom = 6.dp))
            @Composable fun Item(title: String, value: String, s: Series, col: Color, sel: Boolean = false) {
                Row(Modifier.fillMaxWidth().weight(1f).clip(RoundedCornerShape(6.dp)).background(if (sel) card else Color.Transparent).padding(6.dp), verticalAlignment = Alignment.CenterVertically) {
                    Graph(listOf(s to col), Modifier.width(64.dp).fillMaxHeight(), col.copy(alpha = 0.06f), col.copy(alpha = 0.0f), 100f, fill = 0.25f, border = col)
                    Column(Modifier.padding(start = 8.dp)) { T(title, 13.sp, ink); T(value, 11.sp, sub) }
                }
            }
            Item("CPU", "${n.cpuLoad.pct()} ${n.cpuGhz?.let { "%.2f GHz".format(it) } ?: ""}", d.cpu, cpuC, true)
            Item("메모리", "${n.ramUsed?.f1()}/${n.ramTotal?.f1()} GB (${n.ramLoad.pct()})", d.ram, memC)
            Item("GPU 0", "${n.gpuName.removePrefix("AMD ").removePrefix("NVIDIA ")} ${n.gpuLoad.pct()} (${n.gpuTemp?.toInt() ?: "—"}°C)", d.gpu, gpuC)
            Item("이더넷", "↓ ${fmtRate(n.down)} ↑ ${fmtRate(n.upB)}", d.down, netC)
            Item("GPU 메모리", "${n.vramUsed?.f1() ?: "—"}/${n.vramTotal?.f1() ?: "—"} GB", d.vram, gpuC)
        }
        // 큰 그래프 2x2 + 아래 디스크·프로세스
        Column(Modifier.weight(1f).fillMaxHeight().padding(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            @Composable fun Big(title: String, name: String, col: Color, s: List<Pair<Series, Color>>, max: Float?, stats: List<Pair<String, String>>, modifier: Modifier, endPad: Dp = 0.dp) {
                Column(modifier.clip(RoundedCornerShape(8.dp)).background(card).padding(12.dp)) {
                    Row(verticalAlignment = Alignment.Bottom) { T(title, 20.sp, ink, FontWeight.SemiBold); Spacer(Modifier.weight(1f)); T(name, 11.sp, sub, modifier = Modifier.padding(end = endPad).widthIn(max = 200.dp)) }
                    Graph(s, Modifier.padding(vertical = 6.dp).weight(1f).fillMaxWidth().clip(RoundedCornerShape(4.dp)), col.copy(alpha = 0.05f), col.copy(alpha = 0.15f), max, fill = 0.18f, border = col.copy(alpha = 0.6f))
                    Row(horizontalArrangement = Arrangement.spacedBy(14.dp)) { stats.forEach { (k, v) -> Column { T(k, 10.sp, sub); T(v, 15.sp, ink, FontWeight.SemiBold) } } }
                }
            }
            Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Big("CPU", n.cpuName, cpuC, listOf(d.cpu to cpuC), 100f, listOf("사용률" to n.cpuLoad.pct(), "온도" to (n.cpuTemp?.let { "${it.toInt()}°C" } ?: "—"), "작동 시간" to uptime(n.up)), Modifier.weight(1f))
                Big("GPU", n.gpuName, gpuC, listOf(d.gpu to gpuC), 100f, listOf("사용률" to n.gpuLoad.pct(), "온도" to (n.gpuTemp?.let { "${it.toInt()}°C" } ?: "—"), "전력" to (n.gpuW?.let { "${it.toInt()} W" } ?: "—")), Modifier.weight(1f), endPad = 30.dp)
            }
            Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Big("메모리", "${n.ramTotal?.f1()} GB", memC, listOf(d.ram to memC), 100f, listOf("사용 중" to "${n.ramUsed?.f1()} GB", "사용률" to n.ramLoad.pct()), Modifier.weight(1f))
                Big("이더넷", n.nic, netC, listOf(d.down to netC, d.up to netC.copy(alpha = 0.5f)), null, listOf("받기" to fmtRate(n.down), "보내기" to fmtRate(n.upB)), Modifier.weight(1f))
            }
            Row(Modifier.height(116.dp), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Column(Modifier.weight(1f).fillMaxHeight().clip(RoundedCornerShape(8.dp)).background(card).padding(10.dp), verticalArrangement = Arrangement.SpaceEvenly) {
                    n.vols.take(4).forEach { v ->
                        val t = v.optDouble("totalGB"); val used = ((t - v.optDouble("freeGB")) / t).toFloat()
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            T("${v.optString("name")}", 11.sp, ink, modifier = Modifier.width(26.dp))
                            Box(Modifier.weight(1f).height(6.dp).clip(RoundedCornerShape(3.dp)).background(diskC.copy(alpha = 0.18f))) { Box(Modifier.fillMaxHeight().fillMaxWidth(used.coerceIn(0f, 1f)).clip(RoundedCornerShape(3.dp)).background(if (used > 0.9f) Bad else diskC)) }
                            T(" ${v.optDouble("freeGB").toInt()} GB 남음", 10.sp, sub, modifier = Modifier.width(78.dp))
                        }
                    }
                }
                Column(Modifier.weight(1f).fillMaxHeight().clip(RoundedCornerShape(8.dp)).background(card).padding(10.dp)) {
                    n.top.take(5).forEach { p -> Row(Modifier.weight(1f)) { T(p.optString("name"), 11.sp, ink, modifier = Modifier.weight(1f)); T("${p.optDouble("cpu").f1()}%", 11.sp, sub, modifier = Modifier.width(48.dp), align = TextAlign.End); T("${p.optLong("memMB")} MB", 11.sp, sub, modifier = Modifier.width(70.dp), align = TextAlign.End) } }
                }
            }
        }
    }
}

// ─────────────────────────────────────────────────────────────
//  macOS Liquid Glass: 유리 카드 · 링 게이지 · 활성 상태 보기 표
// ─────────────────────────────────────────────────────────────
@Composable
private fun GlassDash(d: StatsData, n: Now) {
    val dark = Themes.cur.dark
    val wall = if (dark) listOf(Color(0xFF0B1026), Color(0xFF2A1B4A), Color(0xFF0E2A3F)) else listOf(Color(0xFFB9D7F7), Color(0xFFE3D5F7), Color(0xFFFBE3D0))
    val glass = if (dark) Color.White.copy(alpha = 0.07f) else Color.White.copy(alpha = 0.62f)
    val edge = if (dark) Color.White.copy(alpha = 0.16f) else Color.Black.copy(alpha = 0.08f)
    val ink = if (dark) Color.White else Color(0xFF1D1D1F)
    val sub = if (dark) Color.White.copy(alpha = 0.6f) else Color(0xFF1D1D1F).copy(alpha = 0.55f)
    val blue = Color(0xFF0A84FF); val green = Color(0xFF30D158); val purple = Color(0xFFBF5AF2); val orange = Color(0xFFFF9F0A); val red = Color(0xFFFF453A)
    @Composable fun Glass(modifier: Modifier, content: @Composable ColumnScope.() -> Unit) =
        Column(modifier.clip(RoundedCornerShape(22.dp)).background(glass).border(1.dp, edge, RoundedCornerShape(22.dp)).padding(14.dp), content = content)
    Column(Modifier.fillMaxSize().background(Brush.linearGradient(wall)).padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            listOf(red, orange, green).forEach { Box(Modifier.padding(end = 7.dp).size(12.dp).clip(CircleShape).background(it)) }
            T("  활성 상태 보기 — ${n.host}", 14.sp, ink, FontWeight.SemiBold); Spacer(Modifier.weight(1f)); T("가동 ${uptime(n.up)}", 12.sp, sub, modifier = Modifier.padding(end = 40.dp))
        }
        Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            @Composable fun Gauge(title: String, v: Float?, col: Color, line1: String, line2: String) =
                Glass(Modifier.weight(1f).fillMaxHeight()) {
                    T(title, 13.sp, sub, FontWeight.SemiBold)
                    Ring(v, col, ink.copy(alpha = 0.1f), Modifier.weight(1f).fillMaxWidth().padding(4.dp), 12.dp) {
                        Column(horizontalAlignment = Alignment.CenterHorizontally) { T(v.pct(), 26.sp, ink, FontWeight.Bold); T(line1, 11.sp, sub) }
                    }
                    T(line2, 11.sp, sub, align = TextAlign.Center, modifier = Modifier.fillMaxWidth())
                }
            Gauge("CPU", n.cpuLoad, blue, n.cpuTemp?.let { "${it.toInt()}°C" } ?: "${n.cores} 스레드", n.cpuName)
            Gauge("GPU", n.gpuLoad, green, n.gpuTemp?.let { "${it.toInt()}°C" } ?: "", "${n.gpuName} · ${n.gpuW?.toInt() ?: "—"} W")
            Gauge("메모리", n.ramLoad, purple, "${n.ramUsed?.f1()} GB", "전체 ${n.ramTotal?.f1()} GB")
            Gauge("GPU 메모리", d.vram.values.lastOrNull()?.takeIf { !it.isNaN() }, orange, "${n.vramUsed?.f1() ?: "—"} GB", "전체 ${n.vramTotal?.f1() ?: "—"} GB")
        }
        Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Glass(Modifier.weight(1f).fillMaxHeight()) {
                Row { T("CPU 부하", 13.sp, sub, FontWeight.SemiBold, modifier = Modifier.weight(1f)); T("GPU", 11.sp, green); T("  CPU", 11.sp, blue) }
                Graph(listOf(d.gpu to green, d.cpu to blue), Modifier.padding(top = 6.dp).fillMaxSize().clip(RoundedCornerShape(10.dp)), ink.copy(alpha = 0.04f), ink.copy(alpha = 0.06f), 100f, fill = 0.22f, stroke = 2.dp)
            }
            Glass(Modifier.weight(1f).fillMaxHeight()) {
                Row { T("네트워크", 13.sp, sub, FontWeight.SemiBold, modifier = Modifier.weight(1f)); T("받음 ${fmtRate(n.down)}", 11.sp, blue); T("  보냄 ${fmtRate(n.upB)}", 11.sp, red) }
                Graph(listOf(d.down to blue, d.up to red), Modifier.padding(top = 6.dp).fillMaxSize().clip(RoundedCornerShape(10.dp)), ink.copy(alpha = 0.04f), ink.copy(alpha = 0.06f), null, fill = 0.22f, stroke = 2.dp)
            }
        }
        Row(Modifier.weight(1.1f), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Glass(Modifier.weight(1.4f).fillMaxHeight()) {
                Row { T("프로세스 이름", 11.sp, sub, FontWeight.SemiBold, modifier = Modifier.weight(1f)); T("% CPU", 11.sp, sub, modifier = Modifier.width(60.dp), align = TextAlign.End); T("메모리", 11.sp, sub, modifier = Modifier.width(80.dp), align = TextAlign.End) }
                n.top.take(6).forEachIndexed { i, p ->
                    Row(Modifier.weight(1f).fillMaxWidth().clip(RoundedCornerShape(6.dp)).background(if (i % 2 == 0) ink.copy(alpha = 0.04f) else Color.Transparent).padding(horizontal = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                        T(p.optString("name"), 12.sp, ink, modifier = Modifier.weight(1f)); T(p.optDouble("cpu").f1(), 12.sp, ink, modifier = Modifier.width(60.dp), align = TextAlign.End); T("${p.optLong("memMB")} MB", 12.sp, ink, modifier = Modifier.width(80.dp), align = TextAlign.End)
                    }
                }
            }
            Glass(Modifier.weight(1f).fillMaxHeight()) {
                T("저장 공간", 13.sp, sub, FontWeight.SemiBold)
                Column(Modifier.weight(1f).padding(top = 4.dp), verticalArrangement = Arrangement.SpaceEvenly) {
                    n.vols.take(4).forEach { v ->
                        val t = v.optDouble("totalGB"); val used = ((t - v.optDouble("freeGB")) / t).toFloat()
                        Column {
                            Row { T("${v.optString("name")} ${v.optString("label")}", 11.sp, ink, modifier = Modifier.weight(1f)); T("${v.optDouble("freeGB").toInt()} / ${t.toInt()} GB", 10.sp, sub) }
                            Box(Modifier.padding(top = 2.dp).fillMaxWidth().height(8.dp).clip(CircleShape).background(ink.copy(alpha = 0.1f))) {
                                Box(Modifier.fillMaxHeight().fillMaxWidth(used.coerceIn(0f, 1f)).clip(CircleShape).background(Brush.horizontalGradient(listOf(blue, if (used > 0.9f) red else purple))))
                            }
                        }
                    }
                }
            }
        }
    }
}

// ─────────────────────────────────────────────────────────────
//  Ubuntu: GNOME 시스템 감시 '리소스' 탭 (코어별 색 선 · 범례)
// ─────────────────────────────────────────────────────────────
private val GNOME = listOf(Color(0xFFE01B24), Color(0xFFFF7800), Color(0xFFF6D32D), Color(0xFF33D17A), Color(0xFF3584E4), Color(0xFF9141AC),
    Color(0xFF986A44), Color(0xFF26A269), Color(0xFF1C71D8), Color(0xFFC64600), Color(0xFFE66100), Color(0xFF813D9C), Color(0xFF2EC27E), Color(0xFFA51D2D), Color(0xFF63452C), Color(0xFF241F31))

@Composable
private fun GnomeMonitor(d: StatsData, n: Now) {
    val dark = Themes.cur.dark
    val bg = if (dark) Color(0xFF242424) else Color(0xFFFAFAFA)
    val head = if (dark) Color(0xFF303030) else Color(0xFFEBEBEB)
    val ink = if (dark) Color.White else Color(0xFF3D3D3D)
    val sub = if (dark) Color(0xFFB0B0B0) else Color(0xFF777777)
    val gbg = if (dark) Color(0xFF1E1E1E) else Color.White
    val grid = if (dark) Color(0xFF3A3A3A) else Color(0xFFDCDCDC)
    Column(Modifier.fillMaxSize().background(bg)) {
        // 헤더 막대
        Box(Modifier.fillMaxWidth().height(44.dp).background(head)) {
            Row(Modifier.align(Alignment.Center).clip(RoundedCornerShape(8.dp)).background(if (dark) Color(0xFF3A3A3A) else Color(0xFFDDDDDD)).padding(2.dp)) {
                listOf("프로세스", "리소스", "파일 시스템").forEach { t ->
                    Box(Modifier.clip(RoundedCornerShape(6.dp)).background(if (t == "리소스") (if (dark) Color(0xFF555555) else Color.White) else Color.Transparent).padding(horizontal = 14.dp, vertical = 5.dp)) { T(t, 12.sp, ink, FontWeight.SemiBold) }
                }
            }
            T("시스템 감시 · ${n.host}", 12.sp, sub, modifier = Modifier.align(Alignment.CenterStart).padding(start = 14.dp))
        }
        Row(Modifier.weight(1f).padding(12.dp), horizontalArrangement = Arrangement.spacedBy(14.dp)) {
            Column(Modifier.weight(2.2f).fillMaxHeight(), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                @Composable fun Sec(title: String, graph: @Composable (Modifier) -> Unit, legend: @Composable () -> Unit, modifier: Modifier) {
                    Column(modifier) {
                        T(title, 13.sp, ink, FontWeight.Bold)
                        Row(Modifier.weight(1f).padding(vertical = 4.dp)) {
                            graph(Modifier.weight(1f).fillMaxHeight())
                            Column(Modifier.padding(start = 4.dp).fillMaxHeight(), verticalArrangement = Arrangement.SpaceBetween) { T("100 %", 9.sp, sub); T("50 %", 9.sp, sub); T("0 %", 9.sp, sub) }
                        }
                        legend()
                    }
                }
                Sec("CPU", { m -> Graph(d.cores.mapIndexed { i, s -> s to GNOME[i % GNOME.size] }.ifEmpty { listOf(d.cpu to GNOME[4]) }, m, gbg, grid, 100f, stroke = 1.2.dp, gridX = 6, gridY = 4, border = grid) }, {
                    // CPU1 88.0 % … 범례 (6칸씩)
                    val cs = d.cores
                    Column { cs.indices.chunked(6).forEach { row -> Row { row.forEach { i -> Row(Modifier.weight(1f), verticalAlignment = Alignment.CenterVertically) { Box(Modifier.size(9.dp).background(GNOME[i % GNOME.size])); T(" CPU${i + 1} ${(cs[i].values.lastOrNull() ?: 0f).f1()}%", 10.sp, ink) } }; repeat(6 - row.size) { Spacer(Modifier.weight(1f)) } } } }
                }, Modifier.weight(1.3f))
                Sec("메모리와 GPU 메모리", { m -> Graph(listOf(d.ram to GNOME[5], d.vram to GNOME[3]), m, gbg, grid, 100f, stroke = 1.6.dp, gridX = 6, gridY = 4, fill = 0.1f, border = grid) }, {
                    Row {
                        Row(Modifier.weight(1f), verticalAlignment = Alignment.CenterVertically) { Box(Modifier.size(9.dp).background(GNOME[5])); T(" 메모리 ${n.ramUsed?.f1()} GiB (${n.ramLoad?.f1()}%) / ${n.ramTotal?.f1()} GiB", 10.sp, ink) }
                        Row(Modifier.weight(1f), verticalAlignment = Alignment.CenterVertically) { Box(Modifier.size(9.dp).background(GNOME[3])); T(" GPU 메모리 ${n.vramUsed?.f1() ?: "—"} / ${n.vramTotal?.f1() ?: "—"} GiB", 10.sp, ink) }
                    }
                }, Modifier.weight(1f))
                Sec("네트워크", { m -> Graph(listOf(d.down to GNOME[4], d.up to GNOME[0]), m, gbg, grid, null, stroke = 1.6.dp, gridX = 6, gridY = 4, fill = 0.1f, border = grid) }, {
                    Row {
                        Row(Modifier.weight(1f), verticalAlignment = Alignment.CenterVertically) { Box(Modifier.size(9.dp).background(GNOME[4])); T(" 받는 중 ${fmtRate(n.down)}", 10.sp, ink) }
                        Row(Modifier.weight(1f), verticalAlignment = Alignment.CenterVertically) { Box(Modifier.size(9.dp).background(GNOME[0])); T(" 보내는 중 ${fmtRate(n.upB)}", 10.sp, ink) }
                    }
                }, Modifier.weight(1f))
            }
            Column(Modifier.weight(1f).fillMaxHeight(), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                T("GPU", 13.sp, ink, FontWeight.Bold)
                Column(Modifier.clip(RoundedCornerShape(10.dp)).background(gbg).border(1.dp, grid, RoundedCornerShape(10.dp)).padding(10.dp)) {
                    T(n.gpuName, 11.sp, sub)
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        T(n.gpuLoad.pct(), 24.sp, ink, FontWeight.Bold); Spacer(Modifier.weight(1f))
                        Column(horizontalAlignment = Alignment.End) { T("${n.gpuTemp?.toInt() ?: "—"}°C", 11.sp, ink); T("${n.gpuW?.toInt() ?: "—"} W · ${n.gpuMhz?.toInt() ?: "—"} MHz", 10.sp, sub) }
                    }
                    Graph(listOf(d.gpu to GNOME[7]), Modifier.fillMaxWidth().height(44.dp), gbg, grid, 100f, fill = 0.15f, gridX = 6, gridY = 2)
                }
                T("파일 시스템", 13.sp, ink, FontWeight.Bold)
                Column(Modifier.weight(1f).fillMaxWidth().clip(RoundedCornerShape(10.dp)).background(gbg).border(1.dp, grid, RoundedCornerShape(10.dp)).padding(10.dp), verticalArrangement = Arrangement.SpaceEvenly) {
                    n.vols.take(4).forEach { v ->
                        val t = v.optDouble("totalGB"); val used = ((t - v.optDouble("freeGB")) / t).toFloat()
                        Column {
                            Row { T(v.optString("name"), 11.sp, ink, FontWeight.SemiBold, modifier = Modifier.weight(1f)); T("${(used * 100).toInt()}%", 10.sp, sub) }
                            Box(Modifier.fillMaxWidth().height(6.dp).clip(CircleShape).background(grid)) { Box(Modifier.fillMaxHeight().fillMaxWidth(used.coerceIn(0f, 1f)).clip(CircleShape).background(if (used > 0.9f) GNOME[0] else Color(0xFFE95420))) }
                        }
                    }
                }
                T("가동 시간 ${uptime(n.up)}", 11.sp, sub)
            }
        }
    }
}

// ─────────────────────────────────────────────────────────────
//  모던: 단순 타일 (큰 숫자 · 얇은 링)
// ─────────────────────────────────────────────────────────────
@Composable
private fun ModernDash(d: StatsData, n: Now) {
    val tile = Surface1; val ink = TextMain; val sub = TextSub; val acc = Accent
    @Composable fun Tile(modifier: Modifier, content: @Composable ColumnScope.() -> Unit) =
        Column(modifier.clip(RoundedCornerShape(16.dp)).background(tile).padding(14.dp), content = content)
    Column(Modifier.fillMaxSize().background(Bg).padding(14.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Row(Modifier.weight(1.2f), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            @Composable fun Big(title: String, v: Float?, s: Series, extra: String) = Tile(Modifier.weight(1f).fillMaxHeight()) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Ring(v, acc, Surface2, Modifier.size(84.dp), 7.dp) { T(v.pct(), 18.sp, ink, FontWeight.Bold) }
                    Column(Modifier.padding(start = 12.dp)) { T(title, 16.sp, ink, FontWeight.SemiBold); T(extra, 11.sp, sub) }
                }
                Graph(listOf(s to acc), Modifier.padding(top = 8.dp).fillMaxSize().clip(RoundedCornerShape(8.dp)), Surface2.copy(alpha = 0.5f), Color.Transparent, 100f, fill = 0.15f, stroke = 2.dp)
            }
            Big("CPU", n.cpuLoad, d.cpu, n.cpuTemp?.let { "${it.toInt()}°C · ${n.cores} 스레드" } ?: "${n.cores} 스레드")
            Big("GPU", n.gpuLoad, d.gpu, "${n.gpuTemp?.toInt() ?: "—"}°C · ${n.gpuW?.toInt() ?: "—"} W")
            Big("메모리", n.ramLoad, d.ram, "${n.ramUsed?.f1()} / ${n.ramTotal?.f1()} GB")
        }
        Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Tile(Modifier.weight(1f).fillMaxHeight()) {
                T("네트워크", 13.sp, sub)
                Row { T("↓ ${fmtRate(n.down)}", 20.sp, ink, FontWeight.Bold); Spacer(Modifier.width(16.dp)); T("↑ ${fmtRate(n.upB)}", 20.sp, sub, FontWeight.Bold) }
                Graph(listOf(d.down to acc, d.up to sub), Modifier.padding(top = 6.dp).fillMaxSize().clip(RoundedCornerShape(8.dp)), Surface2.copy(alpha = 0.5f), Color.Transparent, null, fill = 0.12f, stroke = 2.dp)
            }
            Tile(Modifier.weight(1f).fillMaxHeight()) {
                T("디스크", 13.sp, sub)
                Column(Modifier.weight(1f), verticalArrangement = Arrangement.SpaceEvenly) {
                    n.vols.take(4).forEach { v ->
                        val t = v.optDouble("totalGB"); val used = ((t - v.optDouble("freeGB")) / t).toFloat()
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            T(v.optString("name"), 12.sp, ink, FontWeight.SemiBold, modifier = Modifier.width(28.dp))
                            Box(Modifier.weight(1f).height(6.dp).clip(CircleShape).background(Surface2)) { Box(Modifier.fillMaxHeight().fillMaxWidth(used.coerceIn(0f, 1f)).clip(CircleShape).background(if (used > 0.9f) Bad else acc)) }
                            T(" ${v.optDouble("freeGB").toInt()} GB", 11.sp, sub, modifier = Modifier.width(60.dp))
                        }
                    }
                }
            }
            Tile(Modifier.weight(1f).fillMaxHeight()) {
                Row { T("프로그램", 13.sp, sub, modifier = Modifier.weight(1f)); T("가동 ${uptime(n.up)}", 11.sp, sub, modifier = Modifier.padding(end = 30.dp)) }
                n.top.take(6).forEach { p -> Row(Modifier.weight(1f), verticalAlignment = Alignment.CenterVertically) { T(p.optString("name"), 12.sp, ink, modifier = Modifier.weight(1f)); T("${p.optDouble("cpu").f1()}%", 12.sp, acc, modifier = Modifier.width(52.dp), align = TextAlign.End) } }
            }
        }
    }
}

package com.pclink.companion.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.material.icons.filled.Dashboard
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.delay
import org.json.JSONObject

private const val HISTORY = 60

class Series(val max: Float? = null) {
    val values = mutableStateListOf<Float>()
    fun add(v: Float?) { values.add(v ?: Float.NaN); if (values.size > HISTORY) values.removeAt(0) }
}

private fun JSONObject.f(k: String): Float? = if (has(k) && !isNull(k)) optDouble(k).toFloat() else null

@Composable
fun StatsScreen() {
    val ctx = androidx.compose.ui.platform.LocalContext.current
    val prefs = remember { ctx.getSharedPreferences("pclink", android.content.Context.MODE_PRIVATE) }
    var dash by remember { mutableStateOf(prefs.getBoolean("statsDash", false)) }
    fun setDash(v: Boolean) { dash = v; prefs.edit().putBoolean("statsDash", v).apply() }
    val d = remember { StatsData() }
    val cpu = d.cpu; val gpu = d.gpu; val ram = d.ram; val cpuT = d.cpuT; val gpuT = d.gpuT; val down = d.down; val up = d.up

    LaunchedEffect(Unit) {
        while (true) {
            try { d.push(PcClient.getJson("/api/stats")) } catch (e: Exception) { d.err = e.message }
            delay(ResLimit.poll(1000))
        }
    }

    // 대시보드를 보는 동안 상태·내비게이션 막대를 숨긴다 (덱 크게 보기처럼)
    DisposableEffect(dash) { DashState.on = dash; onDispose { DashState.on = false } }
    // 대시보드: 스크롤·회전 없이 한 화면에 전부 (테마마다 다른 모양)
    if (dash) { Dashboard(d) { setDash(false) }; return }

    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(24.dp), verticalArrangement = Arrangement.spacedBy(14.dp)) {
        val o = d.json
        val err = d.err
        PageTitle("PC 상태", o?.let { "${it.optString("host")} · 켜진 지 ${it.optLong("uptimeSec") / 3600}시간 ${(it.optLong("uptimeSec") % 3600) / 60}분" } ?: "불러오는 중…") {
            OutlinedButton(onClick = { setDash(true) }) { Icon(androidx.compose.material.icons.Icons.Filled.Dashboard, null); Spacer(Modifier.width(6.dp)); Text("대시보드") }
        }
        err?.let { Text("연결 오류: $it", color = Bad) }
        if (o == null) return@Column
        o.optString("note").takeIf { it.isNotBlank() && it != "null" }?.let { Text(it, color = Warn, fontSize = 12.sp) }

        val c = o.optJSONObject("cpu"); val g = o.optJSONArray("gpus")?.optJSONObject(0); val r = o.optJSONObject("ram"); val n = o.optJSONObject("net")
        Row(horizontalArrangement = Arrangement.spacedBy(14.dp)) {
            Metric("CPU", c?.optString("name") ?: "", c?.f("load"), "%", cpu, Color(0xFF3E63DD), Modifier.weight(1f),
                extra = listOfNotNull(c?.f("temp")?.let { "온도 ${it.toInt()}°C" }, c?.f("clockMhz")?.let { "${(it / 1000).fmt(2)} GHz" }, c?.f("powerW")?.takeIf { it > 0 }?.let { "${it.toInt()} W" }))
            Metric("GPU", g?.optString("name") ?: "", g?.f("load"), "%", gpu, Color(0xFF3DD68C), Modifier.weight(1f),
                extra = listOfNotNull(g?.f("temp")?.let { "온도 ${it.toInt()}°C" }, g?.f("hotspot")?.let { "핫스팟 ${it.toInt()}°C" }, g?.f("powerW")?.let { "${it.toInt()} W" },
                    g?.f("memUsedMB")?.let { u -> "VRAM ${(u / 1024).fmt(1)}/${((g.f("memTotalMB") ?: 0f) / 1024).fmt(0)} GB" }, g?.f("fanRpm")?.let { "팬 ${it.toInt()} rpm" }))
            Metric("메모리", "${r?.f("usedGB")?.fmt(1)} / ${r?.f("totalGB")?.fmt(1)} GB", r?.f("load"), "%", ram, Color(0xFFAB4ABA), Modifier.weight(1f))
        }
        Row(horizontalArrangement = Arrangement.spacedBy(14.dp)) {
            SectionCard("온도", Modifier.weight(1f)) {
                Legend(listOf("CPU" to Color(0xFF3E63DD), "GPU" to Color(0xFF3DD68C)))
                Chart(listOf(cpuT to Color(0xFF3E63DD), gpuT to Color(0xFF3DD68C)), Modifier.fillMaxWidth().height(120.dp), fixedMax = 100f)
                if (c?.f("temp") == null) Text("CPU 온도는 호스트를 관리자 권한으로 실행해야 보입니다.", color = TextSub, fontSize = 11.sp)
            }
            SectionCard("네트워크", Modifier.weight(1f)) {
                Text("↓ ${fmtRate(n?.optDouble("downBps") ?: 0.0)}   ↑ ${fmtRate(n?.optDouble("upBps") ?: 0.0)}", fontWeight = FontWeight.SemiBold)
                Legend(listOf("받기" to Color(0xFF12A594), "보내기" to Color(0xFFF76B15)))
                Chart(listOf(down to Color(0xFF12A594), up to Color(0xFFF76B15)), Modifier.fillMaxWidth().height(100.dp))
            }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(14.dp)) {
            SectionCard("CPU 코어", Modifier.weight(1f)) {
                val cores = c?.optJSONArray("cores")
                Row(Modifier.fillMaxWidth().height(90.dp), horizontalArrangement = Arrangement.spacedBy(4.dp), verticalAlignment = Alignment.Bottom) {
                    for (i in 0 until (cores?.length() ?: 0)) {
                        val v = cores!!.optDouble(i, 0.0).toFloat().coerceIn(0f, 100f)
                        Box(Modifier.weight(1f).fillMaxHeight().background(Surface2, RoundedCornerShape(4.dp)), contentAlignment = Alignment.BottomCenter) {
                            Box(Modifier.fillMaxWidth().fillMaxHeight(v / 100f).background(Color(0xFF3E63DD), RoundedCornerShape(4.dp)))
                        }
                    }
                }
            }
            SectionCard("디스크", Modifier.weight(1f)) {
                val vols = o.optJSONArray("volumes")
                for (i in 0 until (vols?.length() ?: 0)) {
                    val v = vols!!.getJSONObject(i)
                    val total = v.optDouble("totalGB"); val free = v.optDouble("freeGB"); val used = ((total - free) / total).toFloat()
                    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(vertical = 3.dp)) {
                        Text("${v.optString("name")} ${v.optString("label")}", fontSize = 13.sp, modifier = Modifier.width(120.dp), maxLines = 1)
                        LinearProgressIndicator(progress = { used }, modifier = Modifier.weight(1f).height(8.dp), color = if (used > 0.9f) Bad else Accent, trackColor = Surface2)
                        Text(" ${free.toInt()} GB 남음", fontSize = 12.sp, color = TextSub, modifier = Modifier.width(96.dp))
                    }
                }
                val disks = o.optJSONArray("disks")
                for (i in 0 until (disks?.length() ?: 0)) {
                    val d = disks!!.getJSONObject(i)
                    Text("${d.optString("name")} · ${d.f("temp")?.let { "${it.toInt()}°C · " } ?: ""}활동 ${d.f("activity")?.toInt() ?: 0}%", fontSize = 12.sp, color = TextSub)
                }
            }
        }
        SectionCard("CPU 를 많이 쓰는 프로그램") {
            val top = o.optJSONArray("top")
            for (i in 0 until (top?.length() ?: 0)) {
                val p = top!!.getJSONObject(i)
                Row(Modifier.fillMaxWidth().padding(vertical = 3.dp)) {
                    Text(p.optString("name"), modifier = Modifier.weight(1f))
                    Text("${p.optDouble("cpu").fmt(1)}%", modifier = Modifier.width(70.dp), color = TextSub)
                    Text("${p.optLong("memMB")} MB", modifier = Modifier.width(90.dp), color = TextSub)
                }
            }
        }
    }
}

private fun Number.fmt(d: Int) = "%.${d}f".format(this.toDouble())

@Composable
private fun Metric(title: String, sub: String, value: Float?, unit: String, series: Series, color: Color, modifier: Modifier, extra: List<String> = emptyList()) {
    SectionCard(modifier = modifier) {
        Row(verticalAlignment = Alignment.Bottom) {
            Text(title, fontWeight = FontWeight.SemiBold, color = TextSub, modifier = Modifier.weight(1f))
            Text(value?.let { "${it.toInt()}$unit" } ?: "—", fontSize = 30.sp, fontWeight = FontWeight.Bold, color = color)
        }
        Text(sub, fontSize = 12.sp, color = TextSub, maxLines = 1)
        Spacer(Modifier.height(6.dp))
        Chart(listOf(series to color), Modifier.fillMaxWidth().height(70.dp), fixedMax = series.max, fill = true)
        if (extra.isNotEmpty()) Text(extra.joinToString(" · "), fontSize = 12.sp, color = TextMain, modifier = Modifier.padding(top = 6.dp))
    }
}

@Composable
private fun Legend(items: List<Pair<String, Color>>) {
    Row(Modifier.padding(bottom = 4.dp)) {
        items.forEach { (l, c) -> Box(Modifier.padding(top = 5.dp).size(10.dp).background(c, RoundedCornerShape(2.dp))); Text(" $l   ", fontSize = 12.sp, color = TextSub) }
    }
}

@Composable
fun Chart(series: List<Pair<Series, Color>>, modifier: Modifier, fixedMax: Float? = null, fill: Boolean = false) {
    Canvas(modifier.background(Surface2.copy(alpha = 0.5f), RoundedCornerShape(8.dp))) {
        val all = series.flatMap { it.first.values }.filter { !it.isNaN() }
        val max = fixedMax ?: (all.maxOrNull()?.coerceAtLeast(1f) ?: 1f) * 1.15f
        for (k in 1..3) drawLine(Color.White.copy(alpha = 0.05f), Offset(0f, size.height * k / 4), Offset(size.width, size.height * k / 4))
        series.forEach { (s, color) ->
            val v = s.values
            if (v.size < 2) return@forEach
            val path = Path(); var started = false; var lastX = 0f
            v.forEachIndexed { i, y ->
                if (y.isNaN()) return@forEachIndexed
                val x = size.width * (i + HISTORY - v.size) / (HISTORY - 1)
                val py = size.height * (1 - (y / max).coerceIn(0f, 1f))
                if (!started) { path.moveTo(x, py); started = true } else path.lineTo(x, py)
                lastX = x
            }
            if (!started) return@forEach
            if (fill) {
                val f = Path().apply { addPath(path); lineTo(lastX, size.height); lineTo(size.width * (HISTORY - v.size) / (HISTORY - 1), size.height); close() }
                drawPath(f, color.copy(alpha = 0.18f))
            }
            drawPath(path, color, style = Stroke(width = 2.5f))
        }
    }
}

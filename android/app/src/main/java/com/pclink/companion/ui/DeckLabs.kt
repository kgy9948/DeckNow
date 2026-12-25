package com.pclink.companion.ui

import android.content.Context
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.OutlinedButton
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import org.json.JSONObject
import kotlin.math.atan2
import kotlin.math.hypot
import kotlin.math.roundToInt

/** 실험실 '기울여 조절': 슬라이더 · 다이얼을 누른 채 기기를 왼쪽 · 오른쪽으로 기울인다. 누르고 있는 동안만 센서를 쓴다 */
object Tilt {
    /** 지금 누르고 있는 버튼 (없으면 null) */
    var held by mutableStateOf<JSONObject?>(null)
    /** 화면에 보일 글자: 슬라이더 값 또는 다이얼 칸 수 */
    var text by mutableStateOf("")
    /** 처음 각도에서 이만큼(도)은 가만히 있는 것으로 봄 */
    private const val DEAD = 4f
    /** 1도에 슬라이더 2.2%, 다이얼은 8도에 한 칸 */
    fun slider(start: Int, deg: Float): Int = (start + dead(deg) * 2.2f).roundToInt().coerceIn(0, 100)
    fun steps(deg: Float): Int = (dead(deg) / 8f).toInt()
    private fun dead(d: Float) = if (d > DEAD) d - DEAD else if (d < -DEAD) d + DEAD else 0f
    /** 중력 → 왼쪽/오른쪽으로 기울인 각도 (화면을 돌려 쓰는 것까지) */
    fun roll(x: Float, y: Float, z: Float, rotation: Int): Float {
        val (sx, sy) = when (rotation) { 1 -> -y to x; 2 -> -x to -y; 3 -> y to -x; else -> x to y }
        return -Math.toDegrees(atan2(sx.toDouble(), hypot(sy, z).toDouble())).toFloat()
    }
    fun has(ctx: Context): Boolean = sensor(ctx.getSystemService(Context.SENSOR_SERVICE) as SensorManager) != null
    fun sensor(sm: SensorManager): Sensor? = sm.getDefaultSensor(Sensor.TYPE_GRAVITY) ?: sm.getDefaultSensor(Sensor.TYPE_ACCELEROMETER)
}

@Composable
fun TiltEffect(start: (JSONObject) -> Int, onSlide: (JSONObject, Float) -> Unit, onStep: (JSONObject, Int) -> Unit) {
    val b = Tilt.held ?: return
    val ctx = LocalContext.current
    val slide by rememberUpdatedState(onSlide); val step by rememberUpdatedState(onStep)
    DisposableEffect(b) {
        val sm = ctx.getSystemService(Context.SENSOR_SERVICE) as SensorManager
        @Suppress("DEPRECATION") val rot = (ctx.getSystemService(Context.WINDOW_SERVICE) as android.view.WindowManager).defaultDisplay.rotation
        val first = start(b); var zero = Float.NaN; var smooth = 0f; var done = 0; var sent = first
        val slider = b.kind() == "slider" && b.optJSONObject("slider")?.optString("target") != "steps"
        Tilt.text = if (slider) "$first%" else "0"
        val l = object : SensorEventListener {
            override fun onSensorChanged(e: SensorEvent) {
                val r = Tilt.roll(e.values[0], e.values[1], e.values[2], rot)
                if (zero.isNaN()) { zero = r; smooth = r; return }
                smooth += (r - smooth) * 0.25f
                val d = smooth - zero
                if (slider) { val v = Tilt.slider(first, d); if (v != sent) { sent = v; slide(b, v / 100f); Tilt.text = "$v%" } }
                else { val n = Tilt.steps(d); while (done < n) { done++; step(b, 1) }; while (done > n) { done--; step(b, -1) }; Tilt.text = if (n > 0) "+$n" else "$n" }
            }
            override fun onAccuracyChanged(s: Sensor?, a: Int) {}
        }
        Tilt.sensor(sm)?.let { sm.registerListener(l, it, SensorManager.SENSOR_DELAY_GAME) }
        onDispose { sm.unregisterListener(l) }
    }
}

/** 실험실 '누르는 세기 · 길이로 나누기': 짧게 = 누르기, 길게(세게) = 길게 누르기, 더 길게(아주 세게) = 더 길게 누르기. 뗄 때 정해진다 */
object PressSplit {
    /** 0 = 누르기 · 1 = 길게 · 2 = 더 길게. 없는 동작은 아래 단계로 */
    fun level(b: JSONObject, ms: Long, longMs: Long, force: Float, light: Float, hard: Float): Int {
        val byForce = hard - light >= MIN_RANGE
        val raw = if (byForce) { val f = (force - light) / (hard - light); if (f >= 0.85f) 2 else if (f >= 0.5f) 1 else 0 }
            else if (ms >= longMs * 5 / 2) 2 else if (ms >= longMs) 1 else 0
        return when { raw == 2 && b.has("deepAction") -> 2; raw >= 1 && b.has("longAction") -> 1; else -> 0 }
    }
    const val MIN_RANGE = 0.12f
    fun applies(b: JSONObject) = Experiments.pressSplit && (b.has("longAction") || b.has("deepAction")) && (b.kind() == "button" || b.kind() == "toggle")
    /** 지금 누르고 있는 버튼 id 와 떼면 실행될 단계 */
    var heldId by mutableStateOf(""); var heldLevel by mutableIntStateOf(0)
}

/** 세기 재기: 살살 · 세게 눌러 보고 이 기기가 세기를 알려 주는지 확인 */
@Composable
fun PressCalibrate() {
    var lo by remember { mutableFloatStateOf(Float.MAX_VALUE) }; var hi by remember { mutableFloatStateOf(0f) }; var now by remember { mutableFloatStateOf(0f) }; var n by remember { mutableIntStateOf(0) }
    Column(Modifier.padding(start = 38.dp, bottom = 8.dp)) {
        Text(if (Experiments.pressHard - Experiments.pressLight >= PressSplit.MIN_RANGE) "지금: 세기로 나눔" else "지금: 길이로 나눔", fontSize = 12.sp, color = TextSub)
        Box(Modifier.padding(vertical = 6.dp).fillMaxWidth().height(64.dp).clip(RoundedCornerShape(12.dp)).background(Surface2).pointerInput(Unit) {
            awaitEachGesture {
                val d = awaitFirstDown(); d.consume(); var top = d.pressure; now = top
                while (true) { val c = awaitPointerEvent().changes.firstOrNull { it.id == d.id } ?: break; if (!c.pressed) break; now = c.pressure; top = maxOf(top, c.pressure); c.consume() }
                lo = minOf(lo, top); hi = maxOf(hi, top); n++; now = 0f
            }
        }, contentAlignment = Alignment.Center) {
            if (now > 0f) Box(Modifier.align(Alignment.CenterStart).fillMaxHeight().fillMaxWidth(now.coerceIn(0f, 1f)).background(Accent.copy(alpha = 0.35f)))
            Text(if (n == 0) "여기를 살살, 그다음 세게 눌러 보세요" else if (hi - lo >= PressSplit.MIN_RANGE) "세기 차이를 느꼈습니다" else if (n < 3) "더 세게도 눌러 보세요" else "이 기기는 누르는 세기를 알려 주지 않습니다. 길이로 나눕니다", fontSize = 13.sp)
        }
        Row {
            OutlinedButton(enabled = n > 1 && hi - lo >= PressSplit.MIN_RANGE, onClick = { Experiments.pressLight = lo; Experiments.pressHard = hi; Experiments.save() }) { Text("세기로 나누기") }
            Spacer(Modifier.width(8.dp))
            OutlinedButton(onClick = { Experiments.pressLight = 0f; Experiments.pressHard = 0f; Experiments.save(); n = 0; lo = Float.MAX_VALUE; hi = 0f }) { Text("길이로 나누기") }
        }
    }
}

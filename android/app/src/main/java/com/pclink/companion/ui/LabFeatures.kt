package com.pclink.companion.ui

import android.content.Context
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.speech.tts.TextToSpeech
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.ui.platform.LocalContext
import java.util.Locale

/**
 * 실험실 (폰 · 태블릿). 설정 키 lab.speak · lab.proximityWake (Experiments). 꺼져 있으면 아무 것도 만들지 않는다.
 *  - 버튼 결과 읽어 주기: 덱 버튼을 누른 결과(예: "볼륨 40", "HTTP 200")를 기기 TTS 로 읽음
 *  - 손을 가까이 대면 깨우기: 화면 보호기 중 근접 센서 앞에 손을 대면 보호기를 끔
 */
object LabSpeech {
    private var tts: TextToSpeech? = null
    private var ready = false
    private var pending: String? = null

    fun say(ctx: Context, text: String) {
        if (!Experiments.speak || text.isBlank()) return
        val t = tts
        if (t == null) {
            pending = text
            tts = TextToSpeech(ctx.applicationContext) { st ->
                ready = st == TextToSpeech.SUCCESS
                if (ready) { tts?.language = if (I18n.en) Locale.ENGLISH else Locale.KOREAN; pending?.let { speakNow(it) }; pending = null }
            }
            return
        }
        if (ready) speakNow(text) else pending = text
    }

    private fun speakNow(text: String) {
        // 화면에 보이는 말 그대로 (영어 화면이면 영어 문장). 너무 길면 앞부분만
        tts?.speak(tr(text).take(120), TextToSpeech.QUEUE_FLUSH, null, "decknow-lab")
    }

    /** 실험실에서 끄면 TTS 엔진을 놓아 줌 */
    fun release() { tts?.shutdown(); tts = null; ready = false; pending = null }
}

/** 근접 센서: 화면 보호기 중에 '가까움'이 되면 깨운다. 실험실에서 켰을 때만 센서를 등록 */
@Composable
fun ProximityWakeEffect() {
    val ctx = LocalContext.current
    DisposableEffect(Experiments.proximityWake) {
        if (!Experiments.proximityWake) return@DisposableEffect onDispose { }
        val sm = ctx.getSystemService(Context.SENSOR_SERVICE) as SensorManager
        val sensor = sm.getDefaultSensor(Sensor.TYPE_PROXIMITY)
        val listener = object : SensorEventListener {
            override fun onSensorChanged(e: SensorEvent) {
                val near = e.values.isNotEmpty() && e.values[0] < minOf(5f, e.sensor.maximumRange)
                if (near && Idle.saverOn) Idle.touch()
            }
            override fun onAccuracyChanged(s: Sensor?, a: Int) {}
        }
        if (sensor != null) sm.registerListener(listener, sensor, SensorManager.SENSOR_DELAY_NORMAL)
        onDispose { sm.unregisterListener(listener) }
    }
}

/** 이 기기에 근접 센서가 있는지 (설정에 안내용) */
fun hasProximitySensor(ctx: Context): Boolean =
    (ctx.getSystemService(Context.SENSOR_SERVICE) as SensorManager).getDefaultSensor(Sensor.TYPE_PROXIMITY) != null

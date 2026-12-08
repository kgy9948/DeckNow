package com.pclink.companion.ui

import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.pclink.companion.net.PcClient
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import okio.ByteString
import org.json.JSONObject

/**
 * PC 소리를 태블릿으로 (실험적). 호스트 /ws/audio 가 보내는 16비트 PCM 을 AudioTrack 으로 바로 재생한다.
 * 앱 어디서든 켜고 끌 수 있도록 하나만 둔다.
 */
object PcAudio {
    var on by mutableStateOf(false); private set
    var status by mutableStateOf(""); private set
    private var ws: WebSocket? = null
    private var track: AudioTrack? = null
    private val lock = Any()

    fun toggle() = if (on) stop() else start()

    fun start() {
        if (on || PcClient.host == null) return
        on = true; status = "연결 중…"
        ws = PcClient.webSocket("/ws/audio", object : WebSocketListener() {
            override fun onMessage(webSocket: WebSocket, text: String) {
                val o = JSONObject(text)
                if (o.optString("type") != "info") return
                val rate = o.optInt("rate", 48000); val ch = o.optInt("channels", 2)
                val mask = if (ch == 1) AudioFormat.CHANNEL_OUT_MONO else AudioFormat.CHANNEL_OUT_STEREO
                val min = AudioTrack.getMinBufferSize(rate, mask, AudioFormat.ENCODING_PCM_16BIT)
                synchronized(lock) {
                    track?.release()
                    track = AudioTrack.Builder()
                        .setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_MUSIC).build())
                        .setAudioFormat(AudioFormat.Builder().setSampleRate(rate).setChannelMask(mask).setEncoding(AudioFormat.ENCODING_PCM_16BIT).build())
                        .setBufferSizeInBytes(maxOf(min * 2, rate * ch * 2 / 10))
                        .setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
                        .setTransferMode(AudioTrack.MODE_STREAM).build().also { it.play() }
                }
                status = "PC 소리 재생 중 · ${rate / 1000}kHz"
            }
            override fun onMessage(webSocket: WebSocket, bytes: ByteString) {
                val t = synchronized(lock) { track } ?: return
                val b = bytes.toByteArray()
                // 쌓이면 지연이 늘어나므로 막히지 않게 쓴다
                t.write(b, 0, b.size, AudioTrack.WRITE_NON_BLOCKING)
            }
            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) { status = "연결 끊김: ${t.message}"; cleanup() }
            override fun onClosed(webSocket: WebSocket, code: Int, reason: String) { cleanup() }
        })
    }

    fun stop() { ws?.close(1000, "bye"); cleanup(); status = "" }

    private fun cleanup() {
        synchronized(lock) { try { track?.stop() } catch (_: Exception) {}; track?.release(); track = null }
        ws = null; on = false
    }
}

package com.pclink.companion.ui

import android.content.Context
import android.graphics.SurfaceTexture
import android.media.MediaCodec
import android.media.MediaFormat
import android.os.Build
import android.net.Uri
import android.view.Surface
import android.view.TextureView
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.input.pointer.positionChange
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import com.pclink.companion.UiPrefs
import com.pclink.companion.net.InputChannel
import com.pclink.companion.net.PcClient
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import okio.ByteString
import org.json.JSONObject
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit
import kotlin.math.abs
import kotlin.math.ceil
import kotlin.math.hypot
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt
import kotlin.math.sqrt
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

/* ─────────────────────────────────────────────────────────────
 *  미니 모니터 설정 (화면 표시 방식 · 프레임 · 해상도 · 화질)
 * ───────────────────────────────────────────────────────────── */

enum class ViewMode(val label: String, val desc: String) {
    Fit("이 기기에 맞춤", "PC 화면 전체가 보이게 맞춥니다 (남는 곳은 검은 띠)."),
    Fill("꽉 채우기 (잘림)", "비율을 지키며 이 기기 화면을 꽉 채웁니다. PC 화면과 비율이 다르면 가장자리가 조금 잘립니다."),
    Stretch("늘려 채우기", "잘리는 곳 없이 기기 화면 전체에 맞춰 늘립니다 (비율이 조금 달라짐)."),
    Small("작은 창", "작은 창으로 띄워 두고 다른 탭(덱·믹서 등)을 쓰는 동안에도 계속 보입니다.")
}

enum class MultiLayout(val label: String) { Single("하나씩"), Grid("모두 · 격자"), Arrange("모두 · 실제 배치") }

object MonitorPrefs {
    private lateinit var p: android.content.SharedPreferences
    val resChoices = listOf(960 to "540p", 1280 to "720p", 1600 to "900p", 1920 to "1080p", 2560 to "1440p", 0 to "원본")
    val fpsChoices = listOf(15, 30, 60, 90, 120, 144)
    val kbpsChoices = listOf(0, 3000, 6000, 10000, 15000, 20000, 30000, 40000, 60000)
    val qualityChoices = listOf("절약", "균형", "선명", "최고")
    private val bpp = listOf(0.05, 0.09, 0.14, 0.22)

    var resLimit by mutableIntStateOf(1920)
    var fps by mutableIntStateOf(60)
    var quality by mutableIntStateOf(1)
    /** 0 = 화질 단계로 자동 계산, 그 외 = 직접 정한 비트레이트(kbps) */
    var customKbps by mutableIntStateOf(0)
    var mode by mutableStateOf(ViewMode.Fit)
    var layout by mutableStateOf(MultiLayout.Single)
    var control by mutableStateOf(true)
    var prewarm by mutableStateOf(true)
    var keybar by mutableStateOf(false)
    var lastName by mutableStateOf("")
    var secPos by mutableStateOf("right")
    /** 모니터로 쓰기: "" = 새 가상 모니터를 만든다, 그 외 = 이 이름의 PC 모니터(물리)를 그대로 띄운다 */
    var secTarget by mutableStateOf("")
    // 보기별 스트리밍 설정: 여러 화면 / 작은 창 (해상도 -1 = 자동, 0 = 원본 · 비트레이트 0 = 자동)
    var multiRes by mutableIntStateOf(-1)
    var multiFps by mutableIntStateOf(30)
    var multiKbps by mutableIntStateOf(0)
    var smallRes by mutableIntStateOf(1280)
    var smallFps by mutableIntStateOf(30)
    var smallKbps by mutableIntStateOf(0)
    // 작은 창 위치 · 크기 (화면 비율)
    var smallX by mutableFloatStateOf(0.6f)
    var smallY by mutableFloatStateOf(0.55f)
    var smallW by mutableFloatStateOf(0.36f)

    fun init(ctx: Context) {
        p = ctx.getSharedPreferences("pclink", Context.MODE_PRIVATE)
        resLimit = p.getInt("m_res", 1920); fps = p.getInt("m_fps", 60); quality = p.getInt("m_q", 1); customKbps = p.getInt("m_kbps", 0)
        mode = ViewMode.entries.firstOrNull { it.name == p.getString("m_mode", null) } ?: ViewMode.Fit
        layout = MultiLayout.entries.firstOrNull { it.name == p.getString("m_layout", null) } ?: MultiLayout.Single
        control = p.getBoolean("m_ctl", true); prewarm = p.getBoolean("m_warm", true); keybar = p.getBoolean("m_keys", false)
        lastName = p.getString("m_last", "") ?: ""; secPos = p.getString("m_sec", "right") ?: "right"
        secTarget = p.getString("m_sectgt", "") ?: ""
        smallX = p.getFloat("m_sx", 0.6f); smallY = p.getFloat("m_sy", 0.55f); smallW = p.getFloat("m_sw", 0.36f)
        multiRes = p.getInt("m_mres", -1); multiFps = p.getInt("m_mfps", 30); multiKbps = p.getInt("m_mkbps", 0)
        smallRes = p.getInt("m_sres", 1280); smallFps = p.getInt("m_sfps", 30); smallKbps = p.getInt("m_skbps", 0)
    }
    fun save() {
        p.edit().putInt("m_res", resLimit).putInt("m_fps", fps).putInt("m_q", quality).putInt("m_kbps", customKbps).putString("m_mode", mode.name)
            .putString("m_layout", layout.name).putBoolean("m_ctl", control).putBoolean("m_warm", prewarm).putBoolean("m_keys", keybar)
            .putString("m_last", lastName).putString("m_sec", secPos).putString("m_sectgt", secTarget)
            .putFloat("m_sx", smallX).putFloat("m_sy", smallY).putFloat("m_sw", smallW)
            .putInt("m_mres", multiRes).putInt("m_mfps", multiFps).putInt("m_mkbps", multiKbps)
            .putInt("m_sres", smallRes).putInt("m_sfps", smallFps).putInt("m_skbps", smallKbps).apply()
    }
    /** 요청 너비 (원본은 큰 값 → 호스트가 모니터 원본 크기로 줄임) */
    val reqWidth get() = if (resLimit == 0) 3840 else resLimit
    /** 화질별 비트레이트: 너비·프레임에 비례 (같은 설정이면 모든 모니터가 같은 값 → 미리 준비한 스트림과 맞음) */
    fun kbps(w: Int = reqWidth, f: Int = fps, q: Int = quality): Int {
        if (customKbps > 0) {
            // 직접 정한 값: 여러 모니터·작은 창처럼 작게 받을 때는 화면 크기·프레임 비율만큼 줄인다
            val k = (w.toDouble() / reqWidth).let { it * it } * (f.toDouble() / fps)
            return (customKbps * k.coerceAtMost(1.0)).roundToInt().coerceIn(1000, 150000)
        }
        return autoKbps(w, f, q)
    }
    /** 화질 단계로 계산한 비트레이트 */
    fun autoKbps(w: Int, f: Int, q: Int = quality): Int {
        val h = w * 9 / 16
        return (w.toDouble() * h * f * bpp[q] / 1000).roundToInt().coerceIn(1500, 60000)
    }

    /** 실제로 요청할 값 (보기별 설정 + 리소스 제한) */
    data class Req(val w: Int, val fps: Int, val kbps: Int)
    fun single(): Req { val w = ResLimit.capW(reqWidth); val f = ResLimit.capF(fps); return Req(w, f, ResLimit.capK(kbps(w, f))) }
    fun multi(count: Int): Req {
        val base = when (multiRes) { -1 -> if (count <= 2) 1600 else 1280; 0 -> 3840; else -> multiRes }
        val w = ResLimit.capW(base); val f = ResLimit.capF(multiFps)
        return Req(w, f, ResLimit.capK(if (multiKbps > 0) multiKbps else autoKbps(w, f)))
    }
    fun small(): Req {
        val w = ResLimit.capW(if (smallRes == 0) 3840 else smallRes); val f = ResLimit.capF(smallFps)
        return Req(w, f, ResLimit.capK(if (smallKbps > 0) smallKbps else autoKbps(w, f)))
    }
}

/**
 * H.264(Annex-B) 액세스 유닛을 받아 MediaCodec 으로 Surface 에 바로 그린다 (초저지연 설정).
 */
class H264Player(private val surface: Surface, val width: Int, val height: Int) {
    private val codec = MediaCodec.createDecoderByType(MediaFormat.MIMETYPE_VIDEO_AVC)
    private val queue = LinkedBlockingQueue<ByteArray>(120)
    @Volatile private var running = true
    @Volatile var frames = 0; private set
    @Volatile var dropped = 0; private set
    @Volatile private var needKey = true   // 처음은 키프레임(SPS)부터
    private val feeder: Thread
    private val drainer: Thread

    init {
        val fmt = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, width, height)
        if (Build.VERSION.SDK_INT >= 30) fmt.setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
        fmt.setInteger(MediaFormat.KEY_PRIORITY, 0)
        fmt.setInteger(MediaFormat.KEY_OPERATING_RATE, Short.MAX_VALUE.toInt())
        // 키프레임이 기본 입력 버퍼보다 크면 통째로 버려져 화면이 깨진다 → 넉넉하게
        fmt.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, maxOf(width * height * 3 / 2, 2 * 1024 * 1024))
        codec.configure(fmt, surface, null, 0)
        codec.start()
        feeder = Thread({
            var pts = 0L
            while (running) {
                val au = try { queue.poll(200, TimeUnit.MILLISECONDS) } catch (_: InterruptedException) { null } ?: continue
                // 한 프레임이라도 빠지면 다음 키프레임까지 깨진 화면이 나오므로, 그동안은 넣지 않는다 (마지막 정상 화면 유지)
                if (needKey) { if (!isKey(au)) { dropped++; continue }; needKey = false }
                try {
                    val idx = codec.dequeueInputBuffer(50_000)
                    if (idx < 0) { dropped++; needKey = true; continue }
                    val buf = codec.getInputBuffer(idx) ?: continue
                    buf.clear()
                    if (au.size > buf.capacity()) { codec.queueInputBuffer(idx, 0, 0, pts, 0); dropped++; needKey = true; continue }
                    buf.put(au)
                    codec.queueInputBuffer(idx, 0, au.size, pts, 0)
                    pts += 16_666
                } catch (_: Exception) { if (!running) break }
            }
        }, "h264-feed").apply { start() }
        drainer = Thread({
            val info = MediaCodec.BufferInfo()
            while (running) {
                try {
                    val out = codec.dequeueOutputBuffer(info, 100_000)
                    if (out >= 0) { codec.releaseOutputBuffer(out, true); frames++ }
                } catch (_: Exception) { if (!running) break }
            }
        }, "h264-drain").apply { start() }
    }

    fun push(au: ByteArray) {
        // 밀리면 오래된 프레임을 버려 지연이 쌓이지 않게 (다음 키프레임부터 다시)
        if (!queue.offer(au)) { queue.clear(); dropped++; needKey = true; queue.offer(au) }
    }

    companion object {
        /** SPS(7) 또는 IDR(5) 이 있으면 키프레임 */
        fun isKey(d: ByteArray): Boolean {
            var i = 0
            while (i + 3 < d.size) {
                if (d[i].toInt() == 0 && d[i + 1].toInt() == 0 && d[i + 2].toInt() == 1) {
                    val t = d[i + 3].toInt() and 0x1F
                    if (t == 5 || t == 7) return true
                    if (t == 1) return false
                    i += 3
                } else i++
            }
            return false
        }
    }

    fun release() {
        running = false
        feeder.interrupt()
        try { feeder.join(300); drainer.join(300) } catch (_: Exception) {}
        try { codec.stop() } catch (_: Exception) {}
        try { codec.release() } catch (_: Exception) {}
    }
}

/** 스트림 대상: 모니터 번호 또는 창 (hwnd) */
data class StreamTarget(val monitor: Int, val hwnd: Long = 0L, val title: String = "")

/** 확대/이동 상태 (두 손가락으로 벌리기) */
class ZoomState {
    var scale by mutableFloatStateOf(1f)
    var tx by mutableFloatStateOf(0f)
    var ty by mutableFloatStateOf(0f)
    fun reset() { scale = 1f; tx = 0f; ty = 0f }
}

/**
 * PC 화면 하나를 보여 주는 뷰: 스트림 연결 · 디코더 · 맞춤/채움 · 확대 · 터치 입력.
 * TextureView 를 써서 잘라내기·확대가 다른 UI 를 덮지 않게 한다.
 */
@Composable
fun StreamView(
    target: StreamTarget, w: Int, fps: Int, kbps: Int, mode: ViewMode, control: Boolean,
    input: InputChannel?, modifier: Modifier = Modifier, zoom: ZoomState? = null,
    reconnect: Int = 0, onStat: (String) -> Unit = {}, onTap: (() -> Unit)? = null
) {
    var surface by remember { mutableStateOf<Surface?>(null) }
    var info by remember { mutableStateOf<JSONObject?>(null) }
    var box by remember { mutableStateOf(IntSize.Zero) }
    var retryKey by remember { mutableIntStateOf(0) }
    val onStatState = rememberUpdatedState(onStat)

    DisposableEffect(surface, target, w, fps, kbps, reconnect, retryKey) {
        val s = surface
        var ws: WebSocket? = null
        var player: H264Player? = null
        val lock = Any()
        var disposed = false
        var lostOnce = false
        val main = android.os.Handler(android.os.Looper.getMainLooper())
        val retry = Runnable { if (!disposed) retryKey++ }
        fun lost(msg: String) {
            synchronized(lock) { if (disposed || lostOnce) return; lostOnce = true; player?.release(); player = null }
            onStatState.value("$msg · 2초 뒤 다시 연결")
            main.postDelayed(retry, 2000)
        }
        var bytes = 0L
        var lastT = System.currentTimeMillis(); var lastF = 0
        var lastFrameAt = 0L
        val watchdog = object : Runnable {
            override fun run() {
                if (disposed) return
                val t0 = lastFrameAt
                if (target.hwnd == 0L && t0 > 0 && System.currentTimeMillis() - t0 > 5000) { ws?.cancel(); lost("화면이 멈춰 다시 연결합니다"); return }
                main.postDelayed(this, 2000)
            }
        }
        if (s != null) {
            onStatState.value("연결 중…")
            val q = if (target.hwnd != 0L) "hwnd=${target.hwnd}" else "monitor=${target.monitor}"
            ws = PcClient.webSocket("/ws/screen?$q&w=$w&fps=$fps&kbps=$kbps", object : WebSocketListener() {
                override fun onMessage(webSocket: WebSocket, text: String) {
                    val o = JSONObject(text)
                    if (o.optString("type") == "info") {
                        var ok: Boolean
                        synchronized(lock) {
                            if (disposed) return
                            info = o
                            player?.release(); player = null
                            player = try { H264Player(s, o.optInt("width"), o.optInt("height")) } catch (e: Exception) { null }
                            ok = player != null
                        }
                        if (!ok) { webSocket.close(1000, "decoder"); lost("디코더를 열지 못했습니다") }
                        else {
                            lastFrameAt = System.currentTimeMillis()   // 첫 프레임까지도 5초 안에 와야 함
                            main.removeCallbacks(watchdog); main.postDelayed(watchdog, 2000)
                            val got = o.optInt("kbps"); val capNote = if (got in 1 until kbps) " · PC 상한 때문에 ${"%.1f".format(got / 1000.0)}Mbps" else ""
                            onStatState.value("${o.optInt("width")}×${o.optInt("height")} · ${if (o.optBoolean("warm")) "미리 준비됨 · 바로 표시" else "시작 중…"}$capNote")
                        }
                    }
                }
                override fun onMessage(webSocket: WebSocket, bytes2: ByteString) {
                    val pl = synchronized(lock) { if (disposed) null else player } ?: return
                    bytes += bytes2.size
                    lastFrameAt = System.currentTimeMillis()
                    pl.push(bytes2.toByteArray())
                    val now = System.currentTimeMillis()
                    if (now - lastT >= 1000) {
                        val f = pl.frames
                        val i = info
                        onStatState.value("${i?.optInt("width")}×${i?.optInt("height")} · ${((f - lastF) * 1000 / (now - lastT))} fps · ${"%.1f".format(bytes * 8 / 1e6 / ((now - lastT) / 1000.0))} Mbps · ${i?.optString("encoder")}" + if (pl.dropped > 0) " · 버림 ${pl.dropped}" else "")
                        lastF = f; lastT = now; bytes = 0
                    }
                }
                override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) {
                    if (response?.code == 403) lost("PC 에서 '화면 보기' 기능을 꺼 두었습니다 (PC 의 TapDeck 창 → 기능 허용)")
                    else lost("연결 끊김" + (t.message?.let { ": $it" } ?: ""))
                }
                override fun onClosed(webSocket: WebSocket, code: Int, reason: String) { lost("종료됨" + if (reason.isNotBlank()) " ($reason)" else "") }
            })
        }
        onDispose {
            synchronized(lock) { disposed = true; player?.release(); player = null }
            main.removeCallbacks(retry); main.removeCallbacks(watchdog)
            ws?.close(1000, "bye")
        }
    }

    val density = LocalDensity.current
    Box(modifier.background(Color.Black).clipToBounds().onSizeChanged { box = it }, contentAlignment = Alignment.Center) {
        val iw = (info?.optInt("width") ?: 16).coerceAtLeast(1).toFloat(); val ih = (info?.optInt("height") ?: 9).coerceAtLeast(1).toFloat()
        val a = iw / ih
        val bw = box.width.toFloat().coerceAtLeast(1f); val bh = box.height.toFloat().coerceAtLeast(1f)
        val wider = bw / bh > a
        val (cw, ch) = when (mode) {
            ViewMode.Fill -> if (wider) bw to bw / a else bh * a to bh
            ViewMode.Stretch -> bw to bh
            else -> if (wider) bh * a to bh else bw to bw / a
        }
        val z = zoom
        AndroidView(
            factory = { ctx ->
                TextureView(ctx).apply {
                    surfaceTextureListener = object : TextureView.SurfaceTextureListener {
                        override fun onSurfaceTextureAvailable(st: SurfaceTexture, w: Int, h: Int) { surface = Surface(st) }
                        override fun onSurfaceTextureSizeChanged(st: SurfaceTexture, w: Int, h: Int) {}
                        override fun onSurfaceTextureDestroyed(st: SurfaceTexture): Boolean { surface?.release(); surface = null; return true }
                        override fun onSurfaceTextureUpdated(st: SurfaceTexture) {}
                    }
                }
            },
            modifier = Modifier.requiredSize(with(density) { cw.toDp() }, with(density) { ch.toDp() })
                .graphicsLayer { if (z != null) { scaleX = z.scale; scaleY = z.scale; translationX = z.tx; translationY = z.ty } }
        )
        // 터치: 바깥 상자에서 받아 화면 좌표 → PC 좌표로 바꾼다 (맞춤/채움/확대 모두 반영)
        Box(Modifier.matchParentSize().pointerInput(control, target, cw, ch, onTap) {
            awaitEachGesture {
                val d = awaitFirstDown()
                val cx = bw / 2f; val cy = bh / 2f
                fun norm(p: Offset): Pair<Float, Float> {
                    val s = z?.scale ?: 1f
                    val px = cx + (p.x - cx - (z?.tx ?: 0f)) / s; val py = cy + (p.y - cy - (z?.ty ?: 0f)) / s
                    return ((px - (bw - cw) / 2f) / cw).coerceIn(0f, 1f) to ((py - (bh - ch) / 2f) / ch).coerceIn(0f, 1f)
                }
                fun send(p: Offset) { if (control && input != null) { val (x, y) = norm(p); input.moveAbs(x, y, target.monitor, target.hwnd) } }
                send(d.position)
                val start = System.currentTimeMillis()
                var moved = 0f; var dragging = false; var two = false; var twoMode = 0 // 1 확대 2 스크롤
                var scrollAcc = 0f; var prevSpan = 0f; var prevC = Offset.Zero; var spanAcc = 0f; var cAcc = 0f
                while (true) {
                    val ev = awaitPointerEvent()
                    val pressed = ev.changes.filter { it.pressed }
                    if (pressed.isEmpty()) break
                    if (pressed.size >= 2) {
                        val c = Offset(pressed.map { it.position.x }.average().toFloat(), pressed.map { it.position.y }.average().toFloat())
                        val span = hypot(pressed[0].position.x - pressed[1].position.x, pressed[0].position.y - pressed[1].position.y)
                        if (!two) { two = true; prevSpan = span; prevC = c; if (dragging) { input?.button("left", "up"); dragging = false } }
                        else {
                            if (twoMode == 0) {
                                spanAcc += abs(span - prevSpan); cAcc += abs(c.y - prevC.y) + abs(c.x - prevC.x)
                                if (z != null && spanAcc > 40f) twoMode = 1 else if (cAcc > 24f) twoMode = 2
                            }
                            if (twoMode == 1 && z != null && prevSpan > 0f) {
                                val old = z.scale
                                val ns = (old * span / prevSpan).coerceIn(1f, 6f)
                                val gx = c.x - cx; val gy = c.y - cy
                                z.tx = gx - (ns / old) * (gx - z.tx) + (c.x - prevC.x)
                                z.ty = gy - (ns / old) * (gy - z.ty) + (c.y - prevC.y)
                                z.scale = ns
                                val mx = max(0f, (cw * ns - bw) / 2f); val my = max(0f, (ch * ns - bh) / 2f)
                                z.tx = z.tx.coerceIn(-mx, mx); z.ty = z.ty.coerceIn(-my, my)
                                if (ns <= 1.01f) z.reset()
                            } else if (twoMode == 2 && control) {
                                scrollAcc += c.y - prevC.y
                                val steps = (scrollAcc / 8f).toInt()
                                if (steps != 0) { input?.scroll(steps * 30); scrollAcc -= steps * 8f }
                            }
                            prevSpan = span; prevC = c
                        }
                    } else if (!two) {
                        val c = pressed[0]
                        moved += abs(c.positionChange().x) + abs(c.positionChange().y)
                        if (!control) {
                            // 조작 끔 + 확대 중이면 한 손가락으로 이동
                            if (z != null && z.scale > 1f) {
                                val mx = max(0f, (cw * z.scale - bw) / 2f); val my = max(0f, (ch * z.scale - bh) / 2f)
                                z.tx = (z.tx + c.positionChange().x).coerceIn(-mx, mx); z.ty = (z.ty + c.positionChange().y).coerceIn(-my, my)
                            }
                        } else {
                            if (!dragging && moved > 18f) { dragging = true; input?.button("left", "down") }
                            if (dragging) send(c.position)
                        }
                    }
                    ev.changes.forEach { it.consume() }
                }
                when {
                    !control -> if (!two && moved < 18f) onTap?.invoke()
                    dragging -> input?.button("left", "up")
                    two -> {}
                    System.currentTimeMillis() - start > 550 -> input?.button("right")
                    else -> input?.button("left")
                }
            }
        })
    }
}

/** 특수 키 막대: Esc · Tab · Win · 단축키 · 방향키 · 고정 Ctrl/Shift/Alt · 글자 입력 */
@Composable
fun KeyBar(input: InputChannel, modifier: Modifier = Modifier) {
    val sticky = remember { mutableStateMapOf<String, Boolean>() }
    var typing by remember { mutableStateOf(false) }
    DisposableEffect(Unit) { onDispose { sticky.filterValues { it }.keys.forEach { input.keyUp(it) } } }
    LaunchedEffect(input.lost) { sticky.clear() }   // 연결이 끊기면 PC 가 키를 모두 뗀다
    Row(modifier.fillMaxWidth().background(Surface1).horizontalScroll(rememberScrollState()).padding(horizontal = 8.dp, vertical = 6.dp),
        horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
        listOf("ctrl" to "Ctrl", "shift" to "Shift", "alt" to "Alt").forEach { (k, l) ->
            val on = sticky[k] == true
            FilterChip(on, { sticky[k] = !on; if (!on) input.keyDown(k) else input.keyUp(k) }, label = { Text(l) })
        }
        VerticalDivider(Modifier.height(28.dp))
        listOf("esc" to "Esc", "tab" to "Tab", "win" to "⊞ Win", "alt+tab" to "Alt+Tab", "ctrl+c" to "복사", "ctrl+v" to "붙여넣기", "ctrl+z" to "되돌리기",
            "backspace" to "⌫", "delete" to "Del", "enter" to "Enter", "left" to "←", "up" to "↑", "down" to "↓", "right" to "→",
            "home" to "Home", "end" to "End", "pageup" to "PgUp", "pagedown" to "PgDn", "f5" to "F5", "f11" to "F11", "win+d" to "바탕화면", "printscreen" to "PrtSc"
        ).forEach { (k, l) -> AssistChip(onClick = { input.keys(k) }, label = { Text(l, fontSize = 13.sp) }) }
        VerticalDivider(Modifier.height(28.dp))
        AssistChip(onClick = { typing = true }, label = { Text("글자 입력") }, leadingIcon = { Icon(Icons.Filled.Keyboard, null, Modifier.size(18.dp)) })
    }
    if (typing) {
        var text by remember { mutableStateOf("") }; val toast = LocalToaster.current
        fun send(end: String) { if (input.connected) { if ((text + end).isNotEmpty()) input.text(text + end); typing = false } else { input.open(); toast.show("PC 에 연결되어 있지 않아 보내지 못했습니다", true) } }
        AlertDialog(onDismissRequest = { typing = false },
            title = { Text("PC 로 글자 보내기") },
            text = { OutlinedTextField(text, { text = it }, Modifier.fillMaxWidth(), placeholder = { Text("한글·영문·기호 모두 됩니다") }, minLines = 2) },
            confirmButton = { Button(onClick = { send("") }) { Text("보내기") } },
            dismissButton = { TextButton(onClick = { send("\n") }) { Text("보내고 Enter") } })
    }
}

/** 이 태블릿 화면의 실제 해상도 (가로, 세로) */
fun nativeResolution(ctx: Context): Pair<Int, Int> {
    val wm = ctx.getSystemService(android.view.WindowManager::class.java)
    val (w, h) = if (Build.VERSION.SDK_INT >= 30) wm.maximumWindowMetrics.bounds.let { it.width() to it.height() }
        else ctx.resources.displayMetrics.let { it.widthPixels to it.heightPixels }
    return max(w, h) to min(w, h)
}

@Composable
fun MonitorScreen(openTab: (String) -> Unit = {}) {
    val toast = LocalToaster.current
    val ctx = LocalContext.current
    val m = MonitorPrefs
    var monitors by remember { mutableStateOf<List<JSONObject>>(emptyList()) }
    var target by remember { mutableStateOf(StreamTarget(0)) }
    var windows by remember { mutableStateOf<List<JSONObject>>(emptyList()) }
    var stat by remember { mutableStateOf("연결 중…") }
    var reconnect by remember { mutableIntStateOf(0) }
    val zoom = remember { ZoomState() }
    val input = com.pclink.companion.net.rememberInput()
    DisposableEffect(Unit) { onDispose { UiPrefs.immersive = false } }
    val scope = rememberCoroutineScope()
    var showVirtual by remember { mutableStateOf(false) }
    var showSettings by remember { mutableStateOf(false) }
    var winMenu by remember { mutableStateOf(false) }
    var busy by remember { mutableStateOf<String?>(null) }
    var bars by remember { mutableStateOf(true) }   // 전체 화면에서 도구 막대 보이기
    val full = UiPrefs.immersive

    suspend fun loadMonitors(select: String? = null) {
        try {
            val i = PcClient.getJson("/api/info")
            val arr = i.optJSONArray("monitors")
            val list = (0 until (arr?.length() ?: 0)).map { arr!!.getJSONObject(it) }
            monitors = list
            val want = select ?: m.lastName.takeIf { it.isNotEmpty() }
            val idx = when {
                want != null && list.any { it.optString("name") == want } -> list.indexOfFirst { it.optString("name") == want }
                else -> list.indexOfFirst { it.optBoolean("primary") }.coerceAtLeast(0)
            }
            if (target.hwnd == 0L || select != null) target = StreamTarget(idx)
        } catch (e: Exception) { toast.show("PC 정보를 가져오지 못했습니다: ${e.message}", true) }
    }
    LaunchedEffect(Unit) { loadMonitors() }
    fun pick(i: Int) { target = StreamTarget(i); zoom.reset(); monitors.getOrNull(i)?.let { m.lastName = it.optString("name"); m.save() } }

    // 빠른 전환: 모든 모니터 스트림을 PC 에서 미리 준비해 둔다 (바꿀 때 기다림 없이 바로 표시)
    LaunchedEffect(m.prewarm, m.layout, m.reqWidth, m.fps, m.quality, m.customKbps, ResLimit.profile) {
        if (!m.prewarm || !ResLimit.profile.prewarm || m.layout != MultiLayout.Single) return@LaunchedEffect
        while (true) {
            val q = m.single()
            try { PcClient.post("/api/screen/prewarm?w=${q.w}&fps=${q.fps}&kbps=${q.kbps}&seconds=60") } catch (_: Exception) {}
            delay(40_000)
        }
    }
    BackHandler(full) { UiPrefs.immersive = false }
    LaunchedEffect(full, bars) { if (full && bars) { delay(4000); bars = false } }

    // 보조 모니터로 쓰기: 이 태블릿 해상도의 가상 모니터를 만들고(있으면 재사용) 옆에 배치 → 꽉 채운 전체 화면
    fun useAsSecondary() {
        if (busy != null) return
        // 기존(물리) 모니터로 쓰기: 가상 모니터를 만들지 않고 그 모니터를 맞춤 전체 화면 + 터치 조작으로 띄운다
        if (m.secTarget.isNotEmpty()) {
            val i = monitors.indexOfFirst { it.optString("name") == m.secTarget }
            if (i < 0) { toast.show("고른 모니터(${m.secTarget.trimStart('\\', '.')})가 지금 PC 에 없습니다. 모니터로 쓰기 ▾ 에서 다시 고르세요", true); return }
            pick(i)
            m.mode = ViewMode.Fit; m.control = true; m.layout = MultiLayout.Single; m.save()
            UiPrefs.immersive = true; bars = true
            toast.show("${i + 1}번 모니터를 이 기기에 띄웠습니다 (터치로 조작)")
            return
        }
        busy = "보조 모니터 준비 중…"
        scope.launch {
            try {
                val st = PcClient.getJson("/api/vdisplay")
                if (!st.optBoolean("installed") || !st.optBoolean("running")) { toast.show("먼저 가상 모니터 드라이버를 설치하세요", true); showVirtual = true; return@launch }
                val (nw, nh) = nativeResolution(ctx)
                val ds = st.optJSONArray("displays")
                val list = (0 until (ds?.length() ?: 0)).map { ds!!.getJSONObject(it) }
                var name = list.firstOrNull { it.optBoolean("attached") && it.optInt("width") == nw && it.optInt("height") == nh }?.optString("name")
                if (name == null) {
                    val on = list.firstOrNull { it.optBoolean("attached") }
                    name = if (on != null) { PcClient.post("/api/vdisplay/mode?name=${Uri.encode(on.optString("name"))}&width=$nw&height=$nh&hz=60"); on.optString("name") }
                           else PcClient.post("/api/vdisplay/add?width=$nw&height=$nh&hz=60").optJSONObject("display")?.optString("name")
                }
                if (name == null) throw IllegalStateException("가상 모니터를 만들지 못했습니다")
                try { PcClient.post("/api/vdisplay/place?name=${Uri.encode(name)}&pos=${m.secPos}") } catch (e: Exception) { toast.show("위치 바꾸기 실패: ${e.message}", true) }
                m.resLimit = 0; m.mode = ViewMode.Fit; m.control = true; m.layout = MultiLayout.Single; m.save()
                loadMonitors(name.trimStart('\\', '.'))
                UiPrefs.immersive = true; bars = true
                toast.show("보조 모니터 ${nw}×${nh} · PC 의 ${mapOf("right" to "오른쪽", "left" to "왼쪽", "above" to "위", "below" to "아래")[m.secPos]}에 붙였습니다")
            } catch (e: Exception) { toast.show(e.message ?: "실패", true) }
            finally { busy = null }
        }
    }

    Column(Modifier.fillMaxSize().then(if (full) Modifier else Modifier.padding(16.dp))) {
        if (!full) {
            Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth().padding(bottom = 8.dp).horizontalScroll(rememberScrollState())) {
                Text("미니 모니터", fontSize = 22.sp, color = TextMain, modifier = Modifier.padding(end = 14.dp))
                monitors.forEachIndexed { i, mo ->
                    val virt = mo.optBoolean("virtual")
                    FilterChip(selected = m.layout == MultiLayout.Single && target.hwnd == 0L && target.monitor == i, onClick = { m.layout = MultiLayout.Single; m.save(); pick(i) },
                        leadingIcon = if (virt) ({ Icon(Icons.Filled.AddToQueue, null, Modifier.size(16.dp)) }) else null,
                        label = { Text("${i + 1}번${if (virt) " 가상" else ""} ${mo.optInt("width")}×${mo.optInt("height")}") }, modifier = Modifier.padding(end = 6.dp))
                }
                Box {
                    FilterChip(selected = target.hwnd != 0L, onClick = { winMenu = true; scope.launch { try { val a = PcClient.getArray("/api/windows"); windows = (0 until a.length()).map { a.getJSONObject(it) } } catch (_: Exception) {} } },
                        label = { Text(if (target.hwnd != 0L) "창: ${target.title.take(18)}" else "창 하나만") }, leadingIcon = { Icon(Icons.Filled.WebAsset, null, Modifier.size(16.dp)) }, modifier = Modifier.padding(end = 6.dp))
                    DropdownMenu(winMenu, { winMenu = false }) {
                        if (windows.isEmpty()) DropdownMenuItem(text = { Text("불러오는 중…") }, onClick = {})
                        windows.forEach { wj ->
                            DropdownMenuItem(text = { Column { Text(wj.optString("title"), maxLines = 1); Text("${wj.optString("exe")} · ${wj.optInt("width")}×${wj.optInt("height")}${if (wj.optBoolean("minimized")) " · 최소화됨" else ""}", fontSize = 11.sp, color = TextSub) } },
                                onClick = { winMenu = false; m.layout = MultiLayout.Single; zoom.reset(); target = StreamTarget(target.monitor, wj.optLong("hwnd"), wj.optString("title")) })
                        }
                    }
                }
                Spacer(Modifier.width(8.dp))
                MultiLayout.entries.filter { it != MultiLayout.Single }.forEach { l ->
                    FilterChip(m.layout == l, { m.layout = if (m.layout == l) MultiLayout.Single else l; m.save() }, label = { Text(l.label) },
                        leadingIcon = { Icon(if (l == MultiLayout.Grid) Icons.Filled.GridView else Icons.Filled.ViewQuilt, null, Modifier.size(16.dp)) }, modifier = Modifier.padding(end = 6.dp))
                }
                Spacer(Modifier.width(8.dp))
                AssistChip(onClick = { showVirtual = true }, label = { Text("가상 모니터") }, leadingIcon = { Icon(Icons.Filled.AddToQueue, null, Modifier.size(18.dp)) }, modifier = Modifier.padding(end = 6.dp))
                // 모니터로 쓰기: 누르면 고른 방식으로 바로, ▾ 로 새 가상 모니터 / 기존 모니터 중 고르기
                Box {
                    var menu by remember { mutableStateOf(false) }
                    val secIdx = monitors.indexOfFirst { it.optString("name") == m.secTarget }
                    AssistChip(
                        onClick = { useAsSecondary() }, enabled = busy == null,
                        label = { Text(if (m.secTarget.isEmpty()) "보조 모니터로 쓰기 (새 가상)" else "모니터로 쓰기 (${if (secIdx >= 0) "${secIdx + 1}번" else "없음"})") },
                        leadingIcon = { Icon(Icons.Filled.Tablet, null, Modifier.size(18.dp)) },
                        trailingIcon = { Icon(Icons.Filled.ArrowDropDown, "방식 고르기", Modifier.size(22.dp).clickable { menu = true }) }
                    )
                    DropdownMenu(menu, { menu = false }) {
                        DropdownMenuItem(text = { Text("새 가상 모니터 만들기 (이 기기 해상도, PC ${mapOf("right" to "오른쪽", "left" to "왼쪽", "above" to "위", "below" to "아래")[m.secPos]})") },
                            leadingIcon = { RadioButton(m.secTarget.isEmpty(), null) }, onClick = { m.secTarget = ""; m.save(); menu = false })
                        monitors.forEachIndexed { i, mo ->
                            if (mo.optBoolean("virtual")) return@forEachIndexed
                            DropdownMenuItem(
                                text = { Text("기존 ${i + 1}번 모니터 · ${mo.optInt("width")}×${mo.optInt("height")}${if (mo.optBoolean("primary")) " · 주 모니터" else ""}") },
                                leadingIcon = { RadioButton(m.secTarget == mo.optString("name"), null) },
                                onClick = { m.secTarget = mo.optString("name"); m.save(); menu = false }
                            )
                        }
                    }
                }
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(busy ?: stat, color = TextSub, fontSize = 12.sp, maxLines = 1, modifier = Modifier.weight(1f))
                if (zoom.scale > 1f) TextButton(onClick = { zoom.reset() }) { Text("확대 ${"%.1f".format(zoom.scale)}× · 원래대로") }
                if (com.pclink.companion.ui.Experiments.audio) IconToggleButton(PcAudio.on, { PcAudio.toggle() }) { Icon(if (PcAudio.on) Icons.Filled.VolumeUp else Icons.Filled.VolumeOff, "PC 소리", tint = if (PcAudio.on) Accent else TextSub) }
                Text("터치로 PC 조작", color = TextSub, fontSize = 13.sp)
                Switch(m.control, { m.control = it; m.save() }, modifier = Modifier.padding(horizontal = 8.dp))
                IconToggleButton(m.keybar, { m.keybar = it; m.save() }) { Icon(Icons.Filled.Keyboard, "특수 키 막대", tint = if (m.keybar) Accent else TextSub) }
                IconButton(onClick = { showSettings = true }) { Icon(Icons.Filled.Tune, "화면·스트리밍 설정") }
                IconButton(onClick = { UiPrefs.immersive = true; bars = true }) { Icon(Icons.Filled.Fullscreen, "전체 화면") }
                IconButton(onClick = { reconnect++ }) { Icon(Icons.Filled.Refresh, "다시 연결") }
            }
            Spacer(Modifier.height(6.dp))
        }

        Box(Modifier.weight(1f).fillMaxWidth().then(if (full) Modifier else Modifier.clip(RoundedCornerShape(12.dp))).background(Color.Black)) {
            when {
                m.layout != MultiLayout.Single -> MultiView(monitors, m.layout) { i -> m.layout = MultiLayout.Single; m.save(); pick(i) }
                m.mode == ViewMode.Small -> Column(Modifier.align(Alignment.Center), horizontalAlignment = Alignment.CenterHorizontally) {
                    Icon(Icons.Filled.PictureInPictureAlt, null, tint = Color(0xFF888888), modifier = Modifier.size(56.dp))
                    Text("작은 창으로 보는 중입니다", color = Color(0xFFDDDDDD), fontSize = 18.sp)
                    Text("다른 탭으로 옮겨도 작은 창이 계속 떠 있습니다. 창 위쪽 막대를 끌어 옮기고, 오른쪽 아래 모서리로 크기를 바꿉니다.", color = Color(0xFF999999), fontSize = 13.sp, modifier = Modifier.widthIn(max = 520.dp).padding(top = 6.dp))
                    Row(Modifier.padding(top = 12.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        Button(onClick = { m.mode = ViewMode.Fit; m.save() }) { Text("여기서 크게 보기") }
                        OutlinedButton(onClick = { openTab("Deck") }) { Text("덱으로 가기") }
                    }
                }
                else -> StreamView(target, m.single().w, m.single().fps, m.single().kbps, m.mode, m.control, input, Modifier.fillMaxSize(), zoom, reconnect, onStat = { stat = it },
                    onTap = if (full) ({ bars = !bars }) else null)
            }
            if (full) {
                // 전체 화면: 위쪽 가운데 작은 손잡이 → 도구 막대
                if (!bars) Box(Modifier.align(Alignment.TopCenter).padding(top = 4.dp).size(72.dp, 22.dp).clip(RoundedCornerShape(50)).background(Color.White.copy(alpha = 0.18f)).clickable { bars = true },
                    contentAlignment = Alignment.Center) { Icon(Icons.Filled.KeyboardArrowDown, "도구 막대", tint = Color.White.copy(alpha = 0.7f), modifier = Modifier.size(18.dp)) }
                if (bars) Row(
                    Modifier.align(Alignment.TopCenter).padding(top = 8.dp).shadow(10.dp, RoundedCornerShape(50)).clip(RoundedCornerShape(50)).background(Surface1.copy(alpha = 0.94f)).padding(horizontal = 8.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    monitors.forEachIndexed { i, mo -> TextButton(onClick = { pick(i) }) { Text("${i + 1}${if (mo.optBoolean("virtual")) " 가상" else ""}", color = if (target.hwnd == 0L && target.monitor == i) Accent else TextMain) } }
                    VerticalDivider(Modifier.height(24.dp))
                    IconToggleButton(m.control, { m.control = it; m.save() }) { Icon(Icons.Filled.TouchApp, "터치 조작", tint = if (m.control) Accent else TextSub) }
                    IconToggleButton(m.keybar, { m.keybar = it; m.save() }) { Icon(Icons.Filled.Keyboard, "특수 키", tint = if (m.keybar) Accent else TextSub) }
                    // 맞춤(잘림 없음) → 꽉 채우기(가장자리 잘림) → 늘려 채우기(비율 바뀜) 순서로
                    TextButton(onClick = { m.mode = when (m.mode) { ViewMode.Fit -> ViewMode.Fill; ViewMode.Fill -> ViewMode.Stretch; else -> ViewMode.Fit }; m.save() }) {
                        Icon(when (m.mode) { ViewMode.Fill -> Icons.Filled.Crop; ViewMode.Stretch -> Icons.Filled.AspectRatio; else -> Icons.Filled.FitScreen }, null, tint = TextMain)
                        Text(" " + when (m.mode) { ViewMode.Fill -> "꽉 채움"; ViewMode.Stretch -> "늘림"; else -> "맞춤" }, color = TextMain)
                    }
                    if (zoom.scale > 1f) IconButton(onClick = { zoom.reset() }) { Icon(Icons.Filled.ZoomOutMap, "확대 원래대로") }
                    IconButton(onClick = { UiPrefs.immersive = false }) { Icon(Icons.Filled.FullscreenExit, "전체 화면 끝내기") }
                }
            }
        }
        if (m.keybar && m.layout == MultiLayout.Single && m.mode != ViewMode.Small) KeyBar(input, Modifier.padding(top = if (full) 0.dp else 6.dp))
    }

    if (showVirtual) VirtualDisplayDialog(onDismiss = { showVirtual = false }, onChanged = { name -> scope.launch { loadMonitors(name) } })
    if (showSettings) MonitorSettingsDialog(monitors, target.monitor, onDismiss = { showSettings = false }, onMonitorsChanged = { scope.launch { loadMonitors(); reconnect++ } })
}

/** 여러 모니터 한꺼번에 보기 (격자 / 실제 배치). 누르면 그 모니터를 크게. */
@Composable
fun MultiView(monitors: List<JSONObject>, layout: MultiLayout, onPick: (Int) -> Unit) {
    if (monitors.isEmpty()) return
    // 여러 개를 동시에 받으므로 해상도·프레임을 낮춘다
    val q = MonitorPrefs.multi(monitors.size)
    val w = q.w; val fps = q.fps; val kbps = q.kbps
    BoxWithConstraints(Modifier.fillMaxSize().padding(6.dp)) {
        val density = LocalDensity.current
        val W = with(density) { maxWidth.toPx() }; val H = with(density) { maxHeight.toPx() }
        @Composable fun Tile(i: Int, mo: JSONObject, mod: Modifier, mode: ViewMode) {
            Box(mod.clip(RoundedCornerShape(8.dp)).border(1.dp, Color(0x33FFFFFF), RoundedCornerShape(8.dp))) {
                StreamView(StreamTarget(i), w, fps, kbps, mode, control = false, input = null, modifier = Modifier.fillMaxSize(), onTap = { onPick(i) })
                Text("${i + 1}번${if (mo.optBoolean("virtual")) " 가상" else ""}${if (mo.optBoolean("primary")) " · 주" else ""} · ${mo.optInt("width")}×${mo.optInt("height")}",
                    color = Color.White, fontSize = 12.sp, modifier = Modifier.align(Alignment.TopStart).padding(6.dp).background(Color.Black.copy(alpha = 0.55f), RoundedCornerShape(6.dp)).padding(horizontal = 6.dp, vertical = 2.dp))
            }
        }
        if (layout == MultiLayout.Arrange) {
            // 실제 배치: PC 의 모니터 위치 그대로 줄여서 그린다
            val minX = monitors.minOf { it.optInt("x") }; val minY = monitors.minOf { it.optInt("y") }
            val maxX = monitors.maxOf { it.optInt("x") + it.optInt("width") }; val maxY = monitors.maxOf { it.optInt("y") + it.optInt("height") }
            val k = min(W / (maxX - minX).coerceAtLeast(1), H / (maxY - minY).coerceAtLeast(1))
            val ox = (W - (maxX - minX) * k) / 2f; val oy = (H - (maxY - minY) * k) / 2f
            monitors.forEachIndexed { i, mo ->
                val x = ox + (mo.optInt("x") - minX) * k; val y = oy + (mo.optInt("y") - minY) * k
                Tile(i, mo, Modifier.offset { IntOffset(x.roundToInt(), y.roundToInt()) }
                    .size(with(density) { (mo.optInt("width") * k).toDp() - 4.dp }, with(density) { (mo.optInt("height") * k).toDp() - 4.dp }), ViewMode.Fill)
            }
        } else {
            val n = monitors.size
            val cols = ceil(sqrt(n.toDouble())).toInt().let { if (W > H && n == 2) 2 else it }
            val rows = ceil(n / cols.toDouble()).toInt()
            Column(Modifier.fillMaxSize(), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                for (r in 0 until rows) Row(Modifier.weight(1f).fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    for (c in 0 until cols) {
                        val i = r * cols + c
                        if (i < n) Tile(i, monitors[i], Modifier.weight(1f).fillMaxHeight(), ViewMode.Fit) else Spacer(Modifier.weight(1f))
                    }
                }
            }
        }
    }
}

/** 작은 창: 다른 탭 위에 떠 있는 미니 모니터. 위 막대로 옮기고, 모서리로 크기 조절. */
@Composable
fun BoxScope.FloatingMonitor(onExpand: () -> Unit) {
    val m = MonitorPrefs
    var monitors by remember { mutableStateOf<List<JSONObject>>(emptyList()) }
    var idx by remember { mutableIntStateOf(0) }
    LaunchedEffect(Unit) {
        try {
            val arr = PcClient.getJson("/api/info").optJSONArray("monitors")
            monitors = (0 until (arr?.length() ?: 0)).map { arr!!.getJSONObject(it) }
            idx = monitors.indexOfFirst { it.optString("name") == m.lastName }.takeIf { it >= 0 } ?: monitors.indexOfFirst { it.optBoolean("primary") }.coerceAtLeast(0)
        } catch (_: Exception) {}
    }
    val input = com.pclink.companion.net.rememberInput(false)
    var control by remember { mutableStateOf(false) }
    BoxWithConstraints(Modifier.matchParentSize()) {
        val density = LocalDensity.current
        val W = with(density) { maxWidth.toPx() }; val H = with(density) { maxHeight.toPx() }
        val mo = monitors.getOrNull(idx)
        val aspect = if (mo != null) mo.optInt("width").toFloat() / mo.optInt("height").coerceAtLeast(1) else 16f / 9f
        val wPx = (W * m.smallW).coerceIn(with(density) { 220.dp.toPx() }, W * 0.9f)
        val barPx = with(density) { 30.dp.toPx() }
        val hPx = wPx / aspect + barPx
        val x = (m.smallX * (W - wPx)).coerceIn(0f, max(0f, W - wPx)); val y = (m.smallY * (H - hPx)).coerceIn(0f, max(0f, H - hPx))
        Column(
            Modifier.offset { IntOffset(x.roundToInt(), y.roundToInt()) }.size(with(density) { wPx.toDp() }, with(density) { hPx.toDp() })
                .shadow(16.dp, RoundedCornerShape(12.dp)).clip(RoundedCornerShape(12.dp)).background(Surface1)
        ) {
            Row(Modifier.fillMaxWidth().height(30.dp).background(Surface2).pointerInput(W, H, wPx, hPx) {
                detectDragGestures(onDragEnd = { m.save() }) { ch, d ->
                    ch.consume()
                    if (W > wPx) m.smallX = (m.smallX + d.x / (W - wPx)).coerceIn(0f, 1f)
                    if (H > hPx) m.smallY = (m.smallY + d.y / (H - hPx)).coerceIn(0f, 1f)
                }
            }.padding(horizontal = 6.dp), verticalAlignment = Alignment.CenterVertically) {
                Icon(Icons.Filled.DragIndicator, null, tint = TextSub, modifier = Modifier.size(16.dp))
                monitors.forEachIndexed { i, _ ->
                    Text("${i + 1}", color = if (i == idx) Accent else TextSub, fontSize = 13.sp, fontWeight = if (i == idx) FontWeight.Bold else FontWeight.Normal,
                        modifier = Modifier.clip(CircleShape).clickable { idx = i }.padding(horizontal = 7.dp, vertical = 2.dp))
                }
                Spacer(Modifier.weight(1f))
                Icon(Icons.Filled.TouchApp, "터치 조작", tint = if (control) Accent else TextSub, modifier = Modifier.size(28.dp).clip(CircleShape).clickable { control = !control }.padding(5.dp))
                Icon(Icons.Filled.OpenInFull, "크게 보기", tint = TextSub, modifier = Modifier.size(28.dp).clip(CircleShape).clickable { m.mode = ViewMode.Fit; m.save(); onExpand() }.padding(5.dp))
                Icon(Icons.Filled.Close, "닫기", tint = TextSub, modifier = Modifier.size(28.dp).clip(CircleShape).clickable { m.mode = ViewMode.Fit; m.save() }.padding(5.dp))
            }
            Box(Modifier.fillMaxSize()) {
                val sq = m.small()
                StreamView(StreamTarget(idx), sq.w, sq.fps, sq.kbps, ViewMode.Fit, control, input, Modifier.fillMaxSize())
                // 크기 조절 손잡이
                Box(Modifier.align(Alignment.BottomEnd).size(26.dp).background(Color.White.copy(alpha = 0.15f), RoundedCornerShape(topStart = 10.dp)).pointerInput(W) {
                    detectDragGestures(onDragEnd = { m.save() }) { ch, d -> ch.consume(); m.smallW = (m.smallW + d.x / W).coerceIn(0.2f, 0.9f) }
                }, contentAlignment = Alignment.Center) { Icon(Icons.Filled.OpenInFull, "크기", tint = Color.White.copy(alpha = 0.7f), modifier = Modifier.size(14.dp)) }
            }
        }
    }
}

/** 가상 모니터: 드라이버 설치 · 추가(태블릿 해상도/프리셋) · 끄기 · 해상도 바꾸기 */
@Composable
fun VirtualDisplayDialog(onDismiss: () -> Unit, onChanged: (String?) -> Unit) {
    AlertDialog(
        onDismissRequest = onDismiss,
        confirmButton = { TextButton(onClick = onDismiss) { Text("닫기") } },
        title = { Text("가상 모니터") },
        text = { VirtualDisplayPanel(onChanged, Modifier.widthIn(min = 520.dp).verticalScroll(rememberScrollState())) }
    )
}

/** 가상 모니터 관리 내용 (대화상자 · 화면 설정의 '가상 모니터' 탭에서 같이 씀) */
@Composable
fun VirtualDisplayPanel(onChanged: (String?) -> Unit, modifier: Modifier = Modifier) {
    val ctx = LocalContext.current
    val toast = LocalToaster.current
    val scope = rememberCoroutineScope()
    var st by remember { mutableStateOf<JSONObject?>(null) }
    var busy by remember { mutableStateOf<String?>(null) }
    var refresh by remember { mutableIntStateOf(0) }
    val native = remember {
        val dm = ctx.resources.displayMetrics
        val wm = ctx.getSystemService(android.view.WindowManager::class.java)
        val (w, h) = if (Build.VERSION.SDK_INT >= 30) wm.maximumWindowMetrics.bounds.let { it.width() to it.height() } else dm.widthPixels to dm.heightPixels
        maxOf(w, h) to minOf(w, h)
    }
    val choices = remember { listOf(native, 1920 to 1080, 1920 to 1200, 2560 to 1440, 2560 to 1600, 1600 to 900, 1280 to 800, 3840 to 2160).distinct() }
    var res by remember { mutableIntStateOf(0) }
    var hz by remember { mutableIntStateOf(60) }

    LaunchedEffect(refresh) {
        while (true) {
            try { st = PcClient.getJson("/api/vdisplay") } catch (e: Exception) { st = JSONObject().put("error", e.message) }
            delay(if (busy != null || st?.optString("busy")?.let { it.isNotBlank() && it != "null" } == true) 1500 else 5000)
        }
    }

    fun run(label: String, block: suspend () -> String?) {
        busy = label
        scope.launch {
            try { block()?.let { toast.show(it) } } catch (e: Exception) { toast.show(e.message ?: "실패", true) }
            finally { busy = null; refresh++ }
        }
    }

            Column(modifier, verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Text("모니터가 없어도 PC에 화면을 하나 더 만들어, 이 기기를 보조 모니터처럼 씁니다. 만든 화면은 위의 모니터 목록에 '가상'으로 나타납니다.", color = TextSub, fontSize = 13.sp)
                val s = st
                when {
                    s == null -> CircularProgressIndicator()
                    s.has("error") && !s.has("installed") -> Text("상태를 가져오지 못했습니다: ${s.optString("error")}", color = Bad)
                    !s.optBoolean("installed") -> {
                        Text("PC에 가상 모니터 드라이버가 없습니다.", fontWeight = FontWeight.SemiBold)
                        Text("Virtual Display Driver ${s.optString("driverVersion")} (MIT 오픈소스)를 PC가 내려받아 설치합니다. PC 화면에 관리자 권한 확인(UAC)과 'Windows 보안' 창이 뜨면 PC에서 '예'·'설치'를 눌러 주세요.", fontSize = 13.sp)
                        Button(enabled = busy == null, onClick = { run("설치 중 (PC에서 확인을 눌러 주세요)…") { PcClient.postLong("/api/vdisplay/install").optString("message") } }) {
                            Icon(Icons.Filled.Download, null); Spacer(Modifier.width(6.dp)); Text("드라이버 설치")
                        }
                    }
                    !s.optBoolean("running") -> Text("드라이버가 설치되었지만 응답하지 않습니다 (문제 코드 ${s.optInt("problem")}). PC를 다시 시작해 보세요.", color = Warn)
                    else -> {
                        val ds = s.optJSONArray("displays")
                        val list = (0 until (ds?.length() ?: 0)).map { ds!!.getJSONObject(it) }
                        Text("새 가상 모니터", fontWeight = FontWeight.SemiBold)
                        Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                            choices.forEachIndexed { i, (w, h) ->
                                FilterChip(selected = res == i, onClick = { res = i }, label = { Text((if (i == 0) "이 기기 " else "") + "$w×$h") })
                            }
                        }
                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                            listOf(30, 60, 75, 90, 120, 144, 165, 240).forEach { r -> FilterChip(selected = hz == r, onClick = { hz = r }, label = { Text("${r}Hz") }) }
                            Spacer(Modifier.width(10.dp))
                            Button(enabled = busy == null, onClick = {
                                val (w, h) = choices[res]
                                run("추가하는 중…") {
                                    val d = PcClient.post("/api/vdisplay/add?width=$w&height=$h&hz=$hz").optJSONObject("display")
                                    onChanged(d?.optString("name")?.trimStart('\\', '.'))
                                    "가상 모니터 ${d?.optInt("width")}×${d?.optInt("height")} 켬"
                                }
                            }) { Icon(Icons.Filled.Add, null); Spacer(Modifier.width(6.dp)); Text("추가") }
                        }
                        if (list.isNotEmpty()) {
                            HorizontalDivider()
                            Text("가상 모니터 (드라이버에 ${s.optInt("count")}개)", fontWeight = FontWeight.SemiBold)
                            list.forEach { d ->
                                val on = d.optBoolean("attached")
                                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                                    Icon(Icons.Filled.AddToQueue, null, tint = if (on) Good else TextSub)
                                    Spacer(Modifier.width(10.dp))
                                    Column(Modifier.weight(1f)) {
                                        Text(d.optString("name").trimStart('\\', '.'), fontWeight = FontWeight.SemiBold)
                                        Text(if (on) "${d.optInt("width")}×${d.optInt("height")} · ${d.optInt("hz")}Hz" else "꺼짐", color = TextSub, fontSize = 12.sp)
                                    }
                                    if (on) {
                                        TextButton(enabled = busy == null, onClick = {
                                            val (w, h) = choices[res]
                                            run("해상도 바꾸는 중…") { PcClient.post("/api/vdisplay/mode?name=${Uri.encode(d.optString("name"))}&width=$w&height=$h&hz=$hz"); onChanged(null); "$w×$h ${hz}Hz 로 바꿈" }
                                        }) { Text("선택한 해상도로") }
                                        TextButton(enabled = busy == null, onClick = {
                                            run("끄는 중…") { PcClient.post("/api/vdisplay/remove?name=${Uri.encode(d.optString("name"))}"); onChanged(null); "가상 모니터를 껐습니다" }
                                        }) { Text("끄기", color = Bad) }
                                    }
                                }
                            }
                        }
                    }
                }
                if (st?.optBoolean("installed") == true) {
                    HorizontalDivider()
                    Text("자동으로 끄기", fontWeight = FontWeight.SemiBold)
                    var policy by remember { mutableStateOf<JSONObject?>(null) }
                    LaunchedEffect(Unit) { try { policy = PcClient.getJson("/api/vdisplay/policy") } catch (_: Exception) {} }
                    policy?.let { pol ->
                        fun setPol(q: String) = scope.launch { try { policy = PcClient.post("/api/vdisplay/policy?$q") } catch (e: Exception) { toast.show(e.message ?: "실패", true) } }
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Column(Modifier.weight(1f)) {
                                Text("PC 의 TapDeck 을 끄면 가상 모니터도 끄기")
                                Text("끌 때 PC 에 경고 창이 먼저 뜹니다.", color = TextSub, fontSize = 12.sp)
                            }
                            Switch(pol.optBoolean("offOnExit", true), { setPol("offOnExit=$it") })
                        }
                        Text("이 기기를 안 쓰면 끄기", fontSize = 13.sp)
                        Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                            listOf(0 to "끄지 않음", 5 to "5분", 15 to "15분", 30 to "30분", 60 to "1시간").forEach { (mn, l) ->
                                FilterChip(pol.optInt("idleOffMinutes") == mn, { setPol("idleOffMinutes=$mn") }, label = { Text(l) })
                            }
                        }
                    }
                    OutlinedButton(enabled = busy == null, onClick = {
                        run("모두 끄는 중…") { val r = PcClient.post("/api/vdisplay/killall"); onChanged(null); "가상 모니터 ${r.optInt("removed")}개를 모두 껐습니다" }
                    }) { Icon(Icons.Filled.PowerSettingsNew, null, tint = Bad); Spacer(Modifier.width(6.dp)); Text("가상 모니터 모두 끄기 (완전히)", color = Bad) }
                }
                (busy ?: st?.optString("busy")?.takeIf { it.isNotBlank() && it != "null" })?.let {
                    Row(verticalAlignment = Alignment.CenterVertically) { CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp); Spacer(Modifier.width(8.dp)); Text(it, fontSize = 13.sp) }
                }
                st?.optString("error")?.takeIf { it.isNotBlank() && it != "null" && st?.has("installed") == true }?.let { Text("최근 오류: $it", color = Warn, fontSize = 12.sp) }
            }
}

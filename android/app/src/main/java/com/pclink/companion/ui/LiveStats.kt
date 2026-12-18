package com.pclink.companion.ui

import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.delay
import org.json.JSONObject
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import kotlin.math.roundToInt

/**
 * 버튼의 '실시간 값' (버튼 필드 live): 시계 · 날짜 · CPU · GPU · 온도 · 메모리 · 네트워크 · PC 볼륨.
 * 덱 화면에 live 버튼이 있을 때만 LivePoller 가 PC 의 /api/stats · /api/volume 을 2초마다 읽는다.
 */
object LiveStats {
    var now by mutableLongStateOf(System.currentTimeMillis())
    var stats by mutableStateOf<JSONObject?>(null)
    var volume by mutableStateOf<JSONObject?>(null)

    fun text(kind: String): String {
        val s = stats
        fun pct(v: Double?) = if (v == null || v.isNaN()) "—" else "${v.roundToInt()}%"
        fun deg(v: Double?) = if (v == null || v.isNaN()) "—" else "${v.roundToInt()}°"
        fun num(o: JSONObject?, k: String): Double? = if (o == null || !o.has(k) || o.isNull(k)) null else o.optDouble(k)
        val gpu = s?.optJSONArray("gpus")?.optJSONObject(0)
        return when (kind) {
            "clock" -> SimpleDateFormat(if (DisplayPrefs.clock24) "HH:mm" else "h:mm", Locale.getDefault()).format(Date(now))
            "date" -> SimpleDateFormat(if (I18n.en) "MMM d EEE" else "M/d (E)", if (I18n.en) Locale.ENGLISH else Locale.getDefault()).format(Date(now))
            "cpu" -> pct(num(s?.optJSONObject("cpu"), "load"))
            "cputemp" -> deg(num(s?.optJSONObject("cpu"), "temp"))
            "gpu" -> pct(num(gpu, "load"))
            "gputemp" -> deg(num(gpu, "temp"))
            "ram" -> pct(num(s?.optJSONObject("ram"), "load"))
            "down" -> rate(num(s?.optJSONObject("net"), "downBps"))
            "up" -> rate(num(s?.optJSONObject("net"), "upBps"))
            "volume" -> volume?.let { if (it.optBoolean("muted")) tr("음소거") else "${it.optInt("level")}%" } ?: "—"
            else -> ""
        }
    }

    private fun rate(bps: Double?): String = when {
        bps == null || bps.isNaN() -> "—"
        bps >= 1_000_000 -> String.format(Locale.US, "%.1f MB/s", bps / 1_000_000)
        bps >= 1_000 -> "${(bps / 1_000).roundToInt()} KB/s"
        else -> "${bps.roundToInt()} B/s"
    }
}

/** 이 화면에 live 버튼이 있는 동안만 값을 읽는다 (시계는 1초, PC 값은 2초마다) */
@Composable
fun LivePoller(kinds: Set<String>) {
    val needStats = kinds.any { it !in setOf("clock", "date", "volume") }
    val needVolume = "volume" in kinds
    LaunchedEffect(needStats, needVolume) {
        var n = 0
        while (true) {
            LiveStats.now = System.currentTimeMillis()
            if (n % 2 == 0) {
                if (needStats) try { LiveStats.stats = PcClient.getJson("/api/stats") } catch (_: Exception) {}
                if (needVolume) try { LiveStats.volume = PcClient.getJson("/api/volume") } catch (_: Exception) {}
            }
            n++
            delay(1000)
        }
    }
}

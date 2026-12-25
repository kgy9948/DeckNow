package com.pclink.companion.ui

import android.graphics.BitmapFactory
import android.net.Uri
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.repeatOnLifecycle
import com.pclink.companion.net.ApiException
import com.pclink.companion.net.PcClient
import com.pclink.companion.net.VersionMatch
import kotlinx.coroutines.delay
import org.json.JSONArray
import org.json.JSONObject

/** 버튼의 실제 상태와 화면 조각. 그런 버튼이 화면에 있고 앱이 앞에 있는 동안만 PC 에 묻는다 */
object DeckLive {
    /** s: on · off · busy(하는 중) · bad(문제) · none(모름), t: 짧은 설명 */
    data class St(val s: String, val t: String = "")
    val states = mutableStateMapOf<String, St>()
    val running = mutableStateMapOf<String, Boolean>()
    val pieces = mutableStateMapOf<String, ImageBitmap>()
    val pieceErr = mutableStateMapOf<String, String>()
    /** 이 PC 버전에는 상태 · 조각 기능이 없음 (404 를 받은 PC) */
    private var lacks: String? = null
    private fun pcKey() = "${PcClient.host?.id}|${VersionMatch.pc}"
    val supported get() = lacks != pcKey() && !VersionMatch.pcBelow(1, 9)
    fun noteMissing() { lacks = pcKey() }

    /** 상태 그림이 켜짐/꺼짐을 알려 주면 그것, 아니면 저장해 둔 켜기/끄기 상태 */
    fun isOn(b: JSONObject): Boolean {
        if (b.has("stateFrom")) when (states[b.optString("id")]?.s) { "on" -> return true; "off" -> return false }
        return b.kind() == "toggle" && b.optBoolean("state")
    }

    suspend fun ask(items: JSONArray): JSONObject =
        PcClient.post("/api/deck/states" + DeckSource.q() + if (DeckSource.isLocal) "&own=1" else "", JSONObject().put("items", items))

    /** 조각 안에서 누른 곳 (0..1): 타일 안의 자리 → 그림 안의 자리. 그림은 타일 가운데에 비율 그대로 들어감 */
    fun inPiece(id: String, p: Offset): Offset {
        val im = pieces[id] ?: return Offset(0.5f, 0.5f)
        return fit(p, im.width.toFloat() / im.height)
    }
    fun fit(p: Offset, aspect: Float): Offset {
        val w = if (aspect >= 1f) 1f else aspect; val h = if (aspect >= 1f) 1f / aspect else 1f
        return Offset(((p.x - (1 - w) / 2) / w).coerceIn(0f, 1f), ((p.y - (1 - h) / 2) / h).coerceIn(0f, 1f))
    }
    fun rev() { nudge++ }
    @Volatile internal var nudge = 0
}

/** 흐름(기다리기 · 조건 · 반복)이 있는 동작인지. PC 의 FlowRun.IsFlow 와 같음 */
fun isFlow(a: JSONObject?): Boolean = when (a?.optString("type")) {
    "wait", "if", "repeat", "stop" -> true
    "command" -> a.optBoolean("wait")
    "macro" -> a.optJSONArray("steps")?.objects()?.any { isFlow(it) } == true
    else -> false
}

/** 뒤에서 이어지는 동작: 흐름과 2초 넘게 기다리는 매크로 (PC 1.9.2 부터) */
fun runsOn(a: JSONObject?): Boolean = isFlow(a) || (a?.optString("type") == "macro" && waits(a) > 2000)
private fun waits(a: JSONObject): Long = a.optJSONArray("steps")?.objects()?.sumOf { if (it.optString("type") == "delay") it.optLong("ms", 100).coerceIn(0, 3_600_000) else if (it.optString("type") == "macro") waits(it) else 0L } ?: 0L

@Composable
fun DeckLivePoller(buttons: List<JSONObject>) {
    val owner = LocalLifecycleOwner.current
    val watch = buttons.filter { b -> b.has("stateFrom") || listOf("action", "longAction", "offAction").any { runsOn(b.optJSONObject(it)) } }
    val sig = watch.joinToString("|") { it.optString("id") + it.opt("stateFrom") } + DeckSource.mode
    LaunchedEffect(sig) {
        if (watch.isEmpty()) return@LaunchedEffect
        val items = JSONArray(watch.map { JSONObject().put("id", it.optString("id")).put("from", it.optJSONObject("stateFrom") ?: JSONObject()) })
        owner.lifecycle.repeatOnLifecycle(Lifecycle.State.RESUMED) {
            while (true) {
                if (DeckLive.supported) try {
                    val r = DeckLive.ask(items)
                    val st = r.optJSONObject("states")
                    st?.keys()?.forEach { id -> val o = st.optJSONObject(id); val n = DeckLive.St(o?.optString("s") ?: "none", o?.optString("t") ?: ""); if (DeckLive.states[id] != n) DeckLive.states[id] = n }
                    val run = DeckRules.list(r.optJSONArray("running")).toSet()
                    watch.forEach { val id = it.optString("id"); if ((DeckLive.running[id] == true) != (id in run)) DeckLive.running[id] = id in run }
                } catch (e: ApiException) { if (e.code == 404) DeckLive.noteMissing() } catch (e: java.io.IOException) {
                    // 연결이 끊기면 옛 상태를 사실인 것처럼 두지 않는다
                    watch.forEach { DeckLive.states[it.optString("id")] = DeckLive.St("none") }
                }
                val n = DeckLive.nudge; val wait = ResLimit.poll(1000); var t = 0L
                while (t < wait && n == DeckLive.nudge) { delay(100); t += 100 }
            }
        }
    }
    val pieces = buttons.filter { it.has("piece") }
    val psig = pieces.joinToString("|") { it.optString("id") + it.opt("piece") }
    LaunchedEffect(psig) {
        if (pieces.isEmpty()) return@LaunchedEffect
        val have = HashMap<String, String>(); val due = HashMap<String, Long>()
        owner.lifecycle.repeatOnLifecycle(Lifecycle.State.RESUMED) {
            while (true) {
                val n0 = DeckLive.nudge
                for (b in pieces) {
                    val id = b.optString("id"); val spec = b.optJSONObject("piece") ?: continue; val now = System.currentTimeMillis()
                    if (!DeckLive.supported || now < (due[id] ?: 0)) continue
                    try {
                        val r = PcClient.raw("/api/screen/piece?side=360&have=" + if (DeckLive.pieces.containsKey(id)) have[id].orEmpty() else "", spec, "X-Piece")
                        when (r.code) {
                            200 -> BitmapFactory.decodeByteArray(r.bytes, 0, r.bytes.size)?.let { DeckLive.pieces[id] = it.asImageBitmap(); have[id] = r.head.orEmpty(); DeckLive.pieceErr.remove(id) }
                            204 -> DeckLive.pieceErr.remove(id)
                            404 -> DeckLive.noteMissing()
                            else -> DeckLive.pieceErr[id] = try { JSONObject(String(r.bytes)).optString("error") } catch (_: Exception) { "HTTP ${r.code}" }
                        }
                    } catch (_: java.io.IOException) { DeckLive.pieceErr[id] = "PC 연결이 끊겼습니다" } catch (_: ApiException) {}
                    due[id] = System.currentTimeMillis() + ResLimit.poll((spec.optDouble("sec", 2.0).coerceIn(0.5, 60.0) * 1000).toLong())
                }
                var t = 0; while (t < 250 && n0 == DeckLive.nudge) { delay(50); t += 50 }
                if (n0 != DeckLive.nudge) { delay(250); due.clear() }   // 방금 눌렀으면 바로 새 그림
            }
        }
    }
}

/** 이 기기에만 저장한 덱의 버튼 이름표 */
fun flowKey(id: String): String = Uri.encode(id) + "&device=" + Uri.encode(DeckSource.deviceName)

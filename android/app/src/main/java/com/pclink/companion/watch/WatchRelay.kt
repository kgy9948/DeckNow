package com.pclink.companion.watch

import android.content.Context
import com.google.android.gms.tasks.Task
import com.google.android.gms.tasks.TaskCompletionSource
import com.google.android.gms.wearable.WearableListenerService
import com.pclink.companion.net.ApiException
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch
import org.json.JSONObject

/**
 * 시계(Wear OS)의 DeckNow 가 '폰 경유' 로 보낸 요청을 이 폰/태블릿에 페어링된 PC 로 대신 보낸다.
 * Wear Data Layer (MessageClient.sendRequest) — 시계와 폰의 앱 id · 서명이 같아야 한다.
 */
class WatchRelayService : WearableListenerService() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    override fun onRequest(nodeId: String, path: String, request: ByteArray): Task<ByteArray>? {
        if (path != WatchRelay.PATH) return null
        val done = TaskCompletionSource<ByteArray>()
        scope.launch { done.setResult(WatchRelay.handle(applicationContext, request)) }
        return done.task
    }

    override fun onDestroy() { scope.cancel(); super.onDestroy() }
}

object WatchRelay {
    const val PATH = "/decknow/http"
    private var inited = false

    private val getOk = setOf("/api/info", "/api/hello", "/api/deck", "/api/deck/rev", "/api/media/now", "/api/volume", "/api/sounds", "/api/deck/profiles")
    private val postOk = setOf("/api/volume", "/api/sounds/play", "/api/sounds/stop", "/api/power/lock", "/api/power/display_off", "/api/power/sleep")

    /** 시계가 쓰는 API 만 대신 보낸다 (파일 · 화면 · 입력 · 설정 변경 등은 안 됨) */
    fun allowed(method: String, path: String, body: String?): Boolean {
        val p = path.substringBefore('?')
        if (p.contains("..") || p.contains("%2e", true)) return false   // 주소를 거슬러 올라가 다른 기능을 부르지 못하게
        return when (method) {
            "GET" -> p in getOk
            "POST" -> p in postOk || p.startsWith("/api/deck/run/") || p.startsWith("/api/media/") && p.count { it == '/' } == 3 ||
                p == "/api/action" && runCatching { JSONObject(body ?: "").optString("type") == "replay" }.getOrDefault(false)
            else -> false
        }
    }

    /** 덱의 버튼 그림(data URL)을 뺀다 — 시계는 아이콘만 쓰고, Data Layer 메시지는 작아야 한다 */
    fun slimDeck(json: String): String {
        val d = JSONObject(json)
        val pages = d.optJSONArray("pages") ?: return json
        for (i in 0 until pages.length()) {
            val bs = pages.optJSONObject(i)?.optJSONArray("buttons") ?: continue
            for (j in 0 until bs.length()) bs.optJSONObject(j)?.apply { remove("image"); remove("onImage") }
        }
        return d.toString()
    }

    /** k (code 0 일 때만): "nopc" = 이 폰에 페어링된 PC 없음, "pc" = 폰이 PC 에 못 닿음 → 시계 · 밴드가 자기 언어로 안내 */
    private fun reply(code: Int, body: String, kind: String? = null) =
        JSONObject().put("c", code).put("b", body).apply { if (kind != null) put("k", kind) }.toString().toByteArray()

    suspend fun handle(ctx: Context, bytes: ByteArray): ByteArray {
        val req = try { JSONObject(String(bytes)) } catch (_: Exception) { return reply(400, """{"error":"bad request"}""") }
        val method = req.optString("m", "GET"); val path = req.optString("p"); val body = if (req.has("b")) req.optString("b") else null
        if (!allowed(method, path, body)) return reply(403, JSONObject().put("error", "시계에서 쓸 수 없는 기능: $path").toString())
        synchronized(this) { if (!inited || PcClient.host == null) { PcClient.init(ctx); inited = true } }
        if (PcClient.host == null) return reply(0, "폰/태블릿의 TapDeck 앱에서 먼저 PC 를 페어링하세요 (Pair a PC in the TapDeck phone app first)", "nopc")
        return try {
            val text = if (method == "GET") PcClient.get(path) else PcClient.post(path, body?.takeIf { it.isNotBlank() }?.let { JSONObject(it) }).toString()
            reply(200, if (path.substringBefore('?') == "/api/deck") slimDeck(text) else text)
        } catch (e: ApiException) {
            if (e.code == 0) reply(0, e.message ?: "", "pc") else reply(e.code, JSONObject().put("error", e.message ?: "HTTP ${e.code}").toString())
        } catch (e: Exception) {
            reply(0, "폰에서 PC 에 연결하지 못했습니다: ${e.message ?: e.javaClass.simpleName}", "pc")
        }
    }
}

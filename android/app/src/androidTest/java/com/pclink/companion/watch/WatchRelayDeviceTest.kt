package com.pclink.companion.watch

import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import com.pclink.companion.net.FoundHost
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.runBlocking
import org.json.JSONObject
import org.junit.Assert.*
import org.junit.Assume.assumeTrue
import org.junit.Test
import org.junit.runner.RunWith

/**
 * 폰 쪽 '시계 경유' 처리를 실제 PC 호스트(테스트 프로필 · --dev --dev-dry)로 확인.
 * 실행: gradlew :app:connectedDebugAndroidTest -Pandroid.testInstrumentationRunnerArguments.host=10.0.2.2:48121 -Pandroid.testInstrumentationRunnerArguments.pin=123456
 * (pin 없이 실행하면 건너뜀)
 */
@RunWith(AndroidJUnit4::class)
class WatchRelayDeviceTest {
    private fun req(m: String, p: String, b: String? = null) =
        JSONObject().put("m", m).put("p", p).apply { if (b != null) put("b", b) }.toString().toByteArray()

    @Test fun relaysWatchRequestsToPc() = runBlocking {
        val args = InstrumentationRegistry.getArguments()
        val host = args.getString("host") ?: "10.0.2.2:48121"
        val pin = args.getString("pin")
        assumeTrue("pin 인자가 없어 건너뜀", pin != null)
        val ctx = InstrumentationRegistry.getInstrumentation().targetContext
        PcClient.init(ctx)
        val (addr, port) = host.split(':').let { it[0] to it[1].toInt() }
        val found = PcClient.hello(addr, port)
        PcClient.pair(FoundHost(found.id, found.name, addr, port), pin!!)

        fun parse(b: ByteArray) = JSONObject(String(b)).let { it.optInt("c") to it.optString("b") }
        val (c1, info) = parse(WatchRelay.handle(ctx, req("GET", "/api/info")))
        assertEquals(200, c1); assertEquals(found.name, JSONObject(info).optString("name"))

        val (c2, _) = parse(WatchRelay.handle(ctx, req("POST", "/api/media/next", "")))
        assertEquals(200, c2)

        val (c3, deck) = parse(WatchRelay.handle(ctx, req("GET", "/api/deck?device=Test%20Watch")))
        assertEquals(200, c3); assertFalse(deck.contains("\"image\"")); assertTrue(JSONObject(deck).has("pages"))

        val (c4, _) = parse(WatchRelay.handle(ctx, req("POST", "/api/power/shutdown", "")))
        assertEquals(403, c4)

        val (c5, _) = parse(WatchRelay.handle(ctx, req("POST", "/api/deck/run/nope", "")))
        assertTrue("없는 버튼은 PC 가 오류를 돌려줌: $c5", c5 in 400..599)

        val (c6, vol) = parse(WatchRelay.handle(ctx, req("POST", "/api/volume?level=41", "")))
        assertEquals(200, c6); assertEquals(41, JSONObject(vol).optInt("level"))
    }
}

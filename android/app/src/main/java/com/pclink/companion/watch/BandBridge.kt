package com.pclink.companion.watch

import android.content.Context
import android.util.Log

/**
 * Xiaomi Smart Band (Vela) 의 DeckNow 가 interconnect 로 보낸 요청을 PC 로 대신 보낸다 (WatchRelay 와 같은 규칙).
 * 실제 구현(BandBridgeImpl)은 Xiaomi 의 xms-wearable AAR 이 app/libs 에 있을 때만 함께 빌드된다 (src/xms).
 * 그 AAR 은 Xiaomi 배포물이라 저장소에 넣지 않음 → 없으면 이 함수는 아무 일도 하지 않는다.
 */
object BandBridge {
    @Volatile var status: String = "off"
        internal set

    fun start(ctx: Context) {
        try {
            Class.forName("com.pclink.companion.watch.BandBridgeImpl").getMethod("start", Context::class.java).invoke(null, ctx.applicationContext)
        } catch (_: ClassNotFoundException) {
            status = "not built"
        } catch (e: Throwable) {
            status = "error: ${e.cause?.message ?: e.message}"
            Log.w("DeckNowBand", "band bridge failed to start", e)
        }
    }
}

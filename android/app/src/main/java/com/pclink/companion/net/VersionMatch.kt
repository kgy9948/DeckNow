package com.pclink.companion.net

import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue

/**
 * PC 의 DeckNow(스트리머) 와 이 앱의 버전 맞춤 확인.
 * PC 는 /api/hello 에 버전을 알려 준다. x.y.z 가 다르면 화면 위에 '버전이 다릅니다' 안내 카드.
 */
object VersionMatch {
    /** 연결된 PC 의 DeckNow 버전 (모르면 null) */
    var pc by mutableStateOf<String?>(null)
    /** 이번 실행에서 닫은 조합 ("pc|app") — 다음에 켜면 다시 알림 */
    var dismissed by mutableStateOf<String?>(null)

    /** PC 가 이 버전보다 낮다고 알고 있으면 true (아직 모르면 false) */
    fun pcBelow(major: Int, minor: Int): Boolean { val p = UpdateCheck.parse(pc) ?: return false; return p[0] < major || (p[0] == major && p[1] < minor) }

    fun key(app: String) = "${pc}|$app"

    /** 둘 다 알고 x.y.z 가 다르면 true */
    fun mismatch(app: String): Boolean {
        val p = UpdateCheck.parse(pc) ?: return false
        val a = UpdateCheck.parse(app) ?: return false
        return p != a
    }

    /** -1: PC 가 더 낮음(PC 를 올려야 함) · 1: 앱이 더 낮음 · 0: 같거나 모름 */
    fun older(app: String): Int {
        val p = UpdateCheck.parse(pc) ?: return 0
        val a = UpdateCheck.parse(app) ?: return 0
        for (i in 0 until 3) if (p[i] != a[i]) return if (p[i] < a[i]) -1 else 1
        return 0
    }

    suspend fun refresh() {
        try {
            val v = PcClient.getJson("/api/hello").optString("version")
            if (v.isNotEmpty()) pc = v
        } catch (_: Exception) {}
    }
}

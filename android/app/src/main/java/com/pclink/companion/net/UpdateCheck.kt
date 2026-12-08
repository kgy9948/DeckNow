package com.pclink.companion.net

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import okhttp3.OkHttpClient
import okhttp3.Request
import org.json.JSONObject
import java.util.concurrent.TimeUnit

/**
 * 업데이트 확인: 늘 GitHub 저장소(kgy9948/DeckNow)의 최신 릴리스와 비교한다.
 * 태블릿 APK 는 DeckNow 릴리스에 같이 올라간다 (DeckNow-<버전>.apk).
 */
object UpdateCheck {
    const val REPO = "kgy9948/DeckNow"
    const val REPO_URL = "https://github.com/$REPO"

    data class Release(val tag: String = "", val version: List<Int>? = null, val url: String = "$REPO_URL/releases",
                       val apkUrl: String? = null, val error: String? = null) {
        fun newerThan(current: String): Boolean {
            val v = version ?: return false
            val c = parse(current) ?: return true
            for (i in 0 until 3) { if (v[i] != c[i]) return v[i] > c[i] }
            return false
        }
        val versionText: String get() = version?.joinToString(".") ?: tag
    }

    fun parse(s: String?): List<Int>? {
        val m = Regex("""(\d+)\.(\d+)(?:\.(\d+))?""").find(s ?: "") ?: return null
        return listOf(m.groupValues[1].toInt(), m.groupValues[2].toInt(), m.groupValues[3].ifEmpty { "0" }.toInt())
    }

    private val http by lazy { OkHttpClient.Builder().connectTimeout(15, TimeUnit.SECONDS).readTimeout(20, TimeUnit.SECONDS).build() }

    suspend fun latest(current: String): Release = withContext(Dispatchers.IO) {
        try {
            val req = Request.Builder().url("https://api.github.com/repos/$REPO/releases/latest")
                .header("Accept", "application/vnd.github+json").header("User-Agent", "DeckNow-Android/$current").build()
            http.newCall(req).execute().use { r ->
                if (r.code == 404) return@withContext Release(error = "GitHub 에 아직 릴리스가 없습니다")
                if (r.code == 403) return@withContext Release(error = "GitHub 요청 한도를 넘었습니다. 잠시 뒤 다시 확인하세요")
                if (!r.isSuccessful) return@withContext Release(error = "HTTP ${r.code}")
                val j = JSONObject(r.body?.string() ?: "{}")
                val tag = j.optString("tag_name")
                var apk: String? = null
                val assets = j.optJSONArray("assets")
                if (assets != null) for (i in 0 until assets.length()) {
                    val a = assets.getJSONObject(i)
                    if (a.optString("name").endsWith(".apk", true)) apk = a.optString("browser_download_url")
                }
                val v = parse(tag)
                Release(tag = tag, version = v, url = j.optString("html_url").ifEmpty { "$REPO_URL/releases" }, apkUrl = apk,
                        error = if (v == null) "릴리스 태그에서 버전을 읽지 못했습니다: $tag" else null)
            }
        } catch (e: Exception) { Release(error = e.message ?: e.javaClass.simpleName) }
    }
}

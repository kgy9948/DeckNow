package com.pclink.companion.net

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.FileProvider
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import okhttp3.OkHttpClient
import okhttp3.Request
import org.json.JSONObject
import java.io.File
import java.util.concurrent.TimeUnit

/**
 * 업데이트 확인: 늘 GitHub 저장소(kgy9948/DeckNow)의 최신 릴리스와 비교한다.
 * 태블릿 APK 는 DeckNow 릴리스에 같이 올라간다 (DeckNow-<버전>.apk).
 *  - 앱을 켤 때 하루 한 번 자동 확인 (설정 › 정보 에서 끔) → 새 버전이면 화면 위에 알림 카드
 *  - '받아서 설치': APK 를 앱 캐시에 받아 Android 설치 화면을 연다 (처음 한 번은 '이 출처 허용' 필요)
 */
object UpdateCheck {
    const val REPO = "kgy9948/TapDeck"
    const val REPO_URL = "https://github.com/$REPO"

    data class Release(val tag: String = "", val version: List<Int>? = null, val url: String = "$REPO_URL/releases",
                       val apkUrl: String? = null, val apkSize: Long = 0, val notes: String = "", val error: String? = null) {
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

    // ── 상태 (화면이 지켜봄) ──
    /** 마지막 확인 결과 */
    var last by mutableStateOf<Release?>(null)
    /** 화면 위 알림 카드로 보여 줄 새 버전 (닫으면 null) */
    var offer by mutableStateOf<Release?>(null)
    /** 받는 중이면 0..100, 아니면 -1 */
    var progress by mutableStateOf(-1)
    /** 받기 · 설치 단계의 안내 · 오류 */
    var status by mutableStateOf<String?>(null)
    var auto by mutableStateOf(true)
        private set
    /** 0 보다 크면 '지금 바로 확인' 요청 (개발용) */
    var checkRequest by mutableStateOf(0)
    /** 확인할 때 쓸 지금 버전 (개발용: adb ... --es dev_update_as 1.0.0 으로 낮춰서 시험) */
    var devCurrent: String? = null

    private lateinit var p: android.content.SharedPreferences

    fun init(ctx: Context) {
        p = ctx.getSharedPreferences("update", Context.MODE_PRIVATE)
        auto = p.getBoolean("auto", true)
        // 지난번에 받은 APK 는 지운다 (설치했든 안 했든)
        try { File(ctx.cacheDir, "update").listFiles()?.forEach { it.delete() } } catch (_: Exception) {}
    }

    fun changeAuto(on: Boolean) { auto = on; p.edit().putBoolean("auto", on).apply() }

    fun installedVersion(ctx: Context): String =
        try { ctx.packageManager.getPackageInfo(ctx.packageName, 0).versionName } catch (_: Exception) { null } ?: "?"

    fun current(ctx: Context): String = devCurrent ?: installedVersion(ctx)

    private val http by lazy { OkHttpClient.Builder().connectTimeout(15, TimeUnit.SECONDS).readTimeout(30, TimeUnit.SECONDS).build() }

    suspend fun latest(current: String): Release = withContext(Dispatchers.IO) {
        val r = try {
            val req = Request.Builder().url("https://api.github.com/repos/$REPO/releases/latest")
                .header("Accept", "application/vnd.github+json").header("User-Agent", "TapDeck-Android/$current").build()
            http.newCall(req).execute().use { r ->
                if (r.code == 404) return@use Release(error = "GitHub 에 아직 릴리스가 없습니다")
                if (r.code == 403) return@use Release(error = "GitHub 요청 한도를 넘었습니다. 잠시 뒤 다시 확인하세요")
                if (!r.isSuccessful) return@use Release(error = "HTTP ${r.code}")
                val j = JSONObject(r.body?.string() ?: "{}")
                val tag = j.optString("tag_name")
                var apk: String? = null; var size = 0L
                val assets = j.optJSONArray("assets")
                // 폰 · 태블릿 APK 만: 'TapDeck-<버전>.apk' 를 고르고, 시계용(Wear) 같은 다른 APK 는 건너뜀
                // (1.0.1: 마지막 .apk 를 고르다 DeckNow-Wear 를 폰 · 태블릿에 깔았음 → 시계 앱은 이제 zip 으로 올림)
                val phoneApk = Regex("""^TapDeck-\d+(\.\d+)*\.apk$""", RegexOption.IGNORE_CASE)
                var fallback: JSONObject? = null
                if (assets != null) for (i in 0 until assets.length()) {
                    val a = assets.getJSONObject(i); val n = a.optString("name")
                    if (phoneApk.matches(n)) { apk = a.optString("browser_download_url"); size = a.optLong("size"); break }
                    if (fallback == null && n.endsWith(".apk", true) && !n.contains("wear", true) && !n.contains("watch", true)) fallback = a
                }
                if (apk == null && fallback != null) { apk = fallback.optString("browser_download_url"); size = fallback.optLong("size") }
                val v = parse(tag)
                Release(tag = tag, version = v, url = j.optString("html_url").ifEmpty { "$REPO_URL/releases" }, apkUrl = apk, apkSize = size,
                        notes = j.optString("body"), error = if (v == null) "릴리스 태그에서 버전을 읽지 못했습니다: $tag" else null)
            }
        } catch (e: Exception) { Release(error = e.message ?: e.javaClass.simpleName) }
        withContext(Dispatchers.Main) { last = r }
        r
    }

    /** 앱을 켤 때: 하루(20시간)에 한 번만. 새 버전이고 그 버전을 '나중에' 로 닫지 않았으면 알림 카드 */
    suspend fun autoCheck(ctx: Context, force: Boolean = false) {
        if (!force && (!auto || System.currentTimeMillis() - p.getLong("lastCheck", 0) < 20 * 3600_000L)) return
        val cur = current(ctx)
        val r = latest(cur)
        if (r.error != null) return
        p.edit().putLong("lastCheck", System.currentTimeMillis()).apply()
        if (r.newerThan(cur) && (force || p.getString("skip", null) != r.versionText)) offer = r
    }

    /** 알림 카드 '나중에': 이 버전은 다시 띄우지 않음 (설정 › 정보 에서는 그대로 보임) */
    fun later(r: Release) { p.edit().putString("skip", r.versionText).apply(); offer = null }

    /** APK 를 받아 Android 설치 화면을 연다 */
    suspend fun downloadAndInstall(ctx: Context, r: Release) {
        val url = r.apkUrl ?: run { status = "이 릴리스에는 안드로이드 앱(APK)이 없습니다"; return }
        if (progress >= 0) return
        // 이 앱이 설치 화면을 열 수 있는지 먼저 (Android 8+: '알 수 없는 앱 설치' 허용)
        if (Build.VERSION.SDK_INT >= 26 && !ctx.packageManager.canRequestPackageInstalls()) {
            status = "설치하려면 '이 소스에서 가져온 앱 설치 허용' 을 켜고 돌아와 다시 누르세요"
            try {
                ctx.startActivity(Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:" + ctx.packageName)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
            } catch (_: Exception) {}
            return
        }
        com.pclink.companion.AfterUpdate.ask(ctx)
        status = null; progress = 0
        val file = try {
            withContext(Dispatchers.IO) {
                val dir = File(ctx.cacheDir, "update").apply { mkdirs() }
                val f = File(dir, "TapDeck-${r.versionText}.apk")
                val part = File(dir, f.name + ".part")
                val req = Request.Builder().url(url).header("User-Agent", "TapDeck-Android").build()
                http.newCall(req).execute().use { resp ->
                    if (!resp.isSuccessful) throw java.io.IOException("HTTP ${resp.code}")
                    val body = resp.body ?: throw java.io.IOException("빈 응답")
                    val total = body.contentLength().takeIf { it > 0 } ?: r.apkSize
                    var done = 0L; var lastP = -1
                    body.byteStream().use { inp ->
                        part.outputStream().use { out ->
                            val buf = ByteArray(64 * 1024)
                            while (true) {
                                val n = inp.read(buf); if (n < 0) break
                                out.write(buf, 0, n); done += n
                                if (total > 0) { val pc = (done * 100 / total).toInt(); if (pc != lastP) { lastP = pc; withContext(Dispatchers.Main) { progress = pc } } }
                            }
                        }
                    }
                    if (total > 0 && done != total) throw java.io.IOException("받은 크기가 맞지 않습니다 ($done / $total)")
                }
                f.delete(); if (!part.renameTo(f)) throw java.io.IOException("파일을 저장하지 못했습니다")
                f
            }
        } catch (e: Exception) {
            progress = -1; status = "받지 못했습니다: " + (e.message ?: e.javaClass.simpleName); return
        }
        progress = -1
        try {
            val uri = FileProvider.getUriForFile(ctx, ctx.packageName + ".update", file)
            com.pclink.companion.AfterUpdate.mark(ctx)
            ctx.startActivity(Intent(Intent.ACTION_VIEW).setDataAndType(uri, "application/vnd.android.package-archive")
                .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK))
            status = "설치 화면을 열었습니다 · '업데이트' 를 누르면 앱이 새 버전으로 다시 켜집니다"
        } catch (e: Exception) { status = "설치 화면을 열지 못했습니다: " + (e.message ?: e.javaClass.simpleName) }
    }
}

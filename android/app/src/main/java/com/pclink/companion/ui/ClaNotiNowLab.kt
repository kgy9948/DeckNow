package com.pclink.companion.ui

import android.Manifest
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import com.pclink.companion.MainActivity
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.*
import org.json.JSONObject

/**
 * 실험실: ClaNotiNow 플러그인. PC 의 DeckNow 가 Claude Code 후크로 모은 알림(작업 완료 · 질문 · 권한 확인 ·
 * 사용량 80/90/99/100% · 5시간/주간 초기화)을 가져와 이 기기 알림으로 띄운다. 앱이 살아 있는 동안 4초마다 확인.
 * 독립 앱(github.com/kgy9948/ClaNotiNow)과 같은 알림 내용 · 같은 판단 코드를 쓴다.
 */
object ClaNotiNowLab {
    private const val CH = "clanotinow"
    private var job: Job? = null
    private var last = -1L
    var state by mutableStateOf<JSONObject?>(null); private set
    var error by mutableStateOf<String?>(null); private set

    fun start(ctx: Context) {
        if (job != null) return
        val app = ctx.applicationContext
        val nm = app.getSystemService(NotificationManager::class.java)
        nm.createNotificationChannel(NotificationChannel(CH, "Claude Code 알림 (ClaNotiNow)", NotificationManager.IMPORTANCE_HIGH).apply { description = "PC 의 Claude Code 가 일을 마치거나 답을 기다릴 때" })
        job = CoroutineScope(SupervisorJob() + Dispatchers.IO).launch {
            while (isActive) {
                if (Experiments.claude && PcClient.host != null) poll(app)
                delay(4_000)
            }
        }
    }

    private suspend fun poll(ctx: Context) {
        try {
            val r = PcClient.getJson("/api/clanotinow?since=${maxOf(last, 0)}")
            state = r; error = null
            val items = r.optJSONArray("items")
            if (last < 0) { last = r.optLong("last"); return }   // 켜기 전에 쌓인 것은 띄우지 않음
            for (i in 0 until (items?.length() ?: 0)) {
                val it = items!!.getJSONObject(i)
                last = maxOf(last, it.optLong("id"))
                show(ctx, it.getJSONObject("alert"), it.optLong("id"))
            }
        } catch (e: Exception) {
            error = if (e.message?.contains("404") == true) "PC 의 DeckNow 를 최신으로 업데이트해 주세요" else e.message
        }
    }

    private fun show(ctx: Context, a: JSONObject, id: Long) {
        val body = a.optString("body")
        val big = buildString {
            append(body)
            a.optString("how").takeIf { it.isNotEmpty() }?.let { append("\n").append(it) }
            a.optString("ask").takeIf { it.isNotEmpty() && it != body }?.let { append("\n\n❓ ").append(it) }
            a.optJSONArray("options")?.let { o -> if (o.length() > 0) append("\n   선택지: ").append((0 until o.length()).joinToString(" / ") { o.optString(it) }) }
            a.optJSONArray("followups")?.let { f -> if (f.length() > 0) append("\n\n➕ 후속 작업 제안: ").append((0 until f.length()).joinToString(", ") { f.optString(it) }) }
        }
        val open = PendingIntent.getActivity(ctx, 0, Intent(ctx, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP), PendingIntent.FLAG_IMMUTABLE)
        val n = NotificationCompat.Builder(ctx, CH)
            .setSmallIcon(android.R.drawable.stat_notify_chat)
            .setContentTitle(a.optString("title")).setContentText(body)
            .setStyle(NotificationCompat.BigTextStyle().bigText(big))
            .setAutoCancel(true).setContentIntent(open).setPriority(NotificationCompat.PRIORITY_HIGH).build()
        runCatching { NotificationManagerCompat.from(ctx).notify((id % Int.MAX_VALUE).toInt(), n) }
    }

    suspend fun installHook(install: Boolean): String = try {
        val r = PcClient.post("/api/clanotinow/hook", JSONObject().put("install", install))
        if (!install) "PC 의 Claude Code 후크를 지웠습니다"
        else "설치했습니다. 새로 여는 Claude Code 세션부터 알림이 옵니다." +
            (if (r.optString("statusLine") == "other") "\n(다른 statusLine 이 있어 사용량 알림은 켜지 않았습니다)" else "")
    } catch (e: Exception) { "실패: ${e.message}" }

    suspend fun setRule(key: String, value: Any) = runCatching { PcClient.post("/api/clanotinow/rules", JSONObject().put(key, value)) }
    suspend fun test() = runCatching { PcClient.post("/api/clanotinow/test") }
}

/** 설정 → 실험실 → 'Claude Code 알림' 을 켰을 때 그 아래에 보이는 설정 */
@Composable
fun ClaNotiNowLabSettings() {
    val ctx = LocalContext.current
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    val perm = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {}
    LaunchedEffect(Unit) {
        ClaNotiNowLab.start(ctx)
        if (Build.VERSION.SDK_INT >= 33 && ContextCompat.checkSelfPermission(ctx, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED)
            perm.launch(Manifest.permission.POST_NOTIFICATIONS)
    }
    val s = ClaNotiNowLab.state
    val rules = s?.optJSONObject("rules")
    Column(Modifier.fillMaxWidth().padding(start = 40.dp, bottom = 8.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        ClaNotiNowLab.error?.let { Text(it, color = Warn, fontSize = 12.sp) }
        if (s != null) {
            val hook = s.optInt("hook"); val total = s.optInt("hookTotal", 5)
            Text(if (hook >= total) "PC 의 Claude Code 와 연결됨" + (if (s.optString("statusLine") == "ours") " · 사용량 포함" else "")
                 else "PC 의 Claude Code 에 아직 연결하지 않았습니다", color = TextSub, fontSize = 13.sp)
            s.optJSONObject("usage")?.let { u ->
                val five = u.optJSONObject("five")?.optDouble("pct")?.toInt(); val week = u.optJSONObject("week")?.optDouble("pct")?.toInt()
                Text("사용량: " + listOfNotNull(five?.let { "5시간 $it%" }, week?.let { "주간 $it%" }).joinToString(" · "), color = TextSub, fontSize = 13.sp)
            }
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Button(onClick = { scope.launch { toast.show(ClaNotiNowLab.installHook(true)) } }) { Text(if (hook >= total) "후크 다시 설치" else "PC 에 후크 설치") }
                if (hook > 0) TextButton(onClick = { scope.launch { toast.show(ClaNotiNowLab.installHook(false)) } }) { Text("후크 제거") }
                TextButton(onClick = { scope.launch { ClaNotiNowLab.test() } }) { Text("테스트") }
            }
            val mode = rules?.optString("mode") ?: "all"
            Row(verticalAlignment = Alignment.CenterVertically) {
                RadioButton(selected = mode == "all", onClick = { scope.launch { ClaNotiNowLab.setRule("mode", "all") } })
                Text("모든 세션이 끝났을 때", fontSize = 13.sp)
                RadioButton(selected = mode == "each", onClick = { scope.launch { ClaNotiNowLab.setRule("mode", "each") } })
                Text("세션마다", fontSize = 13.sp)
            }
            LabCheck("권한 확인 대기도 알림", rules?.optBoolean("permissionAlerts", true) ?: true) { scope.launch { ClaNotiNowLab.setRule("permissionAlerts", it) } }
            LabCheck("사용량 80 · 90 · 99 · 100% 알림", rules?.optBoolean("usageAlerts", true) ?: true) { scope.launch { ClaNotiNowLab.setRule("usageAlerts", it) } }
            LabCheck("5시간 사용량 초기화 알림", s.optBoolean("resetFive", true)) { scope.launch { ClaNotiNowLab.setRule("resetFive", it) } }
            LabCheck("주간 사용량 완전 초기화 알림", s.optBoolean("resetWeek", true)) { scope.launch { ClaNotiNowLab.setRule("resetWeek", it) } }
            Text("질문이 있거나 답을 기다리면 바로 알립니다. 앱이 켜져 있는 동안 받습니다 (꺼져 있어도 받으려면 ClaNotiNow 앱).", color = TextSub, fontSize = 12.sp)
        } else Text("PC 에 연결되면 설정이 보입니다.", color = TextSub, fontSize = 12.sp)
    }
}

@Composable
private fun LabCheck(label: String, value: Boolean, onChange: (Boolean) -> Unit) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Checkbox(checked = value, onCheckedChange = onChange)
        Text(label, fontSize = 13.sp, color = TextMain)
    }
}

package com.pclink.companion.ui

import android.Manifest
import android.annotation.SuppressLint
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.net.wifi.WifiManager
import android.os.BatteryManager
import android.os.Build
import android.os.PowerManager
import android.provider.Settings
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

/**
 * 실험실 '시스템 튜닝' (안드로이드 시스템을 건드림). 모두 기본 꺼짐 · 켤 때 경고 창 · 끄면 원래대로.
 *  - lab.wifiLowLatency : DeckNow 화면이 앞에 있는 동안 Wi-Fi 저지연(고성능) 잠금 — 저장되는 값 없음, 뒤로 가거나 끄면 풀림
 *  - lab.stayOnCharging : Settings.Global.stay_on_while_plugged_in = 7 (충전 중 화면 안 꺼짐) — WRITE_SECURE_SETTINGS 필요(adb 로 줌).
 *                         바꾸기 전 값을 labbak.stayOn 에 적어 두고 끄면 그 값으로 (그사이 직접 바꿨으면 건드리지 않음)
 *  - lab.batteryExempt  : 배터리 최적화에서 빼기 (Android 확인 창) — 켜기 전 상태를 labbak.battery 에. 끄면 원래 '최적화' 였으면 설정 화면으로 안내
 */
object LabSys {
    private const val P = "pclink"
    const val STAY_ON_VALUE = BatteryManager.BATTERY_PLUGGED_AC or BatteryManager.BATTERY_PLUGGED_USB or BatteryManager.BATTERY_PLUGGED_WIRELESS   // 7
    private fun prefs(ctx: Context) = ctx.getSharedPreferences(P, Context.MODE_PRIVATE)

    // ───────── Wi-Fi 저지연 잠금 ─────────
    private var lock: WifiManager.WifiLock? = null
    private var resumed = false

    /** MainActivity.onResume / onPause 에서 부름. 켜 둔 경우에만 잠금을 잡는다 */
    fun onResume(ctx: Context) { resumed = true; syncWifi(ctx) }
    fun onPause() { resumed = false; releaseWifi() }

    @SuppressLint("WakelockTimeout")
    fun syncWifi(ctx: Context) {
        if (!Experiments.wifiLowLatency || !resumed) { releaseWifi(); return }
        if (lock?.isHeld == true) return
        try {
            val wm = ctx.applicationContext.getSystemService(Context.WIFI_SERVICE) as WifiManager
            @Suppress("DEPRECATION")
            val mode = if (Build.VERSION.SDK_INT >= 29) WifiManager.WIFI_MODE_FULL_LOW_LATENCY else WifiManager.WIFI_MODE_FULL_HIGH_PERF
            lock = wm.createWifiLock(mode, "DeckNow:lab").apply { setReferenceCounted(false); acquire() }
        } catch (_: Exception) { lock = null }
    }

    fun releaseWifi() { try { lock?.let { if (it.isHeld) it.release() } } catch (_: Exception) {}; lock = null }
    val wifiHeld: Boolean get() = lock?.isHeld == true

    // ───────── 충전 중 화면 켜 두기 (Settings.Global) ─────────
    fun canWriteSecure(ctx: Context) = ctx.checkSelfPermission(Manifest.permission.WRITE_SECURE_SETTINGS) == PackageManager.PERMISSION_GRANTED
    fun adbGrant(ctx: Context) = "adb shell pm grant ${ctx.packageName} android.permission.WRITE_SECURE_SETTINGS"
    fun stayOnNow(ctx: Context) = Settings.Global.getInt(ctx.contentResolver, Settings.Global.STAY_ON_WHILE_PLUGGED_IN, 0)

    /** 원래 값을 먼저 적어 두고(이미 있으면 그대로) 7 로. 실패하면 이유 */
    fun applyStayOn(ctx: Context): String? {
        if (!canWriteSecure(ctx)) return "need-permission"
        return try {
            val p = prefs(ctx)
            if (!p.contains("labbak.stayOn")) p.edit().putInt("labbak.stayOn", stayOnNow(ctx)).commit()
            p.edit().putInt("labbak.stayOnApplied", STAY_ON_VALUE).commit()
            Settings.Global.putInt(ctx.contentResolver, Settings.Global.STAY_ON_WHILE_PLUGGED_IN, STAY_ON_VALUE)
            null
        } catch (e: Exception) { e.message ?: "실패" }
    }

    /** 적어 둔 값으로. 그사이 사용자가 바꿨으면 건드리지 않음. 권한이 없어 못 쓰면 기록을 남기고 false */
    fun restoreStayOn(ctx: Context): Boolean {
        val p = prefs(ctx)
        if (!p.contains("labbak.stayOn")) return true
        val orig = p.getInt("labbak.stayOn", 0)
        val applied = p.getInt("labbak.stayOnApplied", STAY_ON_VALUE)
        if (stayOnNow(ctx) == applied) {
            if (!canWriteSecure(ctx)) return false
            try { Settings.Global.putInt(ctx.contentResolver, Settings.Global.STAY_ON_WHILE_PLUGGED_IN, orig) } catch (_: Exception) { return false }
        }
        p.edit().remove("labbak.stayOn").remove("labbak.stayOnApplied").commit()
        return true
    }

    fun stayOnPending(ctx: Context) = prefs(ctx).contains("labbak.stayOn")

    // ───────── 배터리 최적화 예외 ─────────
    fun isExempt(ctx: Context) = (ctx.getSystemService(Context.POWER_SERVICE) as PowerManager).isIgnoringBatteryOptimizations(ctx.packageName)

    @SuppressLint("BatteryLife")
    fun requestExempt(ctx: Context) {
        val p = prefs(ctx)
        if (!p.contains("labbak.battery")) p.edit().putBoolean("labbak.battery", isExempt(ctx)).commit()
        if (isExempt(ctx)) return
        try { ctx.startActivity(Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:" + ctx.packageName)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
        catch (_: Exception) { openBatterySettings(ctx) }
    }

    /** 끌 때: 원래 '최적화' 상태였는데 지금 예외면 true (사용자가 설정에서 되돌려야 함 — 앱이 직접 되돌릴 수 없음) */
    fun batteryNeedsUserRestore(ctx: Context): Boolean {
        val p = prefs(ctx)
        val wasExempt = p.getBoolean("labbak.battery", true)
        p.edit().remove("labbak.battery").commit()
        return !wasExempt && isExempt(ctx)
    }

    fun openBatterySettings(ctx: Context) {
        try { ctx.startActivity(Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } catch (_: Exception) {}
    }

    /** 실험실 › 모두 되돌리기: 모든 실험 기능 끄기 + 시스템 값 원래대로. 돌려주는 값: 사용자가 직접 마저 할 일 (없으면 빈 목록) */
    fun revertAll(ctx: Context): List<String> {
        val left = mutableListOf<String>()
        Experiments.offAll()
        LabSpeech.release()
        releaseWifi()
        if (!restoreStayOn(ctx)) left += "충전 중 화면 켜 두기: 권한이 없어 되돌리지 못했습니다. 설정 › 개발자 옵션 › '화면 켜짐 상태 유지' 를 끄세요."
        if (batteryNeedsUserRestore(ctx)) left += "배터리 최적화: 열리는 화면에서 DeckNow 를 다시 '최적화' 로 바꾸세요."
        return left
    }
}

/** 시스템 튜닝 경고 창: 바꾸는 것 · 생길 수 있는 문제 · 되돌리는 법 → '이해했고 켭니다' */
@Composable
fun LabWarnDialog(title: String, change: List<String>, risk: List<String>, undo: List<String>, onOk: () -> Unit, onCancel: () -> Unit) {
    AlertDialog(
        onDismissRequest = onCancel,
        icon = { Icon(Icons.Filled.Warning, null, tint = Warn) },
        title = { Text(title) },
        text = {
            Column(Modifier.heightIn(max = 420.dp).verticalScroll(rememberScrollState())) {
                @Composable fun Sec(name: String, lines: List<String>) {
                    Text(name, fontWeight = FontWeight.Bold, color = TextMain, modifier = Modifier.padding(top = 8.dp, bottom = 2.dp))
                    lines.forEach { Row { androidx.compose.material3.Text("•  ", color = TextSub); Text(it, color = TextSub, fontSize = 13.sp) } }
                }
                Sec("바꾸는 것", change); Sec("생길 수 있는 문제", risk); Sec("되돌리는 법", undo)
            }
        },
        confirmButton = { Button(onClick = onOk) { Text("이해했고 켭니다") } },
        dismissButton = { TextButton(onClick = onCancel) { Text("취소") } }
    )
}

/** 설정 › 실험실 안의 시스템 튜닝 3줄 + 모두 되돌리기 */
@Composable
fun LabSystemSection() {
    val ctx = LocalContext.current
    var ask by remember { mutableStateOf<String?>(null) }        // 경고 창을 띄울 기능
    var needAdb by remember { mutableStateOf(false) }
    var revertAsk by remember { mutableStateOf(false) }
    var info by remember { mutableStateOf<String?>(null) }

    HorizontalDivider(Modifier.padding(vertical = 8.dp), color = BorderC)
    Text("⚙ 시스템을 건드리는 실험 기능 — 켤 때 무엇을 바꾸는지 보여 주고, 끄면 원래대로 되돌립니다.", color = Warn, fontSize = 12.sp, fontWeight = FontWeight.Bold)

    ExpRow(Icons.Filled.NetworkWifi, "⚙ Wi-Fi 지연 줄이기", "DeckNow 화면이 앞에 있는 동안 Wi-Fi 절전을 멈추고 저지연 모드로 둡니다. 버튼 반응 · 미니 모니터가 가끔 늦는 기기에.", Experiments.wifiLowLatency) {
        if (it) ask = "wifi" else { Experiments.wifiLowLatency = false; Experiments.save(); LabSys.releaseWifi() }
    }
    ExpRow(Icons.Filled.BatteryChargingFull, "⚙ 충전 중에는 화면 안 꺼짐", "덱 전용 태블릿처럼 충전기에 꽂아 두는 기기: 다른 앱을 보거나 DeckNow 를 닫아도 충전 중에는 화면이 꺼지지 않습니다.", Experiments.stayOnCharging) {
        if (it) { if (LabSys.canWriteSecure(ctx)) ask = "stayOn" else needAdb = true }
        else {
            Experiments.stayOnCharging = false; Experiments.save()
            if (!LabSys.restoreStayOn(ctx)) info = "권한이 없어 되돌리지 못했습니다. 설정 › 개발자 옵션 › '화면 켜짐 상태 유지' 를 끄세요."
        }
    }
    ExpRow(Icons.Filled.BatterySaver, "⚙ 배터리 최적화에서 빼기", "Android 가 DeckNow 를 뒤에서 멈추지 않게 합니다. 시계 · 밴드 중계와 Claude Code 알림이 끊기는 기기에.", Experiments.batteryExempt) {
        if (it) ask = "battery"
        else {
            Experiments.batteryExempt = false; Experiments.save()
            if (LabSys.batteryNeedsUserRestore(ctx)) { info = "열리는 화면에서 DeckNow 를 다시 '최적화' 로 바꾸세요 (앱이 직접 되돌릴 수 없습니다)."; LabSys.openBatterySettings(ctx) }
        }
    }
    Spacer(Modifier.height(6.dp))
    OutlinedButton(onClick = { revertAsk = true }) { Icon(Icons.Filled.SettingsBackupRestore, null); Spacer(Modifier.width(6.dp)); Text("실험실 › 모두 되돌리기") }
    Text("앱을 지우거나 데이터를 지우기 전에 누르세요. 잊었으면: 설정 › 개발자 옵션 › '화면 켜짐 상태 유지' 끄기, 설정 › 앱 › DeckNow › 배터리 › 최적화.", color = TextSub, fontSize = 12.sp)

    when (ask) {
        "wifi" -> LabWarnDialog("Wi-Fi 지연 줄이기 (시스템)",
            listOf("Wi-Fi 잠금 (저지연 · Android 10 미만은 고성능 모드) — DeckNow 화면이 앞에 있을 때만", "저장되는 설정은 없습니다"),
            listOf("그동안 Wi-Fi 가 절전하지 않아 배터리를 조금 더 씁니다"),
            listOf("여기서 끄거나 · 다른 앱으로 가거나 · DeckNow 를 닫으면 바로 풀립니다", "설정 › 실험실 › 모두 되돌리기"),
            onOk = { ask = null; Experiments.wifiLowLatency = true; Experiments.save(); LabSys.syncWifi(ctx) }, onCancel = { ask = null })
        "stayOn" -> LabWarnDialog("충전 중에는 화면 안 꺼짐 (시스템)",
            listOf("Settings.Global.stay_on_while_plugged_in : 지금 ${LabSys.stayOnNow(ctx)} → ${LabSys.STAY_ON_VALUE} (충전기 · USB · 무선 충전)", "개발자 옵션의 '화면 켜짐 상태 유지' 와 같은 값 · 바꾸기 전 값을 적어 둡니다"),
            listOf("충전 중에는 어떤 앱에서도 화면이 꺼지지 않아 OLED 화면 잔상 · 발열이 생길 수 있습니다 (DeckNow 화면 보호기 · 번인 방지를 함께 쓰세요)", "충전 중 잠금 화면이 자동으로 켜지지 않습니다"),
            listOf("여기서 끄면 적어 둔 값으로 정확히 되돌립니다 (그사이 직접 바꿨으면 건드리지 않음)", "앱을 지우기 전에: 설정 › 실험실 › 모두 되돌리기", "잊었으면: 설정 › 개발자 옵션 › '화면 켜짐 상태 유지' 끄기"),
            onOk = {
                ask = null
                val err = LabSys.applyStayOn(ctx)
                if (err == null) { Experiments.stayOnCharging = true; Experiments.save() } else info = tr("켜지 못했습니다: ") + err
            }, onCancel = { ask = null })
        "battery" -> LabWarnDialog("배터리 최적화에서 빼기 (시스템)",
            listOf("Android 배터리 최적화 예외 목록에 DeckNow 추가 (Android 확인 창이 한 번 더 뜹니다)", "켜기 전 상태를 적어 둡니다"),
            listOf("뒤에서 연결을 유지하는 기능을 켜 두면 배터리를 더 쓸 수 있습니다"),
            listOf("여기서 끄면 원래 '최적화' 였을 때 설정 화면을 열어 드립니다 (Android 는 앱이 직접 되돌리게 하지 않음)", "설정 › 앱 › DeckNow › 배터리 › 최적화"),
            onOk = { ask = null; LabSys.requestExempt(ctx); Experiments.batteryExempt = true; Experiments.save() }, onCancel = { ask = null })
    }
    if (needAdb) {
        val cmd = LabSys.adbGrant(ctx)
        AlertDialog(
            onDismissRequest = { needAdb = false },
            title = { Text("권한이 필요합니다") },
            text = {
                Column {
                    Text("이 기능은 시스템 설정을 바꾸는 권한(WRITE_SECURE_SETTINGS)이 필요합니다. PC 에 이 기기를 USB 로 연결하고 (USB 디버깅 켜기) 아래 명령을 한 번 실행한 뒤 다시 켜세요.", color = TextSub, fontSize = 13.sp)
                    Spacer(Modifier.height(8.dp))
                    androidx.compose.material3.Text(cmd, fontFamily = FontFamily.Monospace, fontSize = 12.sp, color = TextMain)
                }
            },
            confirmButton = {
                TextButton(onClick = {
                    (ctx.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager).setPrimaryClip(ClipData.newPlainText("adb", cmd))
                    needAdb = false
                }) { Text("명령 복사") }
            },
            dismissButton = { TextButton(onClick = { needAdb = false }) { Text("닫기") } }
        )
    }
    if (revertAsk) AlertDialog(
        onDismissRequest = { revertAsk = false },
        title = { Text("실험실 › 모두 되돌리기") },
        text = { Text("실험 기능을 모두 끄고 바꾼 시스템 값을 원래대로 되돌릴까요?") },
        confirmButton = {
            Button(onClick = {
                revertAsk = false
                val left = LabSys.revertAll(ctx)
                info = if (left.isEmpty()) tr("되돌렸습니다: 실험 기능을 모두 끄고 바꾼 시스템 값을 원래대로.") else left.joinToString("\n") { tr(it) }
                if (left.any { it.startsWith("배터리") }) LabSys.openBatterySettings(ctx)
            }) { Text("모두 되돌리기") }
        },
        dismissButton = { TextButton(onClick = { revertAsk = false }) { Text("취소") } }
    )
    info?.let { m -> AlertDialog(onDismissRequest = { info = null }, text = { Text(m) }, confirmButton = { TextButton(onClick = { info = null }) { Text("확인") } }) }
}

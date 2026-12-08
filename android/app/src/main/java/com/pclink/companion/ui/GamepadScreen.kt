package com.pclink.companion.ui

import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.launch
import org.json.JSONObject

/** GNow: DeckNow 의 게임 스트리밍 앱 (Artemis·Moonlight 포크). 정식 · 디버그 빌드 */
private val GNowPackages = listOf("com.decknow.gnow", "com.decknow.gnow.debug", "com.decknow.gnow.root")
private val MoonlightPackages = listOf("com.limelight", "com.limelight.root")
private val ArtemisPackages = listOf("com.limelight.noir", "com.limelight.noir.root")

private fun Context.firstInstalled(pkgs: List<String>) =
    pkgs.firstOrNull { p -> try { packageManager.getPackageInfo(p, 0); true } catch (_: PackageManager.NameNotFoundException) { false } }

private fun Context.openUrl(url: String) {
    try { startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } catch (_: Exception) {}
}

/**
 * 게임패드 / 게임 스트리밍
 *  - GNow (기본): PC 에 Sunshine 이나 Apollo 가 있어야 켜진다. 없으면 버튼을 끄고 설치 안내.
 *  - 문제가 있으면 Moonlight · Artemis 로 열기 (설치돼 있으면 바로, 없으면 설치 페이지)
 *  - GNow · Moonlight · Artemis 는 PC 와 페어링을 각각 따로 한다 (DeckNow 페어링과 별개)
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun GamepadScreen() {
    val ctx = LocalContext.current
    val toast = LocalToaster.current
    val scope = rememberCoroutineScope()
    var g by remember { mutableStateOf<JSONObject?>(null) }
    var err by remember { mutableStateOf<String?>(null) }
    var refresh by remember { mutableIntStateOf(0) }
    val gnow = remember(refresh) { ctx.firstInstalled(GNowPackages) }
    val moonlight = remember(refresh) { ctx.firstInstalled(MoonlightPackages) }
    val artemis = remember(refresh) { ctx.firstInstalled(ArtemisPackages) }
    LaunchedEffect(refresh) {
        try { g = PcClient.getJson("/api/gaming"); err = null } catch (e: Exception) { err = e.message }
    }
    val ready = g?.optBoolean("ready") == true
    val server = g?.optString("server")?.takeIf { it.isNotBlank() && it != "null" }
    val ip = g?.optJSONObject("moonlight")?.optString("ip") ?: PcClient.host?.address

    fun launch(pkg: String, name: String) {
        val i = ctx.packageManager.getLaunchIntentForPackage(pkg)
        if (i != null) ctx.startActivity(i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) else toast.show("$name 를 열 수 없습니다", true)
    }
    fun pcOpen(page: String, what: String) = scope.launch {
        try { PcClient.post("/api/gaming/webui?page=$page"); toast.show("PC 화면에 $what 을(를) 열었습니다") } catch (e: Exception) { toast.show(e.message ?: "실패", true) }
    }

    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(24.dp), verticalArrangement = Arrangement.spacedBy(16.dp)) {
        PageTitle("게임패드 · 게임 스트리밍", "GNow 로 PC 게임을 이 기기에서 하고, 하드웨어 키보드·마우스·게임패드나 화면 컨트롤러로 조작합니다.") {
            IconButton(onClick = { refresh++ }) { Icon(Icons.Filled.Refresh, "새로고침") }
        }

        // ── PC 쪽 서버 상태 ──
        SectionCard("PC 의 게임 스트리밍 서버") {
            if (err != null) Text("상태를 가져오지 못했습니다: $err", color = Bad)
            g?.let { o ->
                StatusLine("서버", server ?: "설치 안 됨", server != null)
                StatusLine("스트리밍 포트 47989", if (o.optBoolean("listening")) "열림 · 연결 가능" else "닫힘", o.optBoolean("listening"))
                StatusLine("가상 게임패드 드라이버 (ViGEmBus)", if (o.optBoolean("gamepadReady")) "설치됨" else "없음", o.optBoolean("gamepadReady"))
                Text(o.optString("message"), color = if (ready) TextSub else Warn, fontSize = 13.sp, modifier = Modifier.padding(top = 6.dp))
                o.optString("hint").takeIf { it.isNotBlank() && it != "null" }?.let { Text(it, color = TextSub, fontSize = 12.sp) }
                FlowRow(Modifier.padding(top = 8.dp), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    if (server == null) {
                        OutlinedButton(onClick = { pcOpen("dl-sunshine", "Sunshine 다운로드 페이지") }) { Text("PC에서 Sunshine 받기") }
                        OutlinedButton(onClick = { pcOpen("dl-apollo", "Apollo 다운로드 페이지") }) { Text("PC에서 Apollo 받기") }
                    } else {
                        OutlinedButton(onClick = { pcOpen("pin", "$server PIN 입력 화면") }) { Text("PC에서 PIN 입력 화면 열기") }
                        OutlinedButton(onClick = { pcOpen("", "$server 설정 화면") }) { Text("PC에서 $server 설정 열기") }
                    }
                    if (!o.optBoolean("gamepadReady")) OutlinedButton(onClick = { pcOpen("dl-vigem", "ViGEmBus 다운로드 페이지") }) { Text("PC에서 ViGEmBus 받기") }
                }
                Spacer(Modifier.height(6.dp))
                Text("이 PC 주소", color = TextSub, fontSize = 13.sp)
                Text("$ip  (${o.optJSONObject("moonlight")?.optString("host")})", fontSize = 22.sp, fontWeight = FontWeight.Bold)
            }
        }

        // ── GNow ──
        SectionCard("GNow") {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Icon(Icons.Filled.SportsEsports, null, tint = if (gnow != null && ready) Good else TextSub, modifier = Modifier.size(40.dp))
                Spacer(Modifier.width(14.dp))
                Column(Modifier.weight(1f)) {
                    Text(
                        when {
                            gnow == null -> "GNow 가 설치되어 있지 않음"
                            server == null -> "PC에 Sunshine/Apollo 가 없어 쓸 수 없음"
                            !ready -> "$server 가 꺼져 있어 쓸 수 없음"
                            else -> "준비됨 · $server"
                        }, fontWeight = FontWeight.SemiBold
                    )
                    Text(
                        when {
                            gnow == null -> "DeckNow 와 함께 받은 GNow.apk 를 설치하세요. 그동안 아래 Moonlight·Artemis 를 쓸 수 있습니다."
                            !ready -> "위의 'PC 의 게임 스트리밍 서버'를 먼저 준비하세요."
                            else -> "해상도·주사율·비트레이트, 입력 설정은 GNow 설정에서 바꿉니다. 처음에는 GNow 에서 따로 페어링(PIN)해야 합니다."
                        }, color = TextSub, fontSize = 13.sp
                    )
                }
            }
            FlowRow(Modifier.padding(top = 10.dp), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                Button(enabled = gnow != null && ready, onClick = { launch(gnow!!, "GNow") }) { Icon(Icons.Filled.PlayArrow, null); Spacer(Modifier.width(6.dp)); Text("GNow 열기") }
                OutlinedButton(enabled = gnow != null && ready && ip != null, onClick = {
                    // gnow://주소:포트?name=PC이름 → GNow 가 확인 창을 띄우고 그 주소로 PC 를 추가 (그다음 PC 를 눌러 PIN 페어링)
                    try {
                        ctx.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse("gnow://$ip:47989?name=${Uri.encode(g?.optJSONObject("moonlight")?.optString("host") ?: "PC")}")).setPackage(gnow).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
                    } catch (e: Exception) { toast.show("GNow 에 PC 를 추가하지 못했습니다: ${e.message}", true) }
                }) { Icon(Icons.Filled.AddLink, null); Spacer(Modifier.width(6.dp)); Text("GNow 에 이 PC 추가") }
            }
        }

        // ── 예비: Moonlight / Artemis ──
        SectionCard("GNow 가 안 되거나 불안정할 때") {
            Text("같은 PC 서버(Sunshine/Apollo)에 원래 앱으로 붙습니다. 각 앱도 처음 한 번 따로 페어링해야 합니다.", color = TextSub, fontSize = 13.sp)
            FlowRow(Modifier.padding(top = 10.dp), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                if (moonlight != null) OutlinedButton(onClick = { launch(moonlight, "Moonlight") }) { Text("Moonlight 열기") }
                else OutlinedButton(onClick = {
                    try { ctx.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse("market://details?id=com.limelight")).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
                    catch (_: Exception) { ctx.openUrl("https://play.google.com/store/apps/details?id=com.limelight") }
                }) { Icon(Icons.Filled.Download, null); Spacer(Modifier.width(6.dp)); Text("Moonlight 설치") }
                if (artemis != null) OutlinedButton(onClick = { launch(artemis, "Artemis") }) { Text("Artemis 열기") }
                else OutlinedButton(onClick = { ctx.openUrl("https://github.com/ClassicOldSong/moonlight-android/releases/latest") }) { Icon(Icons.Filled.Download, null); Spacer(Modifier.width(6.dp)); Text("Artemis 받기") }
            }
            if (server == "Apollo") Text("Apollo 를 쓰면 Artemis·GNow 의 가상 모니터·권한 기능을 모두 쓸 수 있습니다. Moonlight 는 기본 기능만 됩니다.", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
        }

        SectionCard("처음 연결하는 순서") {
            listOf(
                "1. PC에 Sunshine 또는 Apollo 를 설치하고 실행합니다 (위 상태가 초록색).",
                "2. 'GNow 에 이 PC 추가' 를 누르거나, GNow 에서 PC가 자동으로 보이면 그것을 누릅니다.",
                "3. GNow 가 보여 주는 4자리 PIN 을 PC의 Sunshine/Apollo 웹 화면 → PIN 에 입력합니다 ('PC에서 PIN 입력 화면 열기').",
                "4. 'Desktop' 이나 게임을 고르면 시작합니다. 해상도·주사율·비트레이트·코덱·입력은 GNow 설정에서 바꿉니다.",
                "5. 블루투스/USB 게임패드·키보드·마우스를 이 기기에 연결하면 그대로 PC로 전달됩니다 (게임패드는 ViGEmBus 필요)."
            ).forEach { Text(it, fontSize = 14.sp, modifier = Modifier.padding(vertical = 3.dp)) }
        }
    }
}

@Composable
private fun StatusLine(label: String, value: String, ok: Boolean) {
    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth().padding(vertical = 4.dp)) {
        Icon(if (ok) Icons.Filled.CheckCircle else Icons.Filled.Error, null, tint = if (ok) Good else Warn, modifier = Modifier.size(20.dp))
        Spacer(Modifier.width(10.dp))
        Text(label, modifier = Modifier.weight(1f))
        Text(value, color = if (ok) Good else Warn)
    }
}

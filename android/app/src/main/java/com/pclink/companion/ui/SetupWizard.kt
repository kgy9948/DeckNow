package com.pclink.companion.ui

import android.content.Context
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.MenuSide
import com.pclink.companion.NavMode
import com.pclink.companion.R
import com.pclink.companion.UiPrefs
import com.pclink.companion.net.PcClient
import com.pclink.companion.net.SavedHost
import kotlinx.coroutines.launch

/**
 * 처음 실행할 때 초기 설정: 언어 → 테마 → 메뉴 → 화면 → PC 연결(페어링) → 집 밖에서 연결 (PC 의 UPnP · VPN) → 실험실 → 준비 완료.
 * 모든 단계는 건너뛸 수 있고, 아무것도 고르지 않으면 기본값 그대로다. 실험실의 시스템 튜닝은 원래의 경고 창을 그대로 거친다.
 * 이미 PC 를 저장해 둔 기기(예전 버전에서 올린 경우)는 띄우지 않는다. 설정 › 초기 설정에서 다시 열 수 있다.
 */
object SetupState {
    private var p: android.content.SharedPreferences? = null
    var show by mutableStateOf(false)
    var step by mutableIntStateOf(0)

    fun init(ctx: Context) {
        val s = ctx.getSharedPreferences("pclink", Context.MODE_PRIVATE)
        p = s
        if (!s.getBoolean("setupDone", false)) {
            if (PcClient.savedHosts().isNotEmpty()) s.edit().putBoolean("setupDone", true).apply()   // 이미 쓰던 기기
            else show = true
        }
    }

    fun open(at: Int = 0) { step = at; show = true }
    fun finish() { show = false; step = 0; p?.edit()?.putBoolean("setupDone", true)?.apply() }
}

private val Steps = listOf("환영합니다", "테마", "메뉴", "화면", "PC 연결", "집 밖에서 연결", "실험실", "준비 완료")
private const val StepPc = 4
private const val StepRemote = 5
private const val StepLabs = 6

/** 켜 둔 실험 기능 수 (요약용) */
private fun labsOn(): Int = with(Experiments) {
    listOf(airMouse, shake, flip, voice, notifications, audio, claude, speak, proximityWake, wifiLowLatency, stayOnCharging, batteryExempt).count { it }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun SetupWizard(onConnected: () -> Unit) {
    val st = SetupState
    var connected by remember { mutableStateOf(PcClient.host != null) }
    val wide = LocalConfiguration.current.screenWidthDp >= 700
    val last = Steps.size - 1
    fun go(i: Int) { st.step = i.coerceIn(0, last) }

    Column(Modifier.fillMaxSize().background(Bg).systemBarsPadding().padding(horizontal = if (wide) 48.dp else 20.dp, vertical = 20.dp)) {
        // ── 머리글: 로고 · 단계 ──
        Row(verticalAlignment = Alignment.CenterVertically) {
            Image(painterResource(R.drawable.app_logo), null, Modifier.size(44.dp).clip(RoundedCornerShape(12.dp)))
            Spacer(Modifier.width(12.dp))
            Column(Modifier.weight(1f)) {
                Text("TapDeck 초기 설정", color = TextMain, fontSize = 20.sp, fontWeight = FontWeight.Bold)
                Text("${st.step + 1} / ${Steps.size} · ${Steps[st.step]}", color = TextSub, fontSize = 13.sp)
            }
            TextButton(onClick = { st.finish() }) { Text("건너뛰기") }
        }
        Spacer(Modifier.height(10.dp))
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            Steps.indices.forEach { i ->
                Box(Modifier.weight(1f).height(4.dp).clip(RoundedCornerShape(2.dp)).background(if (i <= st.step) Accent else TextSub.copy(alpha = 0.25f)))
            }
        }
        Spacer(Modifier.height(16.dp))

        // ── 본문 ──
        Box(Modifier.weight(1f).fillMaxWidth()) {
            when (st.step) {
                0 -> Scroll {
                    Text("PC 를 이 기기로 조작하는 TapDeck 에 오신 것을 환영합니다.", color = TextMain, fontSize = 17.sp)
                    Text("덱(스트림덱) · 리모컨 · 미니 모니터 · 볼륨 믹서 · PC 상태 · Rewynd 클립을 한곳에서 씁니다. 먼저 PC 에서 TapDeck 을 실행해 두세요.",
                        color = TextSub, fontSize = 14.sp, modifier = Modifier.padding(top = 6.dp))
                    Spacer(Modifier.height(16.dp))
                    SectionCard("언어 · Language") {
                        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            listOf("auto" to "자동 (기기 언어)", "ko" to "한국어", "en" to "English").forEach { (k, l) ->
                                FilterChip(I18n.pref == k, { I18n.set(k) }, label = { Text(l) })
                            }
                        }
                    }
                }
                1 -> Scroll {
                    Text("화면 모양을 고르세요. PC 의 TapDeck · Rewynd 와 같은 12가지 테마입니다.", color = TextSub, fontSize = 14.sp)
                    Spacer(Modifier.height(10.dp))
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f)) {
                            Text("이 기기의 밝은/어두운 모드 따라가기", color = TextMain)
                            Text("기본·라이트·심플·리퀴드·오픈소스 는 밝은↔다크 를 기기 설정에 맞춰 바꿉니다", color = TextSub, fontSize = 12.sp)
                        }
                        Switch(Themes.followSystem, { Themes.changeFollowSystem(it) })
                    }
                    Spacer(Modifier.height(12.dp))
                    val cols = if (wide) 4 else 2
                    Themes.all.chunked(cols).forEach { row ->
                        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                            row.forEach { th ->
                                ThemePreview(th, th.name == Themes.cur.name, Modifier.weight(1f)) {
                                    Themes.set(th)
                                    if (Themes.followSystem && Themes.forSystem(th.name, Themes.systemDark) != th.name) Themes.changeFollowSystem(false)
                                }
                            }
                            repeat(cols - row.size) { Spacer(Modifier.weight(1f)) }
                        }
                        Spacer(Modifier.height(12.dp))
                    }
                }
                2 -> Scroll {
                    Text("화면 메뉴(덱 · 리모컨 · 모니터 …)를 어떻게 둘지 고르세요. 나중에 메뉴 맨 위 PC 이름을 눌러 바꿀 수 있습니다.", color = TextSub, fontSize = 14.sp)
                    Spacer(Modifier.height(12.dp))
                    SectionCard("표시 방식") {
                        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            NavMode.entries.forEach { m -> FilterChip(UiPrefs.navMode == m, { UiPrefs.setNav(m) }, label = { Text(m.label) }, leadingIcon = { Icon(m.icon, null, Modifier.size(18.dp)) }) }
                        }
                        Text(when (UiPrefs.navMode) {
                            NavMode.Pinned -> "메뉴가 항상 화면 가장자리에 붙어 있습니다."
                            NavMode.Floating -> "떠 있는 버튼을 눌러 메뉴를 엽니다 (버튼은 끌어서 옮길 수 있음)."
                            NavMode.Hidden -> "메뉴를 숨기고, 가장자리 손잡이를 밀어서 엽니다 (화면을 가장 넓게)."
                        }, color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
                    }
                    Spacer(Modifier.height(12.dp))
                    SectionCard("위치") {
                        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            MenuSide.entries.forEach { s -> FilterChip(UiPrefs.side == s, { UiPrefs.changeSide(s) }, label = { Text(s.label) }, leadingIcon = { Icon(s.icon, null, Modifier.size(18.dp)) }) }
                        }
                    }
                    Spacer(Modifier.height(12.dp))
                    SectionCard("성능 프리셋 (이 기기)") {
                        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            ResMode.entries.filter { it != ResMode.Custom }.forEach { m ->
                                FilterChip(ResLimit.mode == m, { ResLimit.mode = m; ResLimit.save() }, label = { Text(m.label + if (m == ResMode.Balanced) " (권장)" else "") })
                            }
                        }
                        Text(ResLimit.mode.desc, color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
                    }
                }
                3 -> Scroll {
                    Text("TapDeck 을 켜 둔 동안 이 기기 화면을 어떻게 할지 고르세요. 덱 · 미니 모니터로 오래 세워 두는 기기라면 화면 보호기와 번인 방지를 권합니다.", color = TextSub, fontSize = 14.sp)
                    Spacer(Modifier.height(12.dp))
                    SectionCard("화면 켜짐") {
                        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            ScreenMode.entries.forEach { m -> FilterChip(DisplayPrefs.screenMode == m, { DisplayPrefs.screenMode = m; DisplayPrefs.save() }, label = { Text(m.label) }) }
                        }
                        Text(DisplayPrefs.screenMode.desc, color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
                    }
                    Spacer(Modifier.height(12.dp))
                    SectionCard("밝기 · 번인") {
                        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            BrightMode.entries.forEach { m -> FilterChip(DisplayPrefs.brightMode == m, { DisplayPrefs.brightMode = m; DisplayPrefs.save() }, label = { Text(m.label) }) }
                        }
                        Text(DisplayPrefs.brightMode.desc, color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
                        OptSwitch("번인 방지 (권장)", "화면 전체를 90초마다 1~2픽셀씩 옮기고, 화면 보호기 내용도 천천히 움직여 OLED/LCD 잔상을 막습니다.", DisplayPrefs.burnIn) { DisplayPrefs.burnIn = it; DisplayPrefs.save() }
                    }
                    Text("화면 보호기 모양 · 시간은 설정 › 화면 켜짐 · 화면 보호기에서 더 고를 수 있습니다.", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 10.dp))
                }
                StepPc -> Column(Modifier.fillMaxSize()) {
                    if (connected) {
                        Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).background(Accent.copy(alpha = 0.15f)).padding(12.dp), verticalAlignment = Alignment.CenterVertically) {
                            Icon(Icons.Filled.CheckCircle, null, tint = Accent)
                            Spacer(Modifier.width(8.dp))
                            Text("${PcClient.host?.name ?: "PC"} 에 연결했습니다. [다음] 을 누르세요.", color = TextMain)
                        }
                        Spacer(Modifier.height(8.dp))
                    } else {
                        Text("PC 의 TapDeck 창(또는 PC 초기 설정 › 폰/태블릿 연결)에 나온 6자리 PIN 으로 연결합니다. 같은 Wi-Fi 면 자동으로 찾습니다.",
                            color = TextSub, fontSize = 14.sp, modifier = Modifier.padding(bottom = 4.dp))
                    }
                    Box(Modifier.weight(1f).fillMaxWidth()) {
                        ConnectScreen(onConnected = { connected = true; onConnected(); go(StepRemote) })
                    }
                }
                StepRemote -> Scroll { RemoteStep() }
                StepLabs -> Scroll {
                    Text("아직 다듬는 중인 기능입니다. 모두 꺼져 있고, 켜지 않으면 아무것도 바뀌지 않습니다. 시스템 설정을 바꾸는 것(⚙)은 켤 때 무엇을 바꾸는지 · 되돌리는 법을 먼저 보여 줍니다.", color = TextSub, fontSize = 14.sp)
                    Spacer(Modifier.height(12.dp))
                    SectionCard("실험실") { LabsBody(rememberDeckButtons()) }
                }
                else -> Scroll {
                    Text("준비가 끝났습니다.", color = TextMain, fontSize = 18.sp, fontWeight = FontWeight.Bold)
                    Spacer(Modifier.height(12.dp))
                    SectionCard {
                        SumRow("언어", when (I18n.pref) { "ko" -> "한국어"; "en" -> "English"; else -> "자동 (기기 언어)" }) { go(0) }
                        SumRow("테마", Themes.cur.name + if (Themes.followSystem) " · 기기 모드 따라감" else "") { go(1) }
                        SumRow("메뉴", "${UiPrefs.navMode.label} · ${UiPrefs.side.label}") { go(2) }
                        SumRow("성능 프리셋", ResLimit.mode.label) { go(2) }
                        SumRow("화면", DisplayPrefs.screenMode.label + if (DisplayPrefs.burnIn) " · 번인 방지" else "") { go(3) }
                        SumRow("PC", PcClient.host?.name ?: "아직 연결 안 함 — 연결 탭에서 할 수 있습니다", warn = PcClient.host == null) { go(StepPc) }
                        SumRow("집 밖에서", PcClient.host?.let { h -> if (h.addresses.any { !SavedHost.isLan(it) }) "주소 ${h.addresses.size}개 저장됨 · 자동 전환" else "같은 Wi-Fi 에서만" } ?: "PC 연결 뒤") { go(StepRemote) }
                        SumRow("실험실", labsOn().let { if (it == 0) "모두 꺼짐" else "켜 둔 기능 ${it}개" }) { go(StepLabs) }
                    }
                    Text("이 과정은 설정 › 초기 설정 다시 하기 로 다시 열 수 있습니다.", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 10.dp))
                }
            }
        }

        // ── 아래 단추 ──
        Spacer(Modifier.height(12.dp))
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            if (st.step > 0) OutlinedButton(onClick = { go(st.step - 1) }) { Icon(Icons.Filled.ArrowBack, null); Spacer(Modifier.width(6.dp)); Text("이전") }
            Spacer(Modifier.weight(1f))
            Button(onClick = { if (st.step == last) st.finish() else go(st.step + 1) }) {
                Text(when {
                    st.step == last -> "시작하기"
                    st.step == StepPc && !connected -> "연결 없이 다음"
                    else -> "다음"
                })
                Spacer(Modifier.width(6.dp)); Icon(if (st.step == last) Icons.Filled.Check else Icons.Filled.ArrowForward, null)
            }
        }
    }
}

@Composable
private fun Scroll(content: @Composable ColumnScope.() -> Unit) {
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()), content = content)
}

@Composable
private fun OptSwitch(title: String, desc: String, on: Boolean, set: (Boolean) -> Unit) {
    Row(Modifier.fillMaxWidth().padding(top = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text(title, color = TextMain, fontWeight = FontWeight.Medium)
            Text(desc, color = TextSub, fontSize = 12.sp)
        }
        Switch(on, set)
    }
}

/** 집 밖에서 연결: PC 의 UPnP (PC 창에서만 켬 · 경고) · VPN · 이 앱의 자동 주소 전환 */
@Composable
private fun RemoteStep() {
    val scope = rememberCoroutineScope()
    var addrs by remember { mutableStateOf(PcClient.host?.addresses ?: emptyList()) }
    var busy by remember { mutableStateOf(false) }
    Text("집 밖(모바일 데이터 · 다른 Wi-Fi)에서도 PC 에 연결하는 방법은 두 가지입니다. 필요 없으면 건너뛰세요 — 같은 Wi-Fi 에서는 그대로 됩니다.", color = TextSub, fontSize = 14.sp)
    Spacer(Modifier.height(12.dp))
    SectionCard("① PC 에서 UPnP 켜기 (공유기 포트 자동 열기)") {
        Text("PC 의 TapDeck 창 › 기능 · 권한 › '인터넷에서 연결 (UPnP)' 을 켜면 공유기가 TapDeck 포트를 이 PC 로 엽니다. 이 앱은 같은 Wi-Fi 에서 한 번 연결해 두면 PC 가 알려 주는 공유기 바깥 주소를 저장했다가, 밖에서는 그 주소로 알아서 바꿉니다.", color = TextMain, fontSize = 13.sp)
        Text("⚠ PC 포트가 인터넷에 공개되고 연결은 암호화되지 않습니다. 믿을 수 있는 내 네트워크에서만 켜세요. 인터넷에서는 페어링할 수 없습니다 (페어링은 같은 Wi-Fi 에서).", color = Warn, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
        Text("이 설정은 PC 에서만 바꿀 수 있습니다 (켤 때 PC 에 경고 창이 뜹니다).", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 4.dp))
    }
    Spacer(Modifier.height(12.dp))
    SectionCard("② VPN (Tailscale 등) — 포트를 열지 않아 더 안전") {
        Text("집 밖에서는 Tailscale 같은 VPN 으로 연결할 수 있습니다: PC 와 폰/태블릿 모두 같은 VPN 에 로그인 → 폰/태블릿 'PC 연결 › 주소로 연결' 에 VPN 주소 입력. 한 번 연결하면 집(LAN) ↔ 밖(VPN) 주소를 폰/태블릿이 알아서 바꿉니다.", color = TextMain, fontSize = 13.sp)
    }
    val h = PcClient.host
    if (h != null) {
        Spacer(Modifier.height(12.dp))
        SectionCard("이 PC 의 저장된 주소") {
            addrs.forEach { a ->
                Text("$a  ·  " + tr(if (SavedHost.isLan(a)) "집 (LAN)" else if (SavedHost.isVpn(a)) "VPN" else "인터넷 (공유기 바깥)"), color = TextMain, fontSize = 13.sp)
            }
            OutlinedButton(enabled = !busy, onClick = {
                busy = true
                scope.launch {
                    try { PcClient.reachable(h) } catch (_: Exception) {}
                    addrs = PcClient.savedHosts().firstOrNull { it.id == h.id }?.addresses ?: addrs
                    busy = false
                }
            }, modifier = Modifier.padding(top = 8.dp)) { Icon(Icons.Filled.Refresh, null); Spacer(Modifier.width(6.dp)); Text(if (busy) "확인 중…" else "PC 에 다시 물어 주소 새로 받기") }
        }
    }
}

@Composable
private fun SumRow(label: String, value: String, warn: Boolean = false, change: () -> Unit) {
    Row(Modifier.fillMaxWidth().padding(vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(label, color = TextSub, fontSize = 13.sp, modifier = Modifier.width(110.dp))
        Text(value, color = if (warn) MaterialTheme.colorScheme.error else TextMain, modifier = Modifier.weight(1f))
        TextButton(onClick = change) { Text("바꾸기") }
    }
}

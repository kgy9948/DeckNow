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

/**
 * 처음 실행할 때 초기 설정: 언어 → 테마 → 메뉴 → PC 연결(페어링) → 준비 완료.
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

private val Steps = listOf("환영합니다", "테마", "메뉴", "PC 연결", "준비 완료")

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
            Image(painterResource(R.drawable.ic_launcher), null, Modifier.size(44.dp).clip(RoundedCornerShape(12.dp)))
            Spacer(Modifier.width(12.dp))
            Column(Modifier.weight(1f)) {
                Text("DeckNow 초기 설정", color = TextMain, fontSize = 20.sp, fontWeight = FontWeight.Bold)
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
                    Text("PC 를 이 기기로 조작하는 DeckNow 에 오신 것을 환영합니다.", color = TextMain, fontSize = 17.sp)
                    Text("덱(스트림덱) · 리모컨 · 미니 모니터 · 볼륨 믹서 · PC 상태 · ReNow 클립을 한곳에서 씁니다. 먼저 PC 에서 DeckNow 를 실행해 두세요.",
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
                    Text("화면 모양을 고르세요. PC 의 DeckNow · ReNow 와 같은 12가지 테마입니다.", color = TextSub, fontSize = 14.sp)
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
                3 -> Column(Modifier.fillMaxSize()) {
                    if (connected) {
                        Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).background(Accent.copy(alpha = 0.15f)).padding(12.dp), verticalAlignment = Alignment.CenterVertically) {
                            Icon(Icons.Filled.CheckCircle, null, tint = Accent)
                            Spacer(Modifier.width(8.dp))
                            Text("${PcClient.host?.name ?: "PC"} 에 연결했습니다. [다음] 을 누르세요.", color = TextMain)
                        }
                        Spacer(Modifier.height(8.dp))
                    } else {
                        Text("PC 의 DeckNow 창(또는 PC 초기 설정 › 폰/태블릿 연결)에 나온 6자리 PIN 으로 연결합니다. 같은 Wi-Fi 면 자동으로 찾습니다.",
                            color = TextSub, fontSize = 14.sp, modifier = Modifier.padding(bottom = 4.dp))
                    }
                    Box(Modifier.weight(1f).fillMaxWidth()) {
                        ConnectScreen(onConnected = { connected = true; onConnected(); go(4) })
                    }
                }
                else -> Scroll {
                    Text("준비가 끝났습니다.", color = TextMain, fontSize = 18.sp, fontWeight = FontWeight.Bold)
                    Spacer(Modifier.height(12.dp))
                    SectionCard {
                        SumRow("언어", when (I18n.pref) { "ko" -> "한국어"; "en" -> "English"; else -> "자동 (기기 언어)" }) { go(0) }
                        SumRow("테마", Themes.cur.name + if (Themes.followSystem) " · 기기 모드 따라감" else "") { go(1) }
                        SumRow("메뉴", "${UiPrefs.navMode.label} · ${UiPrefs.side.label}") { go(2) }
                        SumRow("성능 프리셋", ResLimit.mode.label) { go(2) }
                        SumRow("PC", PcClient.host?.name ?: "아직 연결 안 함 — 연결 탭에서 할 수 있습니다", warn = PcClient.host == null) { go(3) }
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
                    st.step == 3 && !connected -> "연결 없이 다음"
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
private fun SumRow(label: String, value: String, warn: Boolean = false, change: () -> Unit) {
    Row(Modifier.fillMaxWidth().padding(vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(label, color = TextSub, fontSize = 13.sp, modifier = Modifier.width(110.dp))
        Text(value, color = if (warn) MaterialTheme.colorScheme.error else TextMain, modifier = Modifier.weight(1f))
        TextButton(onClick = change) { Text("바꾸기") }
    }
}

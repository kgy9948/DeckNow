package com.pclink.companion.ui

import android.content.Intent
import android.net.Uri
import androidx.compose.foundation.layout.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.PcClient
import com.pclink.companion.watch.BandBridge

private const val RELEASES = "https://github.com/kgy9948/DeckNow/releases/latest"
private const val GUIDE = "https://kgy9948.github.io/DeckNow/#wrist"

/**
 * 설정 › 워치 · 밴드: 시계 앱 받는 곳과 페어링 방법.
 * 시계 앱은 GitHub 릴리스 파일(DeckNow-Wear-<버전>.zip · DeckNow-Band/Watch-<버전>.rpk)로 배포한다.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun WristAppsCard() {
    val ctx = LocalContext.current
    fun open(url: String) { try { ctx.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } catch (_: Exception) {} }
    var openWhich by remember { mutableStateOf<String?>(null) }
    SectionCard("워치 · 밴드") {
        Text("손목에서 덱 버튼 · 미디어 · 볼륨 · 사운드보드 · 빠른 동작(리플레이 저장 · 음소거 · 잠금)을 누릅니다. 시계 앱은 GitHub 릴리스에서 받습니다.", color = TextSub, fontSize = 13.sp)
        Spacer(Modifier.height(8.dp))
        WristRow(Icons.Filled.Watch, "Wear OS 시계", "갤럭시 워치 4 이상 · 픽셀 워치 등 · DeckNow-Wear-<버전>.zip", openWhich == "wear") { openWhich = if (openWhich == "wear") null else "wear" }
        if (openWhich == "wear") Steps(listOf(
            "설치: 시계 › 설정 › 개발자 옵션 › 'ADB 디버깅' · '무선 디버깅' 켜기 → PC 에서 adb connect <시계 주소> → zip 을 풀고 adb install DeckNow-Wear-<버전>.apk",
            "페어링 (PC 직접): 시계의 DeckNow › 연결 › PC 고르기 → PC 의 DeckNow 창에 나온 6자리 PIN 입력. 시계와 PC 가 같은 Wi-Fi 여야 합니다.",
            "페어링 (폰 경유): 이 폰의 DeckNow 가 PC 에 연결되어 있으면 시계는 따로 PIN 없이 폰을 거쳐 그 PC 를 씁니다 (연결 방식 '자동' 은 PC 직접 → 안 되면 폰).",
        ))
        WristRow(Icons.Filled.Watch, "샤오미 스마트 밴드", "밴드 8 Pro · 9 · 9 Pro · 10 · DeckNow-Band-<버전>.rpk", openWhich == "band") { openWhich = if (openWhich == "band") null else "band" }
        if (openWhich == "band") Steps(listOf(
            "설치: 밴드를 Mi Fitness 나 Notify for Xiaomi 에 연결해 둡니다. Notify 는 기기 › 서드파티 앱 에서 rpk 를 올리고, Mi Fitness 는 AstroBox 같은 설치 도구로 넣습니다 (샤오미 스토어에는 없습니다).",
            "페어링: 밴드에는 PIN 이 없습니다. 이 폰의 DeckNow 를 PC 에 연결해 두면 밴드가 Mi Fitness (또는 Notify) → 이 폰 → PC 로 연결됩니다. 처음 한 번 그 앱이 기기 권한을 묻습니다.",
            "쓸 때: 이 폰의 DeckNow 앱이 켜져 있어야 합니다. 지금 이 폰: " + bandState(),
        ))
        WristRow(Icons.Filled.Watch, "샤오미 워치 (Vela)", "Xiaomi Watch S3 · S4 · S5 · Redmi Watch 5 · 6 · DeckNow-Watch-<버전>.rpk", openWhich == "watch") { openWhich = if (openWhich == "watch") null else "watch" }
        if (openWhich == "watch") Steps(listOf(
            "설치: AIoT-IDE(워치 S4) 나 AstroBox 같은 설치 도구로 rpk 를 넣습니다.",
            "페어링: 시계의 DeckNow › 연결 › PC 주소(예: 192.168.0.10) 입력 → PC 의 DeckNow 창에 나온 6자리 PIN 입력. 시계와 PC 가 같은 Wi-Fi 여야 합니다.",
        ))
        Spacer(Modifier.height(8.dp))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Button(onClick = { open(RELEASES) }) { Icon(Icons.Filled.Download, null); Spacer(Modifier.width(6.dp)); Text("릴리스에서 받기") }
            OutlinedButton(onClick = { open(GUIDE) }) { Icon(Icons.Filled.OpenInNew, null); Spacer(Modifier.width(6.dp)); Text("설치 · 페어링 안내") }
        }
    }
}

/** 설정 화면용 밴드 다리 상태 (BandBridgeImpl 의 status 문자열을 사람 말로) */
private fun bandState(): String {
    val s = BandBridge.status
    val pc = PcClient.host?.name
    return when {
        s == "not built" -> "밴드 연결 기능이 없는 빌드"
        s.startsWith("no Mi Fitness") -> "Mi Fitness 도 Notify for Xiaomi 도 없음 → 둘 중 하나에 밴드를 연결하세요"
        s.startsWith("Notify service not found") || s.startsWith("Notify bind failed") -> "Notify for Xiaomi 에 연결하지 못함 → Notify 를 최신으로 업데이트하고 이 앱을 다시 여세요"
        s == "no band connected" -> "밴드가 연결되어 있지 않음 → Mi Fitness / Notify 에서 밴드 연결을 확인하세요"
        s.startsWith("permission") || s.startsWith("asking permission") -> "밴드 권한을 기다리는 중 → Mi Fitness / Notify 의 허용 창을 확인하세요"
        pc == null -> "PC 에 연결되지 않음 → 먼저 '연결' 탭에서 PC 연결"
        s.startsWith("listening") -> "$pc 에 연결됨 · 밴드 준비 완료"
        else -> "$pc 에 연결됨 · 밴드: $s"
    }
}

@Composable
private fun WristRow(icon: ImageVector, title: String, sub: String, open: Boolean, onClick: () -> Unit) {
    Surface(onClick = onClick, color = androidx.compose.ui.graphics.Color.Transparent, modifier = Modifier.fillMaxWidth()) {
        Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(vertical = 6.dp)) {
            Icon(icon, null, tint = Accent, modifier = Modifier.size(22.dp))
            Column(Modifier.weight(1f).padding(start = 10.dp)) {
                Text(title, color = TextMain, fontWeight = FontWeight.SemiBold, fontSize = 14.sp)
                Text(sub, color = TextSub, fontSize = 12.sp)
            }
            Icon(if (open) Icons.Filled.ExpandLess else Icons.Filled.ExpandMore, if (open) "접기" else "펼치기", tint = TextSub)
        }
    }
}

@Composable
private fun Steps(lines: List<String>) {
    Column(Modifier.padding(start = 32.dp, bottom = 6.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        lines.forEach { Text("• $it", color = TextSub, fontSize = 12.sp, lineHeight = 17.sp) }
    }
}

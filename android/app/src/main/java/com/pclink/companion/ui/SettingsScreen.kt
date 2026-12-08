package com.pclink.companion.ui

import android.content.Context
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.horizontalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.NavMode
import com.pclink.companion.MenuSide
import com.pclink.companion.UiPrefs
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.launch

/** 실험적 기능 켜기/끄기 (설정 → 실험실) */
object Experiments {
    private lateinit var p: android.content.SharedPreferences
    var airMouse by mutableStateOf(false)       // 기울여서 마우스
    var shake by mutableStateOf(false)          // 흔들기 → 덱 버튼
    var flip by mutableStateOf(false)           // 뒤집기 → 덱 버튼
    var shakeButton by mutableStateOf("")       // 덱 버튼 id
    var flipButton by mutableStateOf("")
    var voice by mutableStateOf(false)          // 음성 명령 버튼
    var notifications by mutableStateOf(false)  // PC 알림 미러링
    var audio by mutableStateOf(false)          // PC 소리 태블릿으로
    fun init(ctx: Context) {
        p = ctx.getSharedPreferences("pclink", Context.MODE_PRIVATE)
        airMouse = p.getBoolean("x_air", false); shake = p.getBoolean("x_shake", false); flip = p.getBoolean("x_flip", false)
        shakeButton = p.getString("x_shakeBtn", "") ?: ""; flipButton = p.getString("x_flipBtn", "") ?: ""
        voice = p.getBoolean("x_voice", false); notifications = p.getBoolean("x_notif", false); audio = p.getBoolean("x_audio", false)
    }
    fun save() {
        p.edit().putBoolean("x_air", airMouse).putBoolean("x_shake", shake).putBoolean("x_flip", flip)
            .putString("x_shakeBtn", shakeButton).putString("x_flipBtn", flipButton)
            .putBoolean("x_voice", voice).putBoolean("x_notif", notifications).putBoolean("x_audio", audio).apply()
    }
}

@Composable
fun SettingsScreen() {
    val toast = LocalToaster.current
    val scope = rememberCoroutineScope()
    val cols = if (LocalConfiguration.current.screenWidthDp >= 900) 4 else 2
    var buttons by remember { mutableStateOf<List<Pair<String, String>>>(emptyList()) }
    LaunchedEffect(Unit) {
        try {
            val d = PcClient.getJson("/api/deck")
            val pages = d.optJSONArray("pages")
            buttons = buildList {
                for (i in 0 until (pages?.length() ?: 0)) {
                    val pg = pages!!.getJSONObject(i); val bs = pg.optJSONArray("buttons") ?: continue
                    for (j in 0 until bs.length()) { val b = bs.getJSONObject(j); if (b.optString("kind") != "empty") add(b.optString("id") to "${pg.optString("name")} · ${b.optString("label").ifEmpty { b.optString("id") }}") }
                }
            }
        } catch (_: Exception) {}
    }

    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(24.dp)) {
        PageTitle("설정", "테마 · 화면 · 메뉴 · 실험실")

        // 언어: 자동(기기 언어) · 한국어 · English — 바로 적용 (PC 의 DeckNow · ReNow 는 각 창에서 따로 고름)
        SectionCard("언어 · Language") {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                listOf("auto" to "자동 (기기 언어)", "ko" to "한국어", "en" to "English").forEach { (k, l) ->
                    FilterChip(I18n.pref == k, { I18n.set(k) }, label = { Text(l) })
                }
            }
        }
        Spacer(Modifier.height(14.dp))

        SectionCard("테마") {
            Text("ReNow 와 같은 12가지 테마입니다. DeckNow PC 호스트 창에도 같은 테마를 줄 수 있습니다.", color = TextSub, fontSize = 13.sp)
            Spacer(Modifier.height(8.dp))
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text("이 기기의 밝은/어두운 모드 따라가기 (자동)", color = TextMain)
                    Text(if (Themes.followSystem && !Themes.hasPair(Themes.base.name)) "'${Themes.base.name}' 는 짝이 없어 그대로 씁니다 · 짝: 기본·라이트·심플·리퀴드·오픈소스 의 밝은↔다크"
                        else "기본·라이트·심플·리퀴드·오픈소스 의 밝은↔다크 를 태블릿 설정(지금: ${if (Themes.systemDark) "어두움" else "밝음"})에 맞춰 바꿉니다", color = TextSub, fontSize = 12.sp)
                }
                Switch(Themes.followSystem, { Themes.changeFollowSystem(it) })
            }
            Spacer(Modifier.height(6.dp))
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text("PC 테마 따라가기", color = TextMain)
                    Text(if (PcClient.host == null) "PC 에 연결하면 켤 수 있습니다" else "PC 호스트 창의 테마(PC 가 Windows 모드를 따라가면 그것까지)를 그대로 씁니다", color = TextSub, fontSize = 12.sp)
                }
                Switch(Themes.followPc, { Themes.setFollow(it) }, enabled = PcClient.host != null)
            }
            Spacer(Modifier.height(12.dp))
            Themes.all.chunked(cols).forEach { row ->
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    row.forEach { th ->
                        ThemePreview(th, th.name == Themes.cur.name, Modifier.weight(1f)) {
                            Themes.set(th)
                            if (Themes.followPc) Themes.setFollow(false)
                            // 자동인데 지금 모드와 반대쪽을 고르면 그 모양을 원한 것이므로 자동을 끈다
                            if (Themes.followSystem && Themes.forSystem(th.name, Themes.systemDark) != th.name) { Themes.changeFollowSystem(false); toast.show("자동(기기 모드 따라가기)을 끄고 '${th.name}' 로 고정했습니다") }
                        }
                    }
                    repeat(cols - row.size) { Spacer(Modifier.weight(1f)) }
                }
                Spacer(Modifier.height(12.dp))
            }
            OutlinedButton(enabled = PcClient.host != null, onClick = {
                scope.launch {
                    try { PcClient.post("/api/theme?name=" + android.net.Uri.encode(Themes.cur.name)); toast.show("PC 호스트 창도 '${Themes.cur.name}' 테마로 바꿨습니다") }
                    catch (e: Exception) { toast.show(e.message ?: "실패", true) }
                }
            }) { Icon(Icons.Filled.Computer, null); Spacer(Modifier.width(8.dp)); Text("이 테마를 PC 창에도 적용") }
        }
        Spacer(Modifier.height(16.dp))

        ResourceSection()
        Spacer(Modifier.height(16.dp))

        SectionCard("초기 설정") {
            Text("처음 실행할 때 나온 안내(언어 · 테마 · 메뉴 · PC 연결)를 다시 엽니다. 지금 연결과 설정은 그대로 둡니다.", color = TextSub, fontSize = 13.sp)
            Spacer(Modifier.height(8.dp))
            OutlinedButton(onClick = { SetupState.open() }) { Icon(Icons.Filled.Refresh, null); Spacer(Modifier.width(8.dp)); Text("초기 설정 다시 하기") }
        }
        Spacer(Modifier.height(16.dp))

        SectionCard("화면 밝기") {
            Text("DeckNow 를 보는 동안의 화면 밝기입니다. 다른 앱에는 영향을 주지 않습니다.", color = TextSub, fontSize = 13.sp)
            Spacer(Modifier.height(10.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                BrightMode.entries.forEach { m -> FilterChip(DisplayPrefs.brightMode == m, { DisplayPrefs.brightMode = m; DisplayPrefs.save() }, label = { Text(m.label) }) }
            }
            Text(DisplayPrefs.brightMode.desc, color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 8.dp))
            if (DisplayPrefs.brightMode != BrightMode.Auto) {
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(top = 6.dp)) {
                    Icon(Icons.Filled.BrightnessLow, null, tint = TextSub)
                    Slider(DisplayPrefs.brightness, { DisplayPrefs.brightness = it }, valueRange = 0.02f..1f, onValueChangeFinished = { DisplayPrefs.save() }, modifier = Modifier.weight(1f).padding(horizontal = 10.dp))
                    Icon(Icons.Filled.BrightnessHigh, null, tint = TextSub)
                    Text("${(DisplayPrefs.brightness * 100).toInt()}%", color = TextMain, modifier = Modifier.width(52.dp).padding(start = 8.dp))
                }
            }
        }
        Spacer(Modifier.height(16.dp))

        SectionCard("화면 켜짐 · 화면 보호기") {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                ScreenMode.entries.forEach { m -> FilterChip(DisplayPrefs.screenMode == m, { DisplayPrefs.screenMode = m; DisplayPrefs.save() }, label = { Text(m.label) }) }
            }
            Text(DisplayPrefs.screenMode.desc, color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 8.dp))
            if (DisplayPrefs.screenMode == ScreenMode.Saver) {
                Spacer(Modifier.height(12.dp))
                OptionRow("보호기까지 시간") {
                    listOf(1, 2, 5, 10, 15, 30).forEach { m -> FilterChip(DisplayPrefs.saverMinutes == m, { DisplayPrefs.saverMinutes = m; DisplayPrefs.save() }, label = { Text("${m}분") }) }
                }
                Spacer(Modifier.height(12.dp))
                Text("화면 보호기", color = TextMain, fontWeight = FontWeight.Medium)
                Spacer(Modifier.height(8.dp))
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    SaverStyle.entries.forEach { st -> SaverThumb(st, DisplayPrefs.saverStyle == st, Modifier.weight(1f)) { DisplayPrefs.saverStyle = st; DisplayPrefs.save() } }
                }
                Spacer(Modifier.height(10.dp))
                OutlinedButton(onClick = { Idle.start() }) { Icon(Icons.Filled.PlayArrow, null); Spacer(Modifier.width(6.dp)); Text("미리 보기 (터치하면 돌아옴)") }
                Spacer(Modifier.height(6.dp))
                ExpRow(Icons.Filled.BrightnessLow, "보호기에서 화면 어둡게", "화면 보호기가 켜지면 밝기를 크게 낮춥니다.", DisplayPrefs.saverDim) { DisplayPrefs.saverDim = it; DisplayPrefs.save() }
                ExpRow(Icons.Filled.DesktopWindows, "미니 모니터 화면에서도 보호기", "끄면 모니터 탭을 보고 있을 때는 화면 보호기가 켜지지 않습니다.", DisplayPrefs.saverOnMonitor) { DisplayPrefs.saverOnMonitor = it; DisplayPrefs.save() }
                ExpRow(Icons.Filled.Schedule, "24시간제 시계", "끄면 오전/오후 12시간제로 표시합니다.", DisplayPrefs.clock24) { DisplayPrefs.clock24 = it; DisplayPrefs.save() }
                ExpRow(Icons.Filled.Bedtime, "밤에는 붉은 스탠바이", "22시~6시에는 스탠바이 화면을 어두운 붉은색으로 바꿔 눈부심을 줄입니다.", DisplayPrefs.standByNight) { DisplayPrefs.standByNight = it; DisplayPrefs.save() }
                OptionRow("보호기 후 화면 끄기 허용") {
                    listOf(0 to "안 함", 30 to "30분", 60 to "1시간", 120 to "2시간").forEach { (m, l) -> FilterChip(DisplayPrefs.saverOffAfter == m, { DisplayPrefs.saverOffAfter = m; DisplayPrefs.save() }, label = { Text(l) }) }
                }
                Text("보호기가 이 시간만큼 켜져 있으면 태블릿 시스템 설정의 화면 꺼짐 시간에 따라 화면이 꺼집니다.", color = TextSub, fontSize = 12.sp)
            }
            HorizontalDivider(Modifier.padding(vertical = 10.dp), color = BorderC)
            ExpRow(Icons.Filled.Shield, "번인 방지 (권장)", "화면 전체를 90초마다 1~2픽셀씩 옮기고, 화면 보호기 내용도 천천히 움직여 OLED/LCD 잔상을 막습니다.", DisplayPrefs.burnIn) { DisplayPrefs.burnIn = it; DisplayPrefs.save() }
        }
        Spacer(Modifier.height(16.dp))

        WolSection()
        Spacer(Modifier.height(16.dp))

        SectionCard("메뉴") {
            Text("메뉴 맨 위(PC 이름)를 눌러도 바로 바꿀 수 있습니다.", color = TextSub, fontSize = 13.sp)
            Spacer(Modifier.height(10.dp))
            OptionRow("표시 방식") {
                NavMode.entries.forEach { m ->
                    FilterChip(UiPrefs.navMode == m, { UiPrefs.setNav(m) }, label = { Text(m.label) }, leadingIcon = { Icon(m.icon, null, Modifier.size(18.dp)) })
                }
            }
            Spacer(Modifier.height(8.dp))
            OptionRow("나오는 위치") {
                MenuSide.entries.forEach { s -> FilterChip(UiPrefs.side == s, { UiPrefs.changeSide(s) }, label = { Text(s.label) }, leadingIcon = { Icon(s.icon, null, Modifier.size(18.dp)) }) }
            }
            Text(
                when (UiPrefs.navMode) {
                    NavMode.Pinned -> "메뉴가 항상 ${UiPrefs.side.label}에 붙어 있습니다. (휴대폰처럼 좁은 세로 화면에서 왼쪽/오른쪽은 아래 막대로 바뀝니다.)"
                    NavMode.Floating -> "떠 있는 둥근 버튼을 누르면 메뉴가 ${UiPrefs.side.label}에서 열립니다. 버튼을 꾹 누른 채 끌면 원하는 곳으로 옮길 수 있습니다."
                    NavMode.Hidden -> "메뉴를 숨깁니다. ${UiPrefs.side.label} 가장자리의 작은 손잡이를 누르거나 안쪽으로 밀면 열립니다. 손잡이 자리는 안드로이드 '뒤로' 제스처에서 빠지므로 겹치지 않습니다. 손잡이도 꾹 눌러 끌면 옮길 수 있습니다."
                }, color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 8.dp)
            )
            Text("메뉴 버튼을 꾹 누르면 그 메뉴를 옮기거나 숨길 수 있습니다." + (if (UiPrefs.hiddenTabs.isNotEmpty()) " 숨긴 메뉴: " + UiPrefs.hiddenTabs.joinToString(", ") { it.label } else ""),
                color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
            Row {
                TextButton(onClick = { UiPrefs.menuEditing = true }) { Text("메뉴 편집 (순서 · 숨기기)") }
                TextButton(onClick = { UiPrefs.fabX = 0.02f; UiPrefs.fabY = 0.86f; UiPrefs.saveFab(); UiPrefs.handle = 0.5f; UiPrefs.saveHandle() }) { Text("버튼·손잡이 위치 처음으로") }
            }
        }
        Spacer(Modifier.height(16.dp))

        SectionCard("실험실", trailing = { Text("실험적 기능", color = Warn, fontSize = 12.sp) }) {
            Text("아직 다듬는 중인 기능입니다. 기기나 PC 환경에 따라 동작하지 않을 수 있습니다.", color = TextSub, fontSize = 13.sp)
            Spacer(Modifier.height(6.dp))
            ExpRow(Icons.Filled.ScreenRotation, "기울여서 마우스 (에어 마우스)", "리모컨 화면에서 '에어 마우스'를 누르고 있는 동안 태블릿 기울기로 PC 커서를 움직입니다.", Experiments.airMouse) { Experiments.airMouse = it; Experiments.save() }
            ExpRow(Icons.Filled.Vibration, "흔들어서 실행", "태블릿을 흔들면 고른 덱 버튼을 실행합니다.", Experiments.shake) { Experiments.shake = it; Experiments.save() }
            if (Experiments.shake) ButtonPick("흔들 때 실행할 버튼", buttons, Experiments.shakeButton) { Experiments.shakeButton = it; Experiments.save() }
            ExpRow(Icons.Filled.FlipToBack, "뒤집어서 실행", "태블릿 화면을 바닥으로 뒤집어 놓으면 고른 덱 버튼을 실행합니다 (예: 음소거).", Experiments.flip) { Experiments.flip = it; Experiments.save() }
            if (Experiments.flip) ButtonPick("뒤집을 때 실행할 버튼", buttons, Experiments.flipButton) { Experiments.flipButton = it; Experiments.save() }
            ExpRow(Icons.Filled.Mic, "음성 명령", "덱 화면에 마이크 버튼이 생깁니다. 버튼 이름을 말하면 실행합니다 (예: \"스크린샷\", \"다음 곡\").", Experiments.voice) { Experiments.voice = it; Experiments.save() }
            ExpRow(Icons.Filled.Notifications, "PC 알림 미러링", "PC 의 Windows 알림을 태블릿에 띄웁니다. PC 에서 알림 기록을 읽을 수 있어야 합니다.", Experiments.notifications) { Experiments.notifications = it; Experiments.save() }
            ExpRow(Icons.Filled.VolumeUp, "PC 소리 태블릿으로", "미니 모니터·믹서 화면에서 PC 소리를 태블릿 스피커로 들을 수 있습니다 (지연 약 0.1초).", Experiments.audio) { Experiments.audio = it; Experiments.save() }
        }
        Spacer(Modifier.height(16.dp))
        SectionCard("정보") {
            // 버전은 설치된 APK 의 versionName (build.gradle.kts) 을 그대로 보여 준다 — 손으로 적지 않음
            val ctx = LocalContext.current
            val ver = remember { try { ctx.packageManager.getPackageInfo(ctx.packageName, 0).versionName } catch (_: Exception) { null } ?: "?" }
            Text("DeckNow $ver", color = TextMain)
            Text("연결된 PC: ${PcClient.host?.let { "${it.name} (${it.address})" } ?: "없음"}", color = TextSub, fontSize = 13.sp)
            // 업데이트 확인: 늘 GitHub 저장소의 최신 릴리스 (태블릿 APK 는 DeckNow 릴리스에 같이 올라감)
            val scope = rememberCoroutineScope()
            var upd by remember { mutableStateOf<com.pclink.companion.net.UpdateCheck.Release?>(null) }
            var checking by remember { mutableStateOf(false) }
            fun open(url: String) { try { ctx.startActivity(android.content.Intent(android.content.Intent.ACTION_VIEW, android.net.Uri.parse(url)).addFlags(android.content.Intent.FLAG_ACTIVITY_NEW_TASK)) } catch (_: Exception) {} }
            Spacer(Modifier.height(8.dp))
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                OutlinedButton(enabled = !checking, onClick = {
                    checking = true
                    scope.launch { upd = com.pclink.companion.net.UpdateCheck.latest(ver); checking = false }
                }) { Icon(Icons.Filled.Refresh, null); Spacer(Modifier.width(8.dp)); Text(if (checking) "확인 중…" else "업데이트 확인") }
                TextButton(onClick = { open(com.pclink.companion.net.UpdateCheck.REPO_URL + "/releases") }) { Text("GitHub") }
            }
            upd?.let { r ->
                when {
                    r.error != null -> Text(tr("업데이트를 확인하지 못했습니다") + ": " + tr(r.error), color = TextSub, fontSize = 13.sp)
                    r.newerThan(ver) -> {
                        Text(tr("새 버전이 있습니다: v") + r.versionText, color = Accent, fontWeight = FontWeight.Bold)
                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            if (r.apkUrl != null) Button(onClick = { open(r.apkUrl) }) { Icon(Icons.Filled.Download, null); Spacer(Modifier.width(8.dp)); Text("APK 받기") }
                            OutlinedButton(onClick = { open(r.url) }) { Text("변경 내역 보기") }
                        }
                        Text("PC 의 DeckNow 도 같은 버전으로 올려 주세요 (PC 앱의 '업데이트 확인').", color = TextSub, fontSize = 12.sp)
                    }
                    else -> Text(tr("최신 버전입니다") + " (v$ver · GitHub v${r.versionText})", color = TextSub, fontSize = 13.sp)
                }
            }
        }
    }
}

@Composable
private fun OptionRow(label: String, content: @Composable RowScope.() -> Unit) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Text(label, color = TextMain, modifier = Modifier.width(150.dp))
        Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(8.dp), content = content)
    }
}

@Composable
private fun ExpRow(icon: androidx.compose.ui.graphics.vector.ImageVector, title: String, desc: String, on: Boolean, set: (Boolean) -> Unit) {
    Row(Modifier.fillMaxWidth().clickable { set(!on) }.padding(vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
        Icon(icon, null, tint = if (on) Accent else TextSub)
        Spacer(Modifier.width(14.dp))
        Column(Modifier.weight(1f)) {
            Text(title, color = TextMain, fontWeight = FontWeight.Medium)
            Text(desc, color = TextSub, fontSize = 12.sp)
        }
        Switch(on, set)
    }
}

@Composable
private fun ButtonPick(title: String, buttons: List<Pair<String, String>>, cur: String, set: (String) -> Unit) {
    var open by remember { mutableStateOf(false) }
    Row(Modifier.padding(start = 38.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(title, color = TextSub, fontSize = 13.sp)
        Spacer(Modifier.width(10.dp))
        Box {
            OutlinedButton(onClick = { open = true }) { Text(buttons.firstOrNull { it.first == cur }?.second ?: "고르기", maxLines = 1) }
            DropdownMenu(open, { open = false }) {
                buttons.forEach { (id, name) -> DropdownMenuItem(text = { Text(name) }, onClick = { set(id); open = false }) }
            }
        }
    }
}

/** 테마 미리보기: 측면 메뉴 · 제목 막대 · 카드 · 강조 버튼을 그 테마 색으로 작게 그린다 */
@Composable
internal fun ThemePreview(th: AppTheme, selected: Boolean, modifier: Modifier, onClick: () -> Unit) {
    val shape = RoundedCornerShape(14.dp)
    Column(
        modifier.clip(shape).border(if (selected) 3.dp else 1.dp, if (selected) Accent else BorderC, shape).clickable(onClick = onClick).background(Surface1)
    ) {
        Row(Modifier.fillMaxWidth().height(110.dp).background(th.window)) {
            Column(Modifier.width(30.dp).fillMaxHeight().background(Brush.verticalGradient(listOf(th.sidebar, th.sidebar2))).padding(5.dp), verticalArrangement = Arrangement.spacedBy(5.dp)) {
                repeat(4) { i -> Box(Modifier.fillMaxWidth().height(9.dp).clip(RoundedCornerShape(3.dp)).background(if (i == 0) th.sidebarSel else th.sidebarText.copy(alpha = 0.25f))) }
            }
            Column(Modifier.weight(1f).padding(7.dp)) {
                val bar = when (th.chrome) {
                    Chrome.XP -> Brush.verticalGradient(listOf(Color(0xFF3D8AF7), th.titleBar, th.titleBar2))
                    Chrome.Win7 -> Brush.verticalGradient(listOf(Color(0xFFDCE9F7), th.titleBar, th.titleBar2))
                    Chrome.Ubuntu, Chrome.Mac -> Brush.verticalGradient(listOf(th.titleBar, th.titleBar2))
                    else -> Brush.verticalGradient(listOf(th.window, th.window))
                }
                Row(Modifier.fillMaxWidth().height(18.dp).clip(RoundedCornerShape(th.radius)).background(bar).padding(horizontal = 5.dp), verticalAlignment = Alignment.CenterVertically) {
                    if (th.chrome == Chrome.Mac) listOf(0xFFFF5F57, 0xFFFEBC2E, 0xFF28C840).forEach { Box(Modifier.padding(end = 3.dp).size(6.dp).background(Color(it), CircleShape)) }
                    Box(Modifier.width(40.dp).height(5.dp).background(th.titleText.copy(alpha = 0.8f), RoundedCornerShape(2.dp)))
                }
                Spacer(Modifier.height(6.dp))
                Column(Modifier.fillMaxWidth().weight(1f).clip(RoundedCornerShape(th.cardRadius / 2)).background(th.surface)
                    .border(1.dp, if (th.dark) th.surface else th.border, RoundedCornerShape(th.cardRadius / 2)).padding(6.dp)) {
                    Box(Modifier.width(54.dp).height(5.dp).background(th.text.copy(alpha = 0.75f), RoundedCornerShape(2.dp)))
                    Spacer(Modifier.height(4.dp))
                    Box(Modifier.width(80.dp).height(4.dp).background(th.subText.copy(alpha = 0.5f), RoundedCornerShape(2.dp)))
                    Spacer(Modifier.weight(1f))
                    Box(Modifier.width(42.dp).height(13.dp).clip(RoundedCornerShape(if (th.chrome == Chrome.Modern) 7.dp else th.radius)).background(th.accent))
                }
            }
        }
        Column(Modifier.padding(horizontal = 12.dp, vertical = 8.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(th.name, color = TextMain, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
                if (selected) Icon(Icons.Filled.CheckCircle, null, tint = Accent, modifier = Modifier.size(18.dp))
            }
            Text(th.description, color = TextSub, fontSize = 11.sp, maxLines = 1)
        }
    }
}

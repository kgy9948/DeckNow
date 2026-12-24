package com.pclink.companion.ui

import android.content.Context
import android.content.Intent
import android.net.Uri
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Download
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.SystemUpdate
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.UpdateCheck
import com.pclink.companion.net.VersionMatch
import kotlinx.coroutines.launch

private fun openUrl(ctx: Context, url: String) {
    try { ctx.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } catch (_: Exception) {}
}

/** GitHub 릴리스 본문(마크다운)에서 바뀐 것 이름만 몇 줄 (알림 카드용): '- **이름**: 설명' 이면 이름, 아니면 앞부분 */
private fun notesPreview(md: String, lines: Int = 5): List<String> =
    md.lines().map { it.trim() }.filter { it.startsWith("- ") }.take(lines).map { l ->
        val s = l.removePrefix("- ")
        Regex("""^\*\*(.+?)\*\*""").find(s)?.groupValues?.get(1) ?: s.replace("**", "").let { if (it.length > 60) it.take(58) + "…" else it }
    }

/** 받아서 설치 버튼 + 진행률 + 안내 (알림 카드 · 설정 › 정보 에서 같이 씀) */
@Composable
private fun InstallControls(r: UpdateCheck.Release, extra: @Composable RowScope.() -> Unit = {}) {
    val ctx = LocalContext.current
    val scope = rememberCoroutineScope()
    val busy = UpdateCheck.progress >= 0
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        if (r.apkUrl != null) Button(enabled = !busy, onClick = { scope.launch { UpdateCheck.downloadAndInstall(ctx, r) } }) {
            Icon(Icons.Filled.Download, null); Spacer(Modifier.width(8.dp))
            Text(if (busy) tr("받는 중… ") + UpdateCheck.progress + "%" else tr("받아서 설치"))
        }
        OutlinedButton(onClick = { openUrl(ctx, r.url) }) { Text("변경 내역 보기") }
        extra()
    }
    if (busy) LinearProgressIndicator(progress = { UpdateCheck.progress / 100f }, modifier = Modifier.fillMaxWidth().padding(top = 8.dp), color = Accent)
    UpdateCheck.status?.let { Text(it, color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp)) }
}

/** 앱을 켤 때 새 버전을 찾으면 화면 위에 뜨는 알림 카드 */
@Composable
fun UpdateBanner(modifier: Modifier = Modifier) {
    val r = UpdateCheck.offer ?: return
    val ctx = LocalContext.current
    val cur = remember { UpdateCheck.current(ctx) }
    val shape = RoundedCornerShape(Themes.cur.cardRadius)
    Column(modifier.padding(12.dp).widthIn(max = 560.dp).fillMaxWidth().shadow(16.dp, shape).clip(shape).themedCard(shape).padding(16.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Filled.SystemUpdate, null, tint = Accent)
            Spacer(Modifier.width(10.dp))
            Column(Modifier.weight(1f)) {
                Text(tr("새 버전이 있습니다: v") + r.versionText, color = TextMain, fontWeight = FontWeight.Bold, fontSize = 16.sp)
                Text(tr("지금 버전: v") + cur + "  ·  GitHub " + r.tag, color = TextSub, fontSize = 12.sp)
            }
            IconButton(onClick = { UpdateCheck.offer = null }) { Icon(Icons.Filled.Close, tr("닫기"), tint = TextSub) }
        }
        val notes = remember(r) { notesPreview(r.notes) }
        if (notes.isNotEmpty()) {
            Spacer(Modifier.height(6.dp))
            notes.forEach { Text("•  $it", color = TextSub, fontSize = 13.sp, maxLines = 2, overflow = TextOverflow.Ellipsis) }
        }
        Spacer(Modifier.height(10.dp))
        InstallControls(r) { TextButton(onClick = { UpdateCheck.later(r) }) { Text("나중에") } }
        Text("PC 의 TapDeck 도 같은 버전으로 올려 주세요 (PC 앱의 '업데이트 확인').", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
    }
}

/** 화면 위 안내 카드들: 새 버전 · PC 와 버전이 다름 */
@Composable
fun TopNotices(modifier: Modifier = Modifier) {
    Column(modifier, horizontalAlignment = Alignment.CenterHorizontally) {
        UpdateBanner()
        VersionBanner()
    }
}

/** PC 의 DeckNow(스트리머) 와 이 앱의 버전이 다르면: 어느 쪽을 올려야 하는지 안내 */
@Composable
fun VersionBanner(modifier: Modifier = Modifier) {
    val ctx = LocalContext.current
    val app = UpdateCheck.current(ctx)   // 설치된 버전 (개발용 dev_update_as 로 바꿔 시험 가능)
    val pc = VersionMatch.pc ?: return
    if (!VersionMatch.mismatch(app) || VersionMatch.dismissed == VersionMatch.key(app)) return
    val scope = rememberCoroutineScope()
    var checking by remember { mutableStateOf(false) }
    var msg by remember { mutableStateOf<String?>(null) }
    val shape = RoundedCornerShape(Themes.cur.cardRadius)
    Column(modifier.padding(12.dp).widthIn(max = 560.dp).fillMaxWidth().shadow(16.dp, shape).clip(shape).themedCard(shape).padding(16.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Filled.Warning, null, tint = Warn)
            Spacer(Modifier.width(10.dp))
            Column(Modifier.weight(1f)) {
                Text("PC 와 이 앱의 버전이 맞지 않습니다", color = TextMain, fontWeight = FontWeight.Bold, fontSize = 16.sp)
                Text(tr("PC 의 TapDeck: v") + pc + "  ·  " + tr("이 앱: v") + app, color = TextSub, fontSize = 12.sp)
            }
            IconButton(onClick = { VersionMatch.dismissed = VersionMatch.key(app) }) { Icon(Icons.Filled.Close, tr("닫기"), tint = TextSub) }
        }
        Spacer(Modifier.height(6.dp))
        Text("버전이 다르면 일부 기능이 동작하지 않거나 다르게 보일 수 있습니다.", color = TextSub, fontSize = 13.sp)
        if (VersionMatch.older(app) < 0) {
            Text(tr("PC 의 TapDeck 을 v") + app + tr(" 로 올려 주세요 (PC 앱 창 위쪽 '업데이트 확인' · GitHub 릴리스)."), color = TextMain, fontSize = 13.sp, modifier = Modifier.padding(top = 4.dp))
        } else {
            Text(tr("이 앱을 v") + pc + tr(" 로 올려 주세요."), color = TextMain, fontSize = 13.sp, modifier = Modifier.padding(top = 4.dp))
            Spacer(Modifier.height(8.dp))
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Button(enabled = !checking, onClick = {
                    checking = true; msg = null
                    scope.launch {
                        UpdateCheck.autoCheck(ctx, force = true)
                        checking = false
                        val r = UpdateCheck.last
                        msg = when {
                            r == null -> null
                            r.error != null -> tr("업데이트를 확인하지 못했습니다") + ": " + tr(r.error)
                            UpdateCheck.offer == null -> tr("GitHub 최신 릴리스: v") + r.versionText + " · " + tr("PC 와 같은 버전의 APK 는 GitHub 릴리스 페이지에서 받을 수 있습니다")
                            else -> null
                        }
                    }
                }) { Icon(Icons.Filled.Refresh, null); Spacer(Modifier.width(8.dp)); Text(if (checking) "확인 중…" else "업데이트 확인") }
            }
            msg?.let { Text(it, color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp)) }
        }
    }
}

/** 설정 › 정보: 버전 · 업데이트 확인 · 자동 확인 */
@Composable
fun UpdateSection() {
    val ctx = LocalContext.current
    val scope = rememberCoroutineScope()
    val ver = remember { UpdateCheck.installedVersion(ctx) }
    var checking by remember { mutableStateOf(false) }
    Spacer(Modifier.height(8.dp))
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        OutlinedButton(enabled = !checking, onClick = {
            checking = true
            scope.launch { UpdateCheck.latest(UpdateCheck.current(ctx)); checking = false }
        }) { Icon(Icons.Filled.Refresh, null); Spacer(Modifier.width(8.dp)); Text(if (checking) "확인 중…" else "업데이트 확인") }
        TextButton(onClick = { openUrl(ctx, UpdateCheck.REPO_URL + "/releases") }) { Text("GitHub") }
    }
    UpdateCheck.last?.let { r ->
        Spacer(Modifier.height(6.dp))
        val cur = UpdateCheck.current(ctx)
        when {
            r.error != null -> Text(tr("업데이트를 확인하지 못했습니다") + ": " + tr(r.error), color = TextSub, fontSize = 13.sp)
            r.newerThan(cur) -> {
                Text(tr("새 버전이 있습니다: v") + r.versionText, color = Accent, fontWeight = FontWeight.Bold)
                Spacer(Modifier.height(6.dp))
                InstallControls(r)
                Text("PC 의 TapDeck 도 같은 버전으로 올려 주세요 (PC 앱의 '업데이트 확인').", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp))
            }
            else -> Text(tr("최신 버전입니다") + " (v$ver · GitHub v${r.versionText})", color = TextSub, fontSize = 13.sp)
        }
    }
    Spacer(Modifier.height(10.dp))
    Row(verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text("시작할 때 새 버전 확인 (하루 한 번)", color = TextMain)
            Text("새 버전이 있으면 화면 위에 알려 줍니다 · '받아서 설치' 로 바로 업데이트", color = TextSub, fontSize = 12.sp)
        }
        Switch(checked = UpdateCheck.auto, onCheckedChange = { UpdateCheck.changeAuto(it) })
    }
    val cx = androidx.compose.ui.platform.LocalContext.current
    val again = androidx.compose.runtime.remember { androidx.compose.runtime.mutableStateOf(com.pclink.companion.AfterUpdate.on(cx)) }
    Row(verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text("업데이트한 뒤 다시 켜기", color = TextMain)
            Text("Android 가 바로 여는 것을 막으면 알림으로 알려 줍니다", color = TextSub, fontSize = 12.sp)
        }
        Switch(checked = again.value, onCheckedChange = { again.value = it; com.pclink.companion.AfterUpdate.setOn(cx, it) })
    }
}

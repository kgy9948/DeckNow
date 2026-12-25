package com.pclink.companion.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Shadow
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.rememberScrollState
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

@Composable
fun SectionCard(title: String? = null, modifier: Modifier = Modifier, trailing: @Composable (() -> Unit)? = null, content: @Composable ColumnScope.() -> Unit) {
    val t = Themes.cur
    val shape = RoundedCornerShape(t.cardRadius)
    Column(modifier.themedCard(shape).clip(shape)) {
        if (title != null) {
            val xp = t.chrome == Chrome.XP
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier.fillMaxWidth()
                    .then(if (xp) Modifier.background(Brush.horizontalGradient(listOf(Color.White, Color(0xFFC6D3F7)))) else Modifier)
                    .padding(start = 16.dp, end = 16.dp, top = if (xp) 8.dp else 16.dp, bottom = if (xp) 8.dp else 10.dp)
            ) {
                Text(title, fontWeight = if (xp) FontWeight.Bold else FontWeight.SemiBold, fontSize = 16.sp, color = if (xp) Color(0xFF215DC6) else TextMain, modifier = Modifier.weight(1f))
                trailing?.invoke()
            }
        }
        Column(Modifier.padding(start = 16.dp, end = 16.dp, bottom = 16.dp, top = if (title == null) 16.dp else if (t.chrome == Chrome.XP) 10.dp else 0.dp), content = content)
    }
}

@Composable
fun PageTitle(title: String, sub: String? = null, below: Boolean = false, actions: @Composable RowScope.() -> Unit = {}) {
    val t = Themes.cur
    val bar = TitleBarBrush
    // 폰: 세로(좁음)면 버튼 줄을 제목 아래로 내리고 옆으로 밀어 보게, 가로(낮음)면 제목을 작게 · 설명은 한 줄
    val small = isNarrow(); val short = isShort()
    val narrow = small || below   // 단추가 많은 화면은 넓어도 아래 줄로
    val subLines = if (short) 1 else if (narrow) 3 else Int.MAX_VALUE
    @Composable fun ActionsBelow() {
        Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(top = 6.dp), verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(6.dp), content = actions)
    }
    if (bar == null) {
        Column(Modifier.fillMaxWidth().padding(bottom = if (short) 6.dp else 12.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.weight(1f)) {
                    Text(title, fontSize = if (short || narrow) 20.sp else 24.sp, fontWeight = FontWeight.Bold, color = TextMain)
                    if (sub != null) Text(sub, fontSize = if (narrow) 12.sp else 13.sp, color = TextSub, maxLines = subLines, overflow = TextOverflow.Ellipsis)
                }
                if (!narrow) actions()
            }
            if (narrow) ActionsBelow()
        }
        return
    }
    // XP 캡션 · 7 에어로 · 우분투 헤더바 · 맥 제목 막대
    val shape = when (t.chrome) { Chrome.XP -> RoundedCornerShape(10.dp, 10.dp, 3.dp, 3.dp); else -> RoundedCornerShape(t.cardRadius) }
    val darkBar = t.chrome == Chrome.XP || t.chrome == Chrome.Ubuntu
    Column(Modifier.fillMaxWidth().padding(bottom = if (short) 8.dp else 14.dp)) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            modifier = Modifier.fillMaxWidth().clip(shape).background(bar, shape)
                .then(if (t.chrome == Chrome.Win7) Modifier.border(1.dp, Color(0xFF7A96BC), shape) else if (t.chrome == Chrome.Mac) Modifier.border(1.dp, t.border, shape) else Modifier)
                .padding(horizontal = if (narrow) 12.dp else 16.dp, vertical = if (short) 6.dp else 10.dp)
        ) {
            if (t.chrome == Chrome.Mac) {
                listOf(0xFFFF5F57, 0xFFFEBC2E, 0xFF28C840).forEach { Box(Modifier.padding(end = 8.dp).size(13.dp).background(Color(it), CircleShape)) }
                Spacer(Modifier.width(8.dp))
            }
            Column(Modifier.weight(1f)) {
                Text(title, fontSize = if (short || narrow) 19.sp else 22.sp, fontWeight = FontWeight.Bold, color = t.titleText,
                    style = if (t.chrome == Chrome.XP) LocalTextStyle.current.copy(shadow = Shadow(Color(0x88000000), Offset(1.5f, 1.5f), 2f)) else LocalTextStyle.current)
                if (sub != null) Text(sub, fontSize = if (narrow) 12.sp else 13.sp, color = if (darkBar) t.titleText.copy(alpha = 0.82f) else t.subText, maxLines = subLines, overflow = TextOverflow.Ellipsis)
            }
            if (!narrow) actions()
        }
        if (narrow) ActionsBelow()
    }
}

/** 화면 하단 짧은 알림 */
class Toaster {
    var message by mutableStateOf<String?>(null)
    var error by mutableStateOf(false)
    private var seq = 0
    fun show(msg: String, isError: Boolean = false) { message = msg; error = isError; seq++ }
    @Composable
    fun Host(modifier: Modifier = Modifier) {
        val m = message
        LaunchedEffect(m, seq) { if (m != null) { kotlinx.coroutines.delay(2600); message = null } }
        if (m != null) {
            Box(modifier.fillMaxWidth(), contentAlignment = Alignment.BottomCenter) {
                Text(
                    m, color = Color.White, fontSize = 14.sp,
                    modifier = Modifier.padding(16.dp).background(if (error) Bad else Color(0xEE2C2C36), RoundedCornerShape(12.dp)).padding(horizontal = 18.dp, vertical = 12.dp)
                )
            }
        }
    }
}

val LocalToaster = staticCompositionLocalOf { Toaster() }

fun fmtBytes(b: Double): String = when {
    b >= 1e9 -> "%.1f GB".format(b / 1e9)
    b >= 1e6 -> "%.1f MB".format(b / 1e6)
    b >= 1e3 -> "%.0f KB".format(b / 1e3)
    else -> "%.0f B".format(b)
}

fun fmtRate(bps: Double): String = when {
    bps >= 1e6 -> "%.1f MB/s".format(bps / 1e6)
    bps >= 1e3 -> "%.0f KB/s".format(bps / 1e3)
    else -> "%.0f B/s".format(bps)
}

fun parseColor(s: String?, def: Color = Surface2): Color = try {
    if (s.isNullOrBlank()) def else Color(android.graphics.Color.parseColor(s))
} catch (_: Exception) { def }

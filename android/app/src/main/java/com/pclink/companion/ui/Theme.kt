package com.pclink.companion.ui

import android.content.Context
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ButtonColors
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Shapes
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

/**
 * ReNow 와 같은 테마 12종 (PC 호스트 창도 같은 이름·색을 쓴다).
 *  기본 · 기본 다크(Windows 11) · 라이트 · 라이트 다크(Windows 10) · 올드(Windows 7 Aero) · 클래식(Windows XP Luna)
 *  심플 라이트 · 심플 다크(기본, 맨 앞) · 리퀴드(macOS) · 오픈소스(Ubuntu Yaru)
 */
enum class Chrome { Win11, Win10, Win7, XP, Mac, Ubuntu, Modern }

data class AppTheme(
    val name: String, val description: String, val chrome: Chrome, val dark: Boolean,
    val window: Color, val surface: Color, val surface2: Color, val border: Color,
    val text: Color, val subText: Color, val accent: Color, val accentText: Color, val accentHover: Color,
    val sidebar: Color, val sidebar2: Color, val sidebarText: Color, val sidebarSel: Color, val sidebarSelText: Color,
    val titleBar: Color, val titleBar2: Color, val titleText: Color,
    val input: Color, val inputBorder: Color, val hover: Color, val pressed: Color,
    val danger: Color = c(0xDC3545), val good: Color = c(0x2EA043), val warn: Color = c(0xD68C00),
    /** ReplayLite 픽셀 값 그대로 (태블릿에서는 4/3 배) */
    val radiusPx: Int, val cardRadiusPx: Int,
) {
    val radius: Dp get() = (radiusPx * 4 / 3f).dp
    val cardRadius: Dp get() = (cardRadiusPx * 4 / 3f).dp
}

private fun c(rgb: Long) = Color(0xFF000000 or rgb)

/** 켤 때 나오는 'Android 개발자 확인' 안내의 색 (설정 '안내 다시 보기'도 같이 씀) */
internal fun warnLook() = Themes.cur.let { com.pclink.companion.FreeDroidWarn.Look(it.surface.toArgb(), it.text.toArgb(), it.subText.toArgb(), it.border.toArgb(), it.accent.toArgb(), it.cardRadius.value) }

object Themes {
    val all = listOf(
        AppTheme("심플 라이트", "깔끔한 평면 · 라이트 (기본)", Chrome.Modern, false,
            c(0xF5F6FA), c(0xFFFFFF), c(0xF0F1F6), c(0xE3E5EC), c(0x15171C), c(0x6A6F7E), c(0x8A35BF), Color.White, c(0x9C4BCF),
            c(0xFFFFFF), c(0xFFFFFF), c(0x4B5060), c(0xF4EAFA), c(0x772DA6), c(0xFFFFFF), c(0xFFFFFF), c(0x15171C),
            c(0xFFFFFF), c(0xDADDE6), c(0xF0F1F6), c(0xE6E8EF), radiusPx = 8, cardRadiusPx = 12),
        AppTheme("심플 다크", "깔끔한 평면 · 다크 (기본)", Chrome.Modern, true,
            c(0x111215), c(0x1B1C21), c(0x24262D), c(0x2E3038), c(0xECECF1), c(0x9A9CAA), c(0xB87FDB), c(0x101114), c(0xC596E2),
            c(0x0C0D10), c(0x0C0D10), c(0xA9ABB8), c(0x1F2027), c(0xFFFFFF), c(0x0C0D10), c(0x0C0D10), c(0xECECF1),
            c(0x24262D), c(0x363945), c(0x2A2C34), c(0x32343D), danger = c(0xFF5D6C), good = c(0x46D17E), warn = c(0xFFC14D), radiusPx = 8, cardRadiusPx = 12),
        AppTheme("기본", "Windows 11 · Fluent", Chrome.Win11, false,
            c(0xF3F3F3), c(0xFBFBFB), c(0xF0F0F0), c(0xE3E3E3), c(0x1B1B1B), c(0x616161), c(0x005FB8), Color.White, c(0x1A6FC2),
            c(0xF3F3F3), c(0xF3F3F3), c(0x1B1B1B), c(0xEAEAEA), c(0x1B1B1B), c(0xF3F3F3), c(0xF3F3F3), c(0x1B1B1B),
            c(0xFFFFFF), c(0xD9D9D9), c(0xEDEDED), c(0xE3E3E3), radiusPx = 4, cardRadiusPx = 8),
        AppTheme("기본 다크", "Windows 11 · Fluent 다크", Chrome.Win11, true,
            c(0x202020), c(0x2B2B2B), c(0x323232), c(0x3A3A3A), c(0xFFFFFF), c(0xB8B8B8), c(0x60CDFF), Color.Black, c(0x5AB9E6),
            c(0x202020), c(0x202020), c(0xFFFFFF), c(0x2D2D2D), c(0xFFFFFF), c(0x202020), c(0x202020), c(0xFFFFFF),
            c(0x2D2D2D), c(0x454545), c(0x383838), c(0x2A2A2A), danger = c(0xFF99A4), good = c(0x6CCB5F), warn = c(0xFCE100), radiusPx = 4, cardRadiusPx = 8),
        AppTheme("라이트", "Windows 10 · 라이트", Chrome.Win10, false,
            c(0xFFFFFF), c(0xFFFFFF), c(0xF2F2F2), c(0xDADADA), c(0x000000), c(0x5D5D5D), c(0x0078D7), Color.White, c(0x1484DD),
            c(0xF2F2F2), c(0xF2F2F2), c(0x000000), c(0xDADADA), c(0x000000), c(0xFFFFFF), c(0xFFFFFF), c(0x000000),
            c(0xFFFFFF), c(0x999999), c(0xE5E5E5), c(0xCCCCCC), radiusPx = 0, cardRadiusPx = 0),
        AppTheme("라이트 다크", "Windows 10 · 다크", Chrome.Win10, true,
            c(0x191919), c(0x1F1F1F), c(0x2B2B2B), c(0x3C3C3C), c(0xFFFFFF), c(0xA6A6A6), c(0x0078D7), Color.White, c(0x1484DD),
            c(0x2B2B2B), c(0x2B2B2B), c(0xFFFFFF), c(0x464646), c(0xFFFFFF), c(0x1F1F1F), c(0x1F1F1F), c(0xFFFFFF),
            c(0x2B2B2B), c(0x6E6E6E), c(0x333333), c(0x464646), danger = c(0xFF6B78), good = c(0x4CC25A), warn = c(0xFFB900), radiusPx = 0, cardRadiusPx = 0),
        AppTheme("올드", "Windows 7 · Aero", Chrome.Win7, false,
            c(0xF0F0F0), c(0xFFFFFF), c(0xF5F5F5), c(0xD5DFE5), c(0x1E1E1E), c(0x5A6B7B), c(0x3399FF), Color.White, c(0x5CADFF),
            c(0xF2F7FD), c(0xD6E5F5), c(0x1E3287), c(0xDCEBFC), c(0x1E3287), c(0xBCD4EE), c(0x9DBCE2), c(0x000000),
            c(0xFFFFFF), c(0xABADB3), c(0xE5F3FB), c(0xCCE8FF), radiusPx = 3, cardRadiusPx = 4),
        AppTheme("클래식", "Windows XP · Luna", Chrome.XP, false,
            c(0xECE9D8), c(0xF7F6EE), c(0xFFFFFF), c(0xD0D0BF), c(0x000000), c(0x4A4A4A), c(0x316AC5), Color.White, c(0x4A82D8),
            c(0x7BA2E7), c(0x6375D6), c(0xFFFFFF), c(0xFFFFFF), c(0x215DC6), c(0x0A5BEF), c(0x0040C8), Color.White,
            c(0xFFFFFF), c(0x7F9DB9), c(0xFFF0C8), c(0xE3E0D0), radiusPx = 3, cardRadiusPx = 5),
        AppTheme("리퀴드", "macOS · Liquid Glass", Chrome.Mac, false,
            c(0xF2F2F5), c(0xFFFFFF), c(0xF5F5F7), c(0xDCDCE1), c(0x1D1D1F), c(0x6E6E73), c(0x0A84FF), Color.White, c(0x3396FF),
            c(0xE9E9EE), c(0xDEDFE6), c(0x1D1D1F), c(0xD2D3DB), c(0x1D1D1F), c(0xF7F7FA), c(0xE9E9EE), c(0x3A3A3C),
            c(0xFFFFFF), c(0xD1D1D6), c(0xECECF1), c(0xE0E0E6), good = c(0x30B85C), radiusPx = 7, cardRadiusPx = 14),
        AppTheme("리퀴드 다크", "macOS · Liquid Glass 다크", Chrome.Mac, true,
            c(0x1C1C1E), c(0x2C2C2E), c(0x3A3A3C), c(0x3D3D40), c(0xF5F5F7), c(0x98989D), c(0x0A84FF), Color.White, c(0x3396FF),
            c(0x262628), c(0x1F1F21), c(0xF5F5F7), c(0x3A3A3C), c(0xFFFFFF), c(0x323234), c(0x2A2A2C), c(0xE5E5EA),
            c(0x2C2C2E), c(0x48484A), c(0x3A3A3C), c(0x48484A), danger = c(0xFF453A), good = c(0x30D158), warn = c(0xFFD60A), radiusPx = 7, cardRadiusPx = 14),
        AppTheme("오픈소스", "Ubuntu · Yaru", Chrome.Ubuntu, false,
            c(0xFAFAFA), c(0xFFFFFF), c(0xF2F2F2), c(0xDCDCDC), c(0x3D3D3D), c(0x777777), c(0xE95420), Color.White, c(0xF0662F),
            c(0xF0F0F0), c(0xF0F0F0), c(0x3D3D3D), c(0xE95420), Color.White, c(0x2C2C2C), c(0x2C2C2C), c(0xF7F7F7),
            c(0xFFFFFF), c(0xCDCDCD), c(0xEAEAEA), c(0xDDDDDD), radiusPx = 6, cardRadiusPx = 10),
        AppTheme("오픈소스 다크", "Ubuntu · Yaru 다크", Chrome.Ubuntu, true,
            c(0x262626), c(0x303030), c(0x383838), c(0x454545), c(0xF7F7F7), c(0xABABAB), c(0xE95420), Color.White, c(0xF0662F),
            c(0x2C2C2C), c(0x2C2C2C), c(0xF7F7F7), c(0xE95420), Color.White, c(0x1F1F1F), c(0x1F1F1F), c(0xF7F7F7),
            c(0x2A2A2A), c(0x555555), c(0x3A3A3A), c(0x454545), danger = c(0xF66151), good = c(0x57E389), warn = c(0xF8E45C), radiusPx = 6, cardRadiusPx = 10),
    )
    val default get() = all.first { it.name == "심플 다크" }
    /** 예전 이름 → 지금 이름 (모던 → 심플) */
    fun canon(name: String?) = when (name) { "모던 다크" -> "심플 다크"; "모던 라이트" -> "심플 라이트"; else -> name }

    /** 밝은 ↔ 어두운 짝 (PC 호스트·ReNow 와 같음). 짝이 없는 테마는 자동이어도 그대로 */
    val pairs = listOf("기본" to "기본 다크", "라이트" to "라이트 다크", "심플 라이트" to "심플 다크", "리퀴드" to "리퀴드 다크", "오픈소스" to "오픈소스 다크")
    fun forSystem(name0: String, dark: Boolean): String = canon(name0)!!.let { name -> pairs.firstOrNull { it.first == name || it.second == name }?.let { if (dark) it.second else it.first } ?: name }
    fun hasPair(name: String) = canon(name).let { n -> pairs.any { it.first == n || it.second == n } }

    /** 고른 테마 (저장되는 값) */
    var base by mutableStateOf(default)
    /** 이 기기의 밝은/어두운 모드를 따라갈지 */
    var followSystem by mutableStateOf(false)
    /** 이 기기가 지금 어두운 모드인지 (MainActivity 가 알려 줌) */
    var systemDark by mutableStateOf(false)
    /** 지금 테마 — Compose 에서 읽으면 바뀔 때 다시 그려진다 */
    val cur: AppTheme get() = if (followSystem) get(forSystem(base.name, systemDark)) else base
    /** PC 호스트의 테마를 따라갈지 */
    var followPc by mutableStateOf(false)
    private var prefs: android.content.SharedPreferences? = null

    fun init(ctx: Context) {
        prefs = ctx.getSharedPreferences("pclink", Context.MODE_PRIVATE)
        base = get(prefs?.getString("theme", null))
        followPc = prefs?.getBoolean("themeFollowPc", false) ?: false
        followSystem = prefs?.getBoolean("themeFollowSystem", true) ?: true
        systemDark = (ctx.resources.configuration.uiMode and android.content.res.Configuration.UI_MODE_NIGHT_MASK) == android.content.res.Configuration.UI_MODE_NIGHT_YES
    }
    fun get(name: String?) = canon(name).let { n -> all.firstOrNull { it.name == n } } ?: default
    fun set(t: AppTheme) { base = t; prefs?.edit()?.putString("theme", t.name)?.apply() }
    /** PC 테마 따라가기와 기기 테마 따라가기는 둘 중 하나만 */
    fun setFollow(v: Boolean) { followPc = v; if (v && followSystem) changeFollowSystem(false); prefs?.edit()?.putBoolean("themeFollowPc", v)?.apply() }
    fun changeFollowSystem(v: Boolean) { followSystem = v; if (v && followPc) setFollow(false); prefs?.edit()?.putBoolean("themeFollowSystem", v)?.apply() }
}

private val T get() = Themes.cur

// ── 앱 전체에서 쓰는 색 (테마를 따라감) ──
val Bg: Color get() = T.window
val Surface1: Color get() = T.surface
val Surface2: Color get() = T.surface2
val Accent: Color get() = T.accent
val TextMain: Color get() = T.text
val TextSub: Color get() = T.subText
val Good: Color get() = T.good
val Warn: Color get() = T.warn
val Bad: Color get() = T.danger
val BorderC: Color get() = T.border

@Composable
fun PcTheme(content: @Composable () -> Unit) {
    val t = Themes.cur
    val tonal = lerp(t.accent, t.surface, if (t.dark) 0.72f else 0.84f)
    val scheme = if (t.dark) darkColorScheme(
        primary = t.accent, onPrimary = t.accentText, secondary = t.accentHover,
        secondaryContainer = tonal, onSecondaryContainer = t.text,
        background = t.window, onBackground = t.text, surface = t.surface, onSurface = t.text,
        surfaceVariant = t.surface2, onSurfaceVariant = t.subText, outline = t.inputBorder, outlineVariant = t.border,
        surfaceContainer = t.surface, surfaceContainerLow = t.surface, surfaceContainerHigh = t.surface2, surfaceContainerHighest = t.hover,
        error = t.danger
    ) else lightColorScheme(
        primary = t.accent, onPrimary = t.accentText, secondary = t.accentHover,
        secondaryContainer = tonal, onSecondaryContainer = t.text,
        background = t.window, onBackground = t.text, surface = t.surface, onSurface = t.text,
        surfaceVariant = t.surface2, onSurfaceVariant = t.subText, outline = t.inputBorder, outlineVariant = t.border,
        surfaceContainer = t.surface, surfaceContainerLow = t.surface, surfaceContainerHigh = t.surface2, surfaceContainerHighest = t.hover,
        error = t.danger
    )
    val r = t.radius; val cr = t.cardRadius
    val shapes = Shapes(
        extraSmall = RoundedCornerShape(r), small = RoundedCornerShape(r),
        medium = RoundedCornerShape(cr), large = RoundedCornerShape(cr), extraLarge = RoundedCornerShape(cr * 1.4f)
    )
    MaterialTheme(colorScheme = scheme, shapes = shapes, content = content)
}

// ── 테마별 장식 ──

/** 버튼 모양: 모던은 알약, 나머지는 각 OS 모서리 */
val ButtonShape: Shape get() = when (T.chrome) {
    Chrome.Modern -> CircleShape
    Chrome.Mac -> RoundedCornerShape(10.dp)
    else -> RoundedCornerShape(T.radius)
}

/** 사이드바(내비게이션 레일) 배경 */
val SidebarBrush: Brush get() = Brush.verticalGradient(listOf(T.sidebar, T.sidebar2))

/** 페이지 제목 막대 (XP 파란 캡션, 7 에어로, 우분투 어두운 헤더바, 맥 회색 막대). null = 막대 없음 */
val TitleBarBrush: Brush? get() = when (T.chrome) {
    Chrome.XP -> Brush.verticalGradient(0f to c(0x3D8AF7), 0.08f to T.titleBar, 0.5f to c(0x0356E8), 0.9f to T.titleBar2, 1f to c(0x0033AA))
    Chrome.Win7 -> Brush.verticalGradient(0f to c(0xDCE9F7), 0.45f to T.titleBar, 0.55f to c(0xA9C6E8), 1f to T.titleBar2)
    Chrome.Ubuntu -> Brush.verticalGradient(listOf(c(0x363636), T.titleBar))
    Chrome.Mac -> Brush.verticalGradient(listOf(T.titleBar, T.titleBar2))
    else -> null
}

/** 카드 배경·테두리 */
fun Modifier.themedCard(shape: Shape = RoundedCornerShape(T.cardRadius)): Modifier {
    val t = T
    val base = when (t.chrome) {
        Chrome.Mac -> if (t.dark) this.background(Brush.verticalGradient(listOf(lerp(t.surface, Color.White, 0.05f), t.surface)), shape)
                      else this.background(Brush.verticalGradient(listOf(Color.White, lerp(Color.White, t.surface2, 0.35f))), shape)
        Chrome.Win7 -> this.background(Brush.verticalGradient(listOf(Color.White, c(0xF4F7FB))), shape)
        else -> this.background(t.surface, shape)
    }
    return if (t.dark) base else base.border(1.dp, if (t.chrome == Chrome.Mac) Color.Black.copy(alpha = 0.09f) else t.border, shape)
}

/** 덱 타일 위 광택 (XP·7 은 유리 광택, 맥은 리퀴드 글라스 하이라이트) */
fun Modifier.tileGloss(shape: Shape): Modifier = when (T.chrome) {
    Chrome.XP, Chrome.Win7 -> this.drawWithContent {
        drawContent()
        drawRect(Brush.verticalGradient(0f to Color.White.copy(alpha = 0.42f), 0.49f to Color.White.copy(alpha = 0.16f), 0.5f to Color.Transparent, 1f to Color.Black.copy(alpha = 0.08f)))
    }.border(1.dp, Color.Black.copy(alpha = 0.35f), shape)
    // 리퀴드 글라스: 색은 그대로 선명하게, 위쪽 가장자리에만 얇은 반사광 (전체를 하얗게 덮으면 뭉개져 보였다)
    Chrome.Mac -> this.drawWithContent {
        drawContent()
        drawRect(Brush.verticalGradient(0f to Color.White.copy(alpha = 0.16f), 0.22f to Color.Transparent, 1f to Color.Transparent))
        val r = 1.2.dp.toPx()
        drawLine(Color.White.copy(alpha = 0.55f), Offset(size.width * 0.12f, r), Offset(size.width * 0.88f, r), r)
    }.border(1.dp, Brush.verticalGradient(listOf(Color.White.copy(alpha = 0.55f), Color.Black.copy(alpha = 0.10f))), shape)
    else -> this
}

private enum class BtnKind { Primary, Tonal, Outlined, Danger }

private data class BtnLook(val brush: Brush, val border: BorderStroke?, val fg: Color, val inner: BorderStroke? = null)

private fun gloss(a: Long, b: Long, c2: Long, d: Long) = Brush.verticalGradient(0f to c(a), 0.48f to c(b), 0.52f to c(c2), 1f to c(d))

private fun look(kind: BtnKind, pressed: Boolean, enabled: Boolean, base: Color?): BtnLook {
    val t = T
    val primary = kind == BtnKind.Primary || kind == BtnKind.Danger
    val fill = base ?: if (kind == BtnKind.Danger) t.danger else t.accent
    return when (t.chrome) {
        Chrome.Win7 -> when {
            !enabled -> BtnLook(SolidBrushOf(c(0xF4F4F4)), BorderStroke(1.dp, c(0xADB2B5)), c(0x838383))
            kind == BtnKind.Danger -> BtnLook(gloss(0xFAD2C8, 0xF0AA9B, 0xE1735F, 0xC8503C), BorderStroke(1.dp, c(0x8C281E)), Color.White)
            pressed -> BtnLook(gloss(0xE5F4FC, 0xC4E5F6, 0x98D1EF, 0x68B3DB), BorderStroke(1.dp, c(0x2C628B)), Color.Black)
            primary -> BtnLook(gloss(0xEAF6FD, 0xD9F0FC, 0xBEE6FD, 0xA7D9F5), BorderStroke(1.dp, c(0x3C7FB1)), Color.Black, BorderStroke(1.dp, c(0x48D8FB).copy(alpha = 0.55f)))
            else -> BtnLook(gloss(0xF2F2F2, 0xEBEBEB, 0xDDDDDD, 0xCFCFCF), BorderStroke(1.dp, c(0x707070)), Color.Black)
        }
        Chrome.XP -> {
            val top = if (pressed) c(0xE5E4DD) else if (kind == BtnKind.Danger) c(0xFFDCC8) else Color.White
            val bot = if (pressed) c(0xF1F0EA) else if (kind == BtnKind.Danger) c(0xE6785A) else c(0xD6D0C5)
            BtnLook(Brush.verticalGradient(0f to top, 0.8f to lerp(top, bot, 0.25f), 1f to bot),
                BorderStroke(1.dp, if (enabled) c(0x003C74) else c(0xC9C7BA)), if (enabled) Color.Black else c(0xA1A192),
                if (enabled && primary && !pressed) BorderStroke(2.dp, Brush.verticalGradient(listOf(c(0xCEE7FF), c(0x6982EE)))) else null)
        }
        Chrome.Win10 -> {
            var f = if (primary) fill else c(0xCCCCCC)
            if (pressed) f = if (primary) lerp(f, Color.Black, 0.2f) else c(0x999999)
            if (!enabled) f = c(0xCCCCCC)
            if (t.dark && !primary) f = if (!enabled) c(0x2B2B2B) else if (pressed) c(0x666666) else c(0x333333)
            BtnLook(SolidBrushOf(f), null, if (!enabled) c(0x7A7A7A) else if (primary) Color.White else if (t.dark) Color.White else Color.Black)
        }
        Chrome.Mac -> if (primary) {
            val top = if (pressed) lerp(fill, Color.Black, 0.15f) else lerp(fill, Color.White, 0.18f)
            val bot = if (pressed) lerp(fill, Color.Black, 0.25f) else fill
            BtnLook(Brush.verticalGradient(listOf(if (enabled) top else lerp(fill, Color.White, 0.5f), if (enabled) bot else lerp(fill, Color.White, 0.5f))), null, Color.White,
                BorderStroke(1.dp, Brush.verticalGradient(listOf(Color.White.copy(alpha = 0.45f), Color.Transparent))))
        } else BtnLook(Brush.verticalGradient(listOf(if (pressed) t.pressed else if (t.dark) t.surface2 else Color.White, if (pressed) t.pressed else if (t.dark) t.input else c(0xFAFAFC))), BorderStroke(1.dp, t.inputBorder), if (enabled) t.text else t.subText)
        else -> { // Win11 · Ubuntu · Modern
            val f = when {
                primary -> if (pressed) lerp(fill, Color.Black, 0.12f) else fill
                kind == BtnKind.Outlined -> if (pressed) t.pressed else Color.Transparent
                else -> if (pressed) t.pressed else when (t.chrome) { Chrome.Win11 -> if (t.dark) c(0x2D2D2D) else c(0xFBFBFB); Chrome.Ubuntu -> if (t.dark) c(0x3A3A3A) else c(0xEAEAEA); else -> lerp(t.accent, t.surface, if (t.dark) 0.72f else 0.84f) }
            }
            val border = when {
                primary -> null
                kind == BtnKind.Outlined -> BorderStroke(1.dp, if (t.dark) t.border else t.inputBorder)
                t.chrome == Chrome.Win11 -> BorderStroke(1.dp, t.inputBorder)
                else -> null
            }
            val fg = if (!enabled) t.subText else if (primary) t.accentText else if (kind == BtnKind.Outlined && t.chrome == Chrome.Modern) t.accent else t.text
            BtnLook(SolidBrushOf(if (enabled) f else lerp(if (f == Color.Transparent) t.surface2 else f, t.window, 0.5f)), border, fg)
        }
    }
}

@Suppress("FunctionName")
private fun SolidBrushOf(c: Color): Brush = androidx.compose.ui.graphics.SolidColor(c)

@Composable
private fun ThemedButton(
    kind: BtnKind, onClick: () -> Unit, modifier: Modifier, enabled: Boolean, colors: ButtonColors?,
    contentPadding: PaddingValues, content: @Composable RowScope.() -> Unit
) {
    val src = remember { MutableInteractionSource() }
    val pressed by src.collectIsPressedAsState()
    val base = colors?.containerColor?.takeIf { it != Color.Unspecified && it.alpha > 0f }
    val k = if (base != null && base == Bad) BtnKind.Danger else kind
    val l = look(k, pressed, enabled, base)
    val shape = ButtonShape
    var m = modifier.clip(shape).background(l.brush, shape)
    if (l.border != null) m = m.border(l.border, shape)
    if (l.inner != null) m = m.padding(1.dp).border(l.inner, shape)
    androidx.compose.material3.Button(
        onClick = onClick, modifier = m.defaultMinSize(minHeight = 40.dp), enabled = enabled, shape = shape,
        colors = ButtonDefaults.buttonColors(containerColor = Color.Transparent, contentColor = l.fg, disabledContainerColor = Color.Transparent, disabledContentColor = l.fg),
        elevation = null, contentPadding = contentPadding, interactionSource = src, content = content
    )
}

// 같은 패키지 선언이 material3.* 보다 우선하므로, 화면 코드의 버튼이 모두 테마 버튼이 된다
@Composable
fun Button(onClick: () -> Unit, modifier: Modifier = Modifier, enabled: Boolean = true, colors: ButtonColors? = null,
           contentPadding: PaddingValues = ButtonDefaults.ContentPadding, content: @Composable RowScope.() -> Unit) =
    ThemedButton(BtnKind.Primary, onClick, modifier, enabled, colors, contentPadding, content)

@Composable
fun FilledTonalButton(onClick: () -> Unit, modifier: Modifier = Modifier, enabled: Boolean = true, colors: ButtonColors? = null,
                      contentPadding: PaddingValues = ButtonDefaults.ContentPadding, content: @Composable RowScope.() -> Unit) =
    ThemedButton(BtnKind.Tonal, onClick, modifier, enabled, colors, contentPadding, content)

@Composable
fun OutlinedButton(onClick: () -> Unit, modifier: Modifier = Modifier, enabled: Boolean = true, colors: ButtonColors? = null,
                   contentPadding: PaddingValues = ButtonDefaults.ContentPadding, content: @Composable RowScope.() -> Unit) =
    ThemedButton(BtnKind.Outlined, onClick, modifier, enabled, colors, contentPadding, content)


package com.pclink.companion.ui

import android.content.Context
import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.systemGestureExclusion
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.input.pointer.positionChange
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import org.json.JSONObject
import kotlin.math.roundToInt

/** 덱 서랍: 다른 화면(모니터 · 리모컨 …)을 떠나지 않고 가장자리에서 덱을 꺼내 쓰고 접어 넣는다 */
object DrawerPrefs {
    private lateinit var p: android.content.SharedPreferences
    var on by mutableStateOf(true)
    /** 손잡이 높이 (0 위 ~ 1 아래) */
    var at by mutableFloatStateOf(0.62f)
    /** 마지막에 본 페이지 */
    var page by mutableStateOf("")
    var open by mutableStateOf(false)
    fun init(ctx: Context) { p = ctx.getSharedPreferences("deck", Context.MODE_PRIVATE); on = p.getBoolean("drawer", true); at = p.getFloat("drawerAt", 0.62f); page = p.getString("drawerPage", "") ?: "" }
    fun save() { p.edit().putBoolean("drawer", on).putFloat("drawerAt", at).putString("drawerPage", page).apply() }
}

@Composable
fun BoxScope.DeckDrawer(right: Boolean) {
    if (!DrawerPrefs.on) return
    val side = if (right) Alignment.CenterEnd else Alignment.CenterStart
    if (!DrawerPrefs.open) Handle(right)
    BackHandler(DrawerPrefs.open) { DrawerPrefs.open = false }
    AnimatedVisibility(DrawerPrefs.open, enter = fadeIn(), exit = fadeOut()) {
        // 바깥을 누르면 접힘. 뒤 화면을 가리지 않게 아주 옅게만
        Box(Modifier.fillMaxSize().background(androidx.compose.ui.graphics.Color.Black.copy(alpha = 0.12f)).pointerInput(Unit) { detectTapGestures { DrawerPrefs.open = false } })
    }
    AnimatedVisibility(DrawerPrefs.open, enter = slideInHorizontally { if (right) it else -it }, exit = slideOutHorizontally { if (right) it else -it }, modifier = Modifier.align(side)) { Panel() }
}

@Composable
private fun BoxScope.Handle(right: Boolean) {
    val haptic = LocalHapticFeedback.current
    var drag by remember { mutableStateOf(false) }
    BoxWithConstraints(Modifier.matchParentSize()) {
        val h = 84.dp; val travel = with(LocalDensity.current) { (maxHeight - h).toPx() }.coerceAtLeast(1f)
        Box(Modifier.align(if (right) Alignment.TopEnd else Alignment.TopStart).offset { IntOffset(0, (DrawerPrefs.at * travel).roundToInt()) }.size(22.dp, h).systemGestureExclusion()
            .pointerInput(travel, right) {
                awaitEachGesture {
                    val d = awaitFirstDown(); d.consume(); var sum = Offset.Zero; var done = false
                    val quick = withTimeoutOrNull(viewConfiguration.longPressTimeoutMillis) {
                        while (true) {
                            val c = awaitPointerEvent().changes.firstOrNull { it.id == d.id } ?: break
                            if (!c.pressed) break
                            sum += c.positionChange(); c.consume()
                            if (!done && (if (right) -sum.x else sum.x) > viewConfiguration.touchSlop) { done = true; DrawerPrefs.open = true }
                        }
                        if (!done && sum.getDistance() < viewConfiguration.touchSlop) DrawerPrefs.open = true
                        true
                    }
                    if (quick == null && !done) {
                        drag = true; haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                        while (true) { val c = awaitPointerEvent().changes.firstOrNull { it.id == d.id } ?: break; if (!c.pressed) break; DrawerPrefs.at = (DrawerPrefs.at + c.positionChange().y / travel).coerceIn(0f, 1f); c.consume() }
                        drag = false; DrawerPrefs.save()
                    }
                }
            }, contentAlignment = if (right) Alignment.CenterEnd else Alignment.CenterStart) {
            Box(Modifier.size(if (drag) 18.dp else 14.dp, 56.dp).clip(if (right) RoundedCornerShape(topStart = 9.dp, bottomStart = 9.dp) else RoundedCornerShape(topEnd = 9.dp, bottomEnd = 9.dp)).background(Accent.copy(alpha = if (drag) 0.95f else 0.55f)), contentAlignment = Alignment.Center) {
                Icon(Icons.Filled.GridView, tr("덱 서랍 꺼내기"), tint = androidx.compose.ui.graphics.Color.White, modifier = Modifier.size(11.dp))
            }
        }
    }
}

@Composable
private fun Panel() {
    val scope = rememberCoroutineScope(); val toast = LocalToaster.current; val haptic = LocalHapticFeedback.current
    var deck by remember { mutableStateOf<JSONObject?>(null) }
    var rev by remember { mutableIntStateOf(0) }
    var running by remember { mutableStateOf<String?>(null) }
    var err by remember { mutableStateOf<String?>(null) }
    val vals = remember { mutableStateMapOf<String, Int>() }; val angles = remember { mutableStateMapOf<String, Float>() }
    LaunchedEffect(Unit) { try { deck = DeckSource.load() } catch (e: Exception) { err = e.message } }
    val d = deck; val pages = d?.optJSONArray("pages")?.objects() ?: emptyList(); val seen = pages.filter { !it.optBoolean("hidden") }
    val cur = pages.firstOrNull { it.optString("id") == DrawerPrefs.page } ?: seen.firstOrNull() ?: pages.firstOrNull()
    fun go(id: String?) { DrawerPrefs.page = id?.takeIf { x -> pages.any { it.optString("id") == x } } ?: seen.firstOrNull()?.optString("id") ?: ""; DrawerPrefs.save() }
    LaunchedEffect(cur?.optString("id"), rev) {
        while (true) { cur?.optJSONArray("buttons")?.objects()?.filter { it.kind() == "slider" }?.forEach { b -> try { DeckSource.sliderValue(b)?.let { vals[b.optString("id")] = it } } catch (_: Exception) {} }; delay(ResLimit.poll(4000)) }
    }
    val slides = remember { Channel<Pair<JSONObject, Int>>(Channel.CONFLATED) }; val steps = remember { Channel<Pair<JSONObject, String>>(8, BufferOverflow.DROP_OLDEST) }
    LaunchedEffect(Unit) { for ((b, v) in slides) { try { DeckSource.run(b, "set", v) } catch (e: Exception) { toast.show(e.message ?: "실패", true) }; delay(60) } }
    LaunchedEffect(Unit) { for ((b, p) in steps) try { DeckSource.run(b, p) } catch (e: Exception) { toast.show(e.message ?: "실패", true) } }
    fun run(b: JSONObject, a: JSONObject?, part: String?, at: Offset? = null) {
        if (a?.optString("type") == "page") { go(a.str("page")); return }
        setupHint(b)?.let { toast.show(it, true); return }
        running = b.optString("id"); haptic.performHapticFeedback(HapticFeedbackType.LongPress)
        scope.launch {
            try {
                val r = DeckSource.run(b, part, at = at); DeckLive.rev()
                if (r.has("state") && !r.isNull("state")) { b.put("state", r.optBoolean("state")); rev++; if (DeckSource.isLocal) d?.let { DeckSource.saveDeck(it) } }
                toast.show(r.optString("message", "실행"))
            } catch (e: Exception) { toast.show(e.message ?: "실패", true) } finally { running = null }
        }
    }
    BoxWithConstraints {
        val w = minOf(340.dp, maxWidth * 0.82f)
        Column(Modifier.padding(8.dp).width(w).heightIn(max = maxHeight).clip(RoundedCornerShape(18.dp)).background(Surface1.copy(alpha = 0.97f)).border(1.dp, BorderC, RoundedCornerShape(18.dp)).pointerInput(Unit) { detectTapGestures { } }.padding(12.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Row(Modifier.weight(1f).horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    (if (cur != null && cur !in seen) seen + cur else seen).forEach { p -> FilterChip(p === cur, { go(p.optString("id")) }, label = { androidx.compose.material3.Text(p.optString("name"), fontSize = 12.sp, maxLines = 1) }) }
                }
                IconButton(onClick = { DrawerPrefs.open = false }) { Icon(Icons.Filled.Close, tr("접기")) }
            }
            if (d == null || cur == null) Text(err ?: "불러오는 중…", color = TextSub, modifier = Modifier.padding(12.dp))
            else {
                val n = cur.optJSONArray("buttons")?.length() ?: 0; val cols = 3
                val small = remember(d, rev) { JSONObject().put("columns", cols).put("gap", 8).put("radius", minOf(d.optInt("radius", 18), 16)).put("labelSize", 11).put("tapMs", d.optInt("tapMs", 300)).put("longMs", d.optInt("longMs", 500)).put("dialDeg", d.optInt("dialDeg", 24)) }
                val cell = (w - 24.dp - 16.dp) / cols; val rows = ((n + cols - 1) / cols).coerceAtLeast(1)
                key(rev, cur.optString("id")) {
                    DeckGrid(small, cur, false, running, Modifier.weight(1f, fill = false).height(cell * rows + 8.dp * (rows - 1)).fillMaxWidth(), vals, angles,
                        onSlide = { b, f -> val v = (f * 100).roundToInt(); if (setupHint(b) == null && vals[b.optString("id")] != v) { vals[b.optString("id")] = v; slides.trySend(b to v) } },
                        onTap = { b, at, taps ->
                            when (b.kind()) {
                                "folder" -> go(b.str("page")); "empty", "slider" -> {}
                                "dial" -> (if (at.x < 0.34f) "left" else if (at.x > 0.66f) "right" else "press").let { p -> if (b.has(p)) run(b, b.optJSONObject(p), p) }
                                else -> if (taps >= 3 && b.has("tripleAction")) run(b, b.optJSONObject("tripleAction"), "triple") else if (taps >= 2 && b.has("doubleAction")) run(b, b.optJSONObject("doubleAction"), "double")
                                    else run(b, b.optJSONObject("action"), null, if (b.has("piece")) DeckLive.inPiece(b.optString("id"), at) else null)
                            }
                        },
                        onLong = { b -> if (b.has("longAction")) run(b, b.optJSONObject("longAction"), "long") }, onDeep = { b -> run(b, b.optJSONObject("deepAction"), "deep") },
                        onDialStep = { b, dir -> val p = if (dir < 0) "left" else "right"; if (b.has(p)) { angles[b.optString("id")] = (angles[b.optString("id")] ?: 0f) + dir * 24; steps.trySend(b to p) } })
                }
            }
        }
    }
}

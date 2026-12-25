package com.pclink.companion.ui

import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.detectDragGesturesAfterLongPress
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.input.pointer.positionChange
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.zIndex
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject
import kotlin.math.abs
import kotlin.math.atan2
import kotlin.math.cos
import kotlin.math.sin
import kotlin.math.roundToInt
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.gestures.waitForUpOrCancellation
import androidx.compose.ui.graphics.drawscope.Stroke
import kotlin.math.ceil
import kotlin.math.floor

/**
 * 스트림 덱. 덱 파일(JSON)은 PC 에 있고 태블릿·PC 편집기 둘 다 고친다.
 *  - 버튼 종류: 버튼 · 켜기/끄기(상태 저장) · 다이얼(왼쪽/오른쪽/가운데, 좌우로 끌면 연속) · 폴더(다른 페이지 열기) · 빈 칸
 *  - 길게 누르기 동작, 내 그림 아이콘, 글자 색/크기, 열·행·간격·모서리·배경
 *  - 앞 창 프로그램에 따라 페이지 자동 전환, PC 에서 바꾸면 3초 안에 반영
 */
@Composable
fun DeckScreen() {
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    val haptic = LocalHapticFeedback.current
    val ctx = LocalContext.current
    var deck by remember { mutableStateOf<JSONObject?>(null) }
    var version by remember { mutableIntStateOf(0) }
    var pageId by remember { mutableStateOf<String?>(null) }
    val backStack = remember { mutableStateListOf<String>() }
    var editMode by remember { mutableStateOf(false) }
    var editing by remember { mutableStateOf<Pair<Int, JSONObject>?>(null) }
    var showDeckSettings by remember { mutableStateOf(false) }
    var showPageSettings by remember { mutableStateOf(false) }
    var running by remember { mutableStateOf<String?>(null) }
    var hit by remember { mutableStateOf<DeckRules.Hit?>(null) }   // 지금 맞는 상황 규칙
    var pinned by remember { mutableStateOf(false) }
    var showHistory by remember { mutableStateOf(false) }
    var showRules by remember { mutableStateOf(false) }
    var showPresets by remember { mutableStateOf(false) }
    val sliderVals = remember { mutableStateMapOf<String, Int>() }
    val sliderTouched = remember { mutableStateMapOf<String, Long>() }
    val dialAngles = remember { mutableStateMapOf<String, Float>() }

    suspend fun load() {
        try {
            deck = DeckSource.load()
            version++
            if (DeckSource.fellBack) { DeckSource.fellBack = false; toast.show("고른 프리셋이 PC 에서 지워져 PC 공용 덱을 씁니다", true) }
        } catch (e: Exception) { toast.show("덱을 불러오지 못했습니다: ${e.message}", true) }
    }
    fun save() { deck?.let { DeckSource.queue(it) } }
    // 다른 곳에서 고친 것과 합쳐졌으면 합친 덱을 다시 읽음 · PC 가 받지 않았으면 까닭을 보임
    val merged0 = remember { DeckSaver.merged }
    LaunchedEffect(DeckSaver.merged) { if (DeckSaver.merged > merged0) { load(); toast.show("PC 나 다른 기기에서 고친 것과 합쳤습니다") } }
    LaunchedEffect(DeckSaver.refused) { DeckSaver.refused?.let { DeckSaver.refused = null; toast.show("저장 실패: $it", true) } }
    fun changed() { version++; save() }

    // 프리셋(PC 공용 · 기기 전용 · 고른 프리셋 · 이 태블릿)을 바꾸면 다시 읽기
    LaunchedEffect(DeckSource.mode, DeckSource.profile) {
        val first = deck == null
        pageId = null; backStack.clear(); load()
        // 예시 프리셋처럼 "preferBig": true 인 덱으로 바꾸면 크게 보기로 (앱을 처음 열 때는 그대로 둔다)
        if (!first && deck?.optBoolean("preferBig") == true && !DeckSource.expanded) { DeckSource.expanded = true; DeckSource.save() }
    }
    // PC 편집기에서 바꾸면 새로 읽기 (편집 중에는 안 함)
    LaunchedEffect(Unit) {
        while (true) {
            delay(ResLimit.poll(3000))
            if (editMode || editing != null || showDeckSettings || showPageSettings || showHistory || showRules || DeckSource.isLocal || DeckSaver.busy) continue
            try { val r = DeckSource.rev(); if (r != DeckSource.known && !DeckSaver.busy && !editMode && editing == null) load() } catch (_: Exception) {}
        }
    }

    val v = version   // JSON 변경 → 다시 그리기
    val d = deck
    val pages = d?.optJSONArray("pages")?.objects() ?: emptyList()
    val cur = pages.firstOrNull { it.optString("id") == pageId } ?: pages.firstOrNull { !it.optBoolean("hidden") } ?: pages.firstOrNull()

    // 상황(앞 창 · 시간 · 기기)에 맞는 페이지로. 맞는 규칙이 바뀔 때만 옮기므로 직접 고른 페이지는 그때까지 그대로
    val autoSwitch = DeckRules.uses(d)
    LaunchedEffect(autoSwitch, editMode) {
        if (!autoSwitch) { hit = null; return@LaunchedEffect }
        if (editMode) return@LaunchedEffect
        var exe = ""
        while (true) {
            try { exe = PcClient.getJson("/api/foreground").optString("exe") } catch (_: Exception) {}
            val h = deck?.let { DeckRules.pick(it, exe, java.util.Calendar.getInstance(), DeckSource.deviceName) }
            if (h?.key != hit?.key && h != null && !pinned) { pageId = h.page; backStack.clear() }
            // 예전 '앞 창에 따라 전환' 은 다른 창으로 가도 그 페이지에 머문다. 규칙이 끝나면 까닭 표시만 지운다
            if (h != hit) hit = h
            delay(ResLimit.poll(1500))
        }
    }

    fun navigate(target: String?) {
        if (target.isNullOrEmpty()) { if (backStack.isNotEmpty()) pageId = backStack.removeAt(backStack.size - 1); return }
        if (pages.none { it.optString("id") == target }) { toast.show("페이지가 없습니다", true); return }
        cur?.let { backStack.add(it.optString("id")) }
        pageId = target
    }

    // 설정이 빠진 버튼을 쓰면 안내 (끌거나 돌리는 동안 여러 번 뜨지 않게 2초에 한 번)
    var lastHint by remember { mutableStateOf(0L) }
    fun hint(msg: String) {
        val now = System.currentTimeMillis()
        if (now - lastHint > 2000) { lastHint = now; toast.show(msg, true) }
    }
    fun needSetup(b: JSONObject): Boolean { val h = setupHint(b) ?: return false; hint("$h (편집 → 이 버튼)"); return true }
    fun partMissing(b: JSONObject, part: String): Boolean {
        if (b.kind() == "slider" && b.optJSONObject("slider")?.optString("target") != "steps") return false
        if (b.optJSONObject(part)?.optString("type").isNullOrEmpty().not()) return false
        hint(if (part == "left") "왼쪽으로 돌릴 때 동작이 없습니다. 편집에서 '왼쪽' 동작을 먼저 설정하세요"
             else "오른쪽으로 돌릴 때 동작이 없습니다. 편집에서 '오른쪽' 동작을 먼저 설정하세요")
        return true
    }

    fun runPart(b: JSONObject, part: String?, quiet: Boolean = false, at: Offset? = null) {
        val id = b.optString("id")
        running = id
        if (!quiet) haptic.performHapticFeedback(HapticFeedbackType.LongPress)
        scope.launch {
            try {
                val r = DeckSource.run(b, part, at = at)
                DeckLive.rev()
                if (r.has("state") && !r.isNull("state")) {
                    b.put("state", r.optBoolean("state")); version++
                    if (DeckSource.isLocal) save()
                    // 내 토글 때문에 오른 rev면 다시 읽지 않음 (다시 읽으면 누르던 제스처가 끊김)
                    if (r.optInt("revFrom", -1) == DeckSource.known) DeckSource.known = r.optInt("rev", DeckSource.known)
                }
                if (!quiet) { toast.show(r.optString("message", "실행")); LabSpeech.say(ctx, r.optString("message")) }
            } catch (e: Exception) { toast.show(e.message ?: "실패", true) }
            finally { if (running == id) running = null }
        }
    }
    // 다이얼을 빠르게 돌리면 요청이 쌓이지 않게 순서대로, 넘치면 오래된 것 버림
    val dialQueue = remember { Channel<Pair<JSONObject, String>>(8, BufferOverflow.DROP_OLDEST) }
    LaunchedEffect(Unit) {
        for ((b, part) in dialQueue) {
            try { DeckSource.run(b, part) } catch (e: Exception) { toast.show(e.message ?: "실패", true) }
        }
    }
    // 슬라이더: 끄는 동안 마지막 값만 보냄
    val sliderQueue = remember { Channel<Pair<JSONObject, Int>>(Channel.CONFLATED) }
    LaunchedEffect(Unit) {
        for ((b, v) in sliderQueue) {
            try { DeckSource.run(b, "set", v) } catch (e: Exception) { toast.show(e.message ?: "실패", true) }
            delay(60)
        }
    }

    fun runAction(b: JSONObject, a: JSONObject?, part: String?, at: Offset? = null) {
        if (a?.optString("type") == "page") navigate(a.str("page")) else runPart(b, part, at = at)
    }
    fun undo(redo: Boolean) = scope.launch {
        try {
            if (DeckSaver.busy) { toast.show("아직 PC 에 저장하는 중입니다. 잠시 뒤 다시 누르세요", true); return@launch }
            val t = DeckSource.undo(redo)
            if (t == null) toast.show(if (redo) "다시 할 것이 없습니다" else "되돌릴 것이 없습니다")
            else { load(); toast.show(tr(if (redo) "다시 함" else "되돌림") + if (t.isNotEmpty()) ": " + tr(t) else "") }
        } catch (e: Exception) { toast.show(e.message ?: "실패", true) }
    }

    // 내보내기 / 가져오기 (파일)
    val exportLauncher = rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/json")) { uri ->
        val dd = deck ?: return@rememberLauncherForActivityResult
        if (uri != null) scope.launch {
            try { withContext(Dispatchers.IO) { ctx.contentResolver.openOutputStream(uri)?.use { it.write(dd.toString(2).toByteArray()) } }; toast.show("덱을 내보냈습니다") }
            catch (e: Exception) { toast.show("내보내기 실패: ${e.message}", true) }
        }
    }
    val importLauncher = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri != null) scope.launch {
            try {
                val text = withContext(Dispatchers.IO) { ctx.contentResolver.openInputStream(uri)?.use { it.readBytes().toString(Charsets.UTF_8) } } ?: error("파일을 읽지 못했습니다")
                val n = JSONObject(text.trimStart('﻿'))
                if ((n.optJSONArray("pages")?.length() ?: 0) == 0) error("덱 파일이 아닙니다 (pages 없음)")
                deck = n; pageId = null; backStack.clear(); changed(); toast.show("덱을 가져왔습니다")
            } catch (e: Exception) { toast.show("가져오기 실패: ${e.message}", true) }
        }
    }

    val big = DeckSource.expanded && !editMode
    // 슬라이더가 PC 의 지금 값(볼륨 등)을 보여 주도록 3초마다 (막 움직인 것은 잠깐 건너뜀)
    LaunchedEffect(cur?.optString("id"), v, editMode) {
        if (editMode) return@LaunchedEffect
        while (true) {
            cur?.optJSONArray("buttons")?.objects()?.filter { it.kind() == "slider" }?.forEach { b ->
                val id = b.optString("id")
                if (System.currentTimeMillis() - (sliderTouched[id] ?: 0L) > 2500)
                    try { DeckSource.sliderValue(b)?.let { sliderVals[id] = it } } catch (_: Exception) {}
            }
            delay(ResLimit.poll(3000))
        }
    }
    @Composable fun EditToggle() =
        Button(onClick = { editMode = !editMode }) {   // 고칠 때마다 이미 저장했다
            Icon(if (editMode) Icons.Filled.Check else Icons.Filled.Edit, null); Spacer(Modifier.width(6.dp)); Text(if (editMode) "완료" else "편집")
        }
    val below = editMode && androidx.compose.ui.platform.LocalConfiguration.current.screenWidthDp < 1100
    val doneFirst = below || (editMode && isNarrow())   // 옆으로 미는 줄에서는 '완료' 가 늘 보이게 맨 앞에
  Box(Modifier.fillMaxSize()) {
    Column(Modifier.fillMaxSize().background(parseColor(d?.str("background"), Bg)).then(if (big) Modifier.padding(start = 10.dp, end = 10.dp, top = 10.dp, bottom = 56.dp) else Modifier.padding(24.dp))) {
        if (!big) PageTitle("스트림 덱", if (editMode) "버튼을 눌러 편집 · 길게 눌러 끌면 순서 바꾸기" else if (autoSwitch) "누르면 PC에서 바로 실행 · 상황에 따라 페이지 자동 전환" else "누르면 PC에서 바로 실행됩니다.",
            below = below) {
            if (doneFirst) EditToggle()
            if (editMode) {
                IconButton(onClick = { undo(false) }) { Icon(Icons.Filled.Undo, tr("되돌리기")) }
                IconButton(onClick = { undo(true) }) { Icon(Icons.Filled.Redo, tr("다시 하기")) }
                IconButton(onClick = { showHistory = true }, enabled = d != null) { Icon(Icons.Filled.History, tr("편집 기록 · 비교")) }
                OutlinedButton(onClick = { showRules = true }, enabled = d != null) { Icon(Icons.Filled.AutoAwesome, null); Spacer(Modifier.width(6.dp)); Text("상황 덱") }
                Spacer(Modifier.width(8.dp))
                OutlinedButton(onClick = { showDeckSettings = true }) { Icon(Icons.Filled.Tune, null); Spacer(Modifier.width(6.dp)); Text("덱 설정") }
                Spacer(Modifier.width(8.dp))
                OutlinedButton(onClick = { showPageSettings = true }, enabled = cur != null) { Icon(Icons.Filled.Description, null); Spacer(Modifier.width(6.dp)); Text("페이지") }
                Spacer(Modifier.width(8.dp))
                OutlinedButton(onClick = {
                    val arr = d?.optJSONArray("pages") ?: return@OutlinedButton
                    val np = JSONObject().put("id", newId("p")).put("name", "페이지 ${arr.length() + 1}").put("buttons", JSONArray())
                    arr.put(np); pageId = np.optString("id"); changed()
                }) { Icon(Icons.Filled.Add, null); Spacer(Modifier.width(6.dp)); Text("페이지 추가") }
                Spacer(Modifier.width(8.dp))
            }
            if (!editMode) {
                OutlinedButton(onClick = { showPresets = true }) { Icon(Icons.Filled.Devices, null); Spacer(Modifier.width(6.dp)); Text(DeckSource.label, maxLines = 1) }
                Spacer(Modifier.width(8.dp))
                OutlinedButton(onClick = { DeckSource.expanded = true; DeckSource.save() }) { Icon(Icons.Filled.OpenInFull, null); Spacer(Modifier.width(6.dp)); Text("크게 보기") }
                Spacer(Modifier.width(8.dp))
            }
            if (!doneFirst) EditToggle()
        }
        if (DeckSaver.waiting) Row(Modifier.padding(bottom = 10.dp).background(Warn.copy(alpha = 0.18f), RoundedCornerShape(10.dp)).padding(horizontal = 12.dp, vertical = 7.dp), verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Filled.CloudOff, null, tint = Warn, modifier = Modifier.size(18.dp)); Spacer(Modifier.width(8.dp))
            Text("고친 덱을 아직 PC 에 저장하지 못했습니다. 연결되면 저장합니다", fontSize = 13.sp, color = TextMain)
        }
        if (d == null || cur == null) { Text("불러오는 중…", color = TextSub); return@Column }

        // 페이지 탭 (숨김 페이지에서는 '뒤로')
        if (cur.optBoolean("hidden") && !editMode) {
            Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(bottom = 12.dp)) {
                FilledTonalButton(onClick = { navigate(null).also { if (backStack.isEmpty() && cur.optBoolean("hidden")) pageId = null } }) {
                    Icon(Icons.Filled.ArrowBackIosNew, null, Modifier.size(16.dp)); Spacer(Modifier.width(6.dp)); Text("뒤로")
                }
                Spacer(Modifier.width(14.dp))
                Icon(Icons.Filled.FolderOpen, null, tint = TextSub); Spacer(Modifier.width(6.dp))
                Text(cur.optString("name"), fontSize = 18.sp, fontWeight = FontWeight.SemiBold)
            }
        } else if (!big) {
            val tabs = if (editMode) pages else pages.filter { !it.optBoolean("hidden") }
            val sel = tabs.indexOfFirst { it === cur }.coerceAtLeast(0)
            ScrollableTabRow(selectedTabIndex = sel, containerColor = Color.Transparent, edgePadding = 0.dp, modifier = Modifier.padding(bottom = 12.dp),
                // 페이지를 넣은 바로 그 순간에는 새 탭의 자리가 아직 없다 (기본 밑줄은 여기서 앱을 튕기게 함)
                indicator = { at -> at.getOrNull(sel)?.let { with(TabRowDefaults) { TabRowDefaults.SecondaryIndicator(Modifier.tabIndicatorOffset(it)) } } }) {
                tabs.forEach { p ->
                    Tab(selected = p === cur, onClick = { pageId = p.optString("id"); backStack.clear() }, text = {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            if (p.optBoolean("hidden")) { Icon(Icons.Filled.FolderOpen, null, Modifier.size(16.dp)); Spacer(Modifier.width(4.dp)) }
                            if ((p.optJSONArray("apps")?.length() ?: 0) > 0) { Icon(Icons.Filled.AutoAwesome, null, Modifier.size(14.dp)); Spacer(Modifier.width(4.dp)) }
                            Text(p.optString("name"))
                        }
                    })
                }
            }
        }

        hit?.takeIf { !big && !editMode && (pinned || (it.page == cur.optString("id") && it.why != listOf("늘"))) }?.let { h -> RuleChip(h, cur.optString("name"), pinned, { pinned = it; if (!it) { pageId = h.page; backStack.clear() } }, Modifier.padding(bottom = 10.dp)) }

        key(v, cur.optString("id")) {
            DeckGrid(
                deck = d, page = cur, editMode = editMode, running = running, modifier = Modifier.weight(1f).fillMaxWidth(),
                sliderVals = sliderVals, dialAngles = dialAngles,
                onSlide = { b, f ->
                    if (needSetup(b)) return@DeckGrid
                    val id = b.optString("id"); val nv = (f * 100).roundToInt()
                    sliderTouched[id] = System.currentTimeMillis()
                    if (sliderVals[id] != nv) { sliderVals[id] = nv; sliderQueue.trySend(b to nv) }
                },
                onTap = { b, at, taps ->
                    val fx = at.x
                    if (b.kind() != "folder" && needSetup(b)) return@DeckGrid
                    when (b.kind()) {
                        "folder" -> navigate(b.str("page"))
                        "dial" -> when {
                            fx < 0.34f -> if (partMissing(b, "left")) Unit else runPart(b, "left")
                            fx > 0.66f -> if (partMissing(b, "right")) Unit else runPart(b, "right")
                            b.has("press") -> runAction(b, b.optJSONObject("press"), "press")
                            else -> hint("가운데 누르기 동작이 없습니다. 편집에서 '누르기' 동작을 먼저 설정하세요")
                        }
                        "empty", "slider" -> {}
                        else -> when {
                            taps >= 3 && b.has("tripleAction") -> runAction(b, b.optJSONObject("tripleAction"), "triple")
                            taps >= 2 && b.has("doubleAction") -> runAction(b, b.optJSONObject("doubleAction"), "double")
                            else -> runAction(b, b.optJSONObject("action"), null, if (b.has("piece")) DeckLive.inPiece(b.optString("id"), at) else null)
                        }
                    }
                },
                onLong = { b ->
                    if (b.has("longAction")) runAction(b, b.optJSONObject("longAction"), "long")
                    else toast.show("길게 누르기 동작이 없습니다 (편집에서 설정)")
                },
                onDeep = { b -> runAction(b, b.optJSONObject("deepAction"), "deep") },
                onDialStep = { b, dir ->
                    if (needSetup(b) || partMissing(b, if (dir < 0) "left" else "right")) return@DeckGrid
                    haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                    if (b.kind() == "dial") { val id = b.optString("id"); dialAngles[id] = (dialAngles[id] ?: 0f) + dir * d.optInt("dialDeg", 24) }
                    dialQueue.trySend(b to if (dir < 0) "left" else "right")
                },
                onEdit = { i -> val bs = cur.optJSONArray("buttons") ?: JSONArray(); editing = i to JSONObject(bs.getJSONObject(i).toString()) },
                onAdd = { kind ->
                    if (kind == "empty") { (cur.optJSONArray("buttons") ?: JSONArray().also { cur.put("buttons", it) }).put(JSONObject().put("id", newId()).put("kind", "empty").put("label", "")); changed() }
                    else editing = -1 to JSONObject().put("id", newId()).put("label", "새 버튼").put("icon", "bolt").put("color", "#6E56CF").put("action", JSONObject().put("type", "hotkey").put("keys", "ctrl+c"))
                },
                onMove = { from, to ->
                    val bs = cur.optJSONArray("buttons") ?: return@DeckGrid
                    if (from == to || from !in 0 until bs.length()) return@DeckGrid
                    val list = bs.objects().toMutableList(); val x = list.removeAt(from); list.add(to.coerceIn(0, list.size), x)
                    cur.put("buttons", JSONArray(list)); changed()
                }
            )
        }
    }
    // 크게 보기: 제목·탭 대신 아래에 작은 막대 (메뉴 버튼은 그대로)
    if (big && cur != null) {
        val tabs = pages.filter { !it.optBoolean("hidden") }
        val i = tabs.indexOfFirst { it === cur }
        Row(
            Modifier.align(Alignment.BottomCenter).padding(bottom = 6.dp).clip(RoundedCornerShape(50)).background(Surface1.copy(alpha = 0.85f)).padding(horizontal = 4.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            IconButton(onClick = { if (tabs.isNotEmpty()) { pageId = tabs[(if (i < 0) 0 else i - 1 + tabs.size) % tabs.size].optString("id"); backStack.clear() } }) { Icon(Icons.Filled.ChevronLeft, "이전 페이지") }
            Text(cur.optString("name"), fontSize = 13.sp, color = TextMain, maxLines = 1, modifier = Modifier.widthIn(max = 200.dp))
            if (tabs.size > 1) Text("  ${i + 1}/${tabs.size}", fontSize = 11.sp, color = TextSub)
            IconButton(onClick = { if (tabs.isNotEmpty()) { pageId = tabs[(i + 1) % tabs.size].optString("id"); backStack.clear() } }) { Icon(Icons.Filled.ChevronRight, "다음 페이지") }
            hit?.takeIf { pinned || (it.page == cur.optString("id") && it.why != listOf("늘")) }?.let { h ->
                androidx.compose.material3.Text("  " + if (pinned) tr("고정함") else trWhy(h.why.first()), fontSize = 11.sp, color = Accent, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.widthIn(max = 150.dp).clickable { pinned = !pinned; if (!pinned) { pageId = h.page; backStack.clear() } })
            }
            IconButton(onClick = { DeckSource.expanded = false; DeckSource.save() }) { Icon(Icons.Filled.CloseFullscreen, "작게 보기") }
        }
    }
  }

    editing?.let { (idx, b) ->
        val bs = cur?.optJSONArray("buttons") ?: JSONArray()
        // 편집하는 사이 덱을 다시 읽었어도(다른 곳에서 고침) 자리 번호가 아니라 id 로 그 버튼을 찾는다
        fun at(): Int = bs.objects().indexOfFirst { it.optString("id") == b.optString("id") }.let { if (idx < 0) -1 else if (it >= 0) it else -2 }
        ButtonEditor(
            pages = pages, currentPageId = cur?.optString("id") ?: "", b0 = b, isNew = idx < 0,
            onDismiss = { editing = null },
            onDelete = { val list = bs.objects().toMutableList(); val i = at(); if (i in list.indices) list.removeAt(i); cur?.put("buttons", JSONArray(list)); editing = null; changed() },
            onDuplicate = { nb ->
                val list = bs.objects().toMutableList(); val c = JSONObject(nb.toString()).put("id", newId()); c.remove("state")
                val i = at(); list.add(if (i < 0) list.size else i + 1, c); cur?.put("buttons", JSONArray(list)); editing = null; changed()
            },
            onSave = { nb -> val i = at(); if (i < 0) bs.put(nb) else bs.put(i, nb); if (cur?.has("buttons") != true) cur?.put("buttons", bs); editing = null; changed() },
            onCreatePage = { name ->
                val np = JSONObject().put("id", newId("p")).put("name", name).put("hidden", true)
                    .put("buttons", JSONArray().put(JSONObject().put("id", newId()).put("label", "뒤로").put("icon", "back").put("color", "#5B5B66").put("action", JSONObject().put("type", "page"))))
                d?.optJSONArray("pages")?.put(np); version++
                np.optString("id")
            },
            onTest = { a -> scope.launch { try { toast.show(PcClient.action(a).optString("message")) } catch (e: Exception) { toast.show(e.message ?: "실패", true) } } }
        )
    }

    if (showHistory && d != null) DeckHistoryDialog(d, onDismiss = { showHistory = false }) { scope.launch { load() } }
    if (showRules && d != null) DeckRulesDialog(d) { showRules = false; changed() }
    if (showPresets) DeckPresetDialog(deck, onDismiss = { showPresets = false })
    if (showDeckSettings && d != null) DeckSettingsDialog(d, onDismiss = { showDeckSettings = false }, onChange = { version++ }, onSave = { showDeckSettings = false; changed() },
        onExport = { exportLauncher.launch("TapDeck-deck.json") }, onImport = { showDeckSettings = false; importLauncher.launch(arrayOf("application/json", "text/*", "*/*")) })
    if (showPageSettings && cur != null && d != null) PageSettingsDialog(d, cur,
        onDismiss = { showPageSettings = false; changed() },
        onDelete = {
            val arr = d.optJSONArray("pages") ?: return@PageSettingsDialog
            if (arr.length() <= 1) { toast.show("페이지는 1개 이상 있어야 합니다", true); return@PageSettingsDialog }
            d.put("pages", JSONArray(arr.objects().filter { it !== cur })); pageId = null; showPageSettings = false; changed()
        },
        onMove = { dir ->
            val list = (d.optJSONArray("pages") ?: return@PageSettingsDialog).objects().toMutableList()
            val i = list.indexOf(cur); val j = i + dir
            if (i >= 0 && j in list.indices) { list.removeAt(i); list.add(j, cur); d.put("pages", JSONArray(list)); version++ }
        })
}

@Composable
internal fun DeckGrid(
    deck: JSONObject, page: JSONObject, editMode: Boolean, running: String?, modifier: Modifier,
    sliderVals: Map<String, Int>, dialAngles: Map<String, Float>, onSlide: (JSONObject, Float) -> Unit,
    onTap: (JSONObject, Offset, Int) -> Unit, onLong: (JSONObject) -> Unit, onDeep: (JSONObject) -> Unit, onDialStep: (JSONObject, Int) -> Unit,
    onEdit: (Int) -> Unit = {}, onAdd: (String) -> Unit = {}, onMove: (Int, Int) -> Unit = { _, _ -> }
) {
    val buttons = page.optJSONArray("buttons")?.objects() ?: emptyList()
    val cols = deck.optInt("columns", 5).coerceIn(2, 10)
    val rows = deck.optInt("rows", 0).coerceIn(0, 10)
    val gap = deck.optInt("gap", 12).coerceIn(0, 40).dp
    val radius = deck.optInt("radius", 18).coerceIn(0, 60).dp
    val labelSize = deck.optInt("labelSize", 13).coerceIn(8, 28)
    // 두 번·세 번 누르기 간격, 길게 누르기 시간, 다이얼 한 칸 각도 (덱 설정)
    val tapMs = deck.optInt("tapMs", 300).coerceIn(120, 900).toLong()
    val longMs = deck.optInt("longMs", 500).coerceIn(200, 2000).toLong()
    val dialDeg = deck.optInt("dialDeg", 24).coerceIn(8, 90).toFloat()
    val haptic = LocalHapticFeedback.current
    val density = LocalDensity.current
    // 실시간 값 버튼이 있으면 그동안만 PC 값을 읽음
    val liveKinds = remember(buttons) { buttons.mapNotNull { it.str("live") }.toSet() }
    if (liveKinds.isNotEmpty() && !editMode) LivePoller(liveKinds)
    if (!editMode) DeckLivePoller(buttons)
    if (Experiments.tilt) TiltEffect({ sliderVals[it.optString("id")] ?: 50 }, onSlide, onDialStep)

    BoxWithConstraints(modifier) {
        val cellW = (maxWidth - gap * (cols - 1)) / cols
        val cell: Dp = if (rows > 0) minOf(cellW, (maxHeight - gap * (rows - 1)) / rows) else cellW
        val total = buttons.size + if (editMode) 2 else 0
        val nRows = maxOf(1, ceil(total / cols.toFloat()).toInt())
        val gridW = cell * cols + gap * (cols - 1)
        val contentH = cell * nRows + gap * (nRows - 1)
        val stepPx = with(density) { (cell + gap).toPx() }
        val cellPx = with(density) { cell.toPx() }
        var dragFrom by remember { mutableIntStateOf(-1) }
        var dragOff by remember { mutableStateOf(Offset.Zero) }
        fun target(): Int {
            if (dragFrom < 0) return -1
            val x = (dragFrom % cols) * stepPx + dragOff.x + cellPx / 2
            val y = (dragFrom / cols) * stepPx + dragOff.y + cellPx / 2
            val c = floor(x / stepPx).toInt().coerceIn(0, cols - 1); val r = floor(y / stepPx).toInt().coerceAtLeast(0)
            return (r * cols + c).coerceIn(0, buttons.size - 1)
        }
        val tgt = target()

        Box(Modifier.fillMaxSize().verticalScroll(rememberScrollState(), enabled = dragFrom < 0), contentAlignment = Alignment.TopCenter) {
            Box(Modifier.size(gridW, contentH)) {
                buttons.forEachIndexed { i, b ->
                    key(b.optString("id").ifEmpty { "i$i" }) {
                        val dragging = i == dragFrom
                        val gestures = if (editMode) Modifier
                            .pointerInput(i, buttons.size, cols, stepPx) {
                                detectDragGesturesAfterLongPress(
                                    onDragStart = { dragFrom = i; dragOff = Offset.Zero; haptic.performHapticFeedback(HapticFeedbackType.LongPress) },
                                    onDrag = { ch, delta -> ch.consume(); dragOff += delta },
                                    onDragEnd = { val t = target(); val f = dragFrom; dragFrom = -1; dragOff = Offset.Zero; if (t >= 0) onMove(f, t) },
                                    onDragCancel = { dragFrom = -1; dragOff = Offset.Zero }
                                )
                            }
                            .clickable { onEdit(i) }
                        else Modifier.pointerInput(b.toString(), tapMs, longMs, dialDeg) { tileGestures(b, tapMs, longMs, dialDeg, onTap, onLong, onDeep, onDialStep, onSlide) }
                        DeckTile(
                            b, labelSize, radius, running = running == b.optString("id"), editMode = editMode, target = i == tgt && dragFrom >= 0 && !dragging,
                            sliderValue = sliderVals[b.optString("id")], dialAngle = dialAngles[b.optString("id")] ?: 0f,
                            modifier = Modifier
                                .offset(x = (cell + gap) * (i % cols), y = (cell + gap) * (i / cols))
                                .size(cell)
                                .then(if (dragging) Modifier.zIndex(2f).graphicsLayer { translationX = dragOff.x; translationY = dragOff.y; scaleX = 1.07f; scaleY = 1.07f; alpha = 0.92f } else Modifier)
                                .then(gestures)
                        )
                    }
                }
                if (editMode) {
                    listOf("button" to "버튼 추가", "empty" to "빈 칸 추가").forEachIndexed { k, (kind, text) ->
                        val i = buttons.size + k
                        Column(
                            horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
                            modifier = Modifier.offset(x = (cell + gap) * (i % cols), y = (cell + gap) * (i / cols)).size(cell)
                                .clip(RoundedCornerShape(radius)).border(2.dp, TextSub.copy(alpha = 0.4f), RoundedCornerShape(radius)).clickable { onAdd(kind) }
                        ) {
                            Icon(if (kind == "empty") Icons.Filled.CropFree else Icons.Filled.Add, null, tint = TextSub, modifier = Modifier.size(cell * 0.25f))
                            Text(text, color = TextSub, fontSize = 13.sp)
                        }
                    }
                }
            }
        }
    }
}

/**
 * 버튼 손동작을 한 번에 처리:
 *  - 탭 · 두 번 · 세 번 누르기 (덱의 tapMs 안에 다시 누르면 횟수로 셈. 두/세 번 동작이 없는 버튼은 기다리지 않고 바로)
 *  - 길게 누르기 (덱의 longMs)
 *  - 회전 다이얼: 가장자리를 원을 그리며 돌리면 dialDeg 마다 한 칸, 가운데를 좌우로 끌어도 됨
 *  - 슬라이더: 누른 위치 = 값 (세로/가로), '단계' 방식은 끈 만큼 left/right
 */
private suspend fun androidx.compose.ui.input.pointer.PointerInputScope.tileGestures(
    b: JSONObject, tapMs: Long, longMs: Long, dialDeg: Float,
    onTap: (JSONObject, Offset, Int) -> Unit, onLong: (JSONObject) -> Unit, onDeep: (JSONObject) -> Unit, onDialStep: (JSONObject, Int) -> Unit, onSlide: (JSONObject, Float) -> Unit
) {
    val kind = b.kind()
    val dial = kind == "dial"; val slider = kind == "slider"
    val sc = b.optJSONObject("slider")
    val vertical = sc?.optBoolean("vertical", true) ?: true
    val steps = sc?.optString("target") == "steps"
    val maxTaps = if (kind == "button" || kind == "toggle") (if (b.has("tripleAction")) 3 else if (b.has("doubleAction")) 2 else 1) else 1
    val stepPx = 36.dp.toPx()
    fun frac(p: Offset) = (if (vertical) 1f - p.y / size.height else p.x / size.width).coerceIn(0f, 1f)
    fun angle(o: Offset) = Math.toDegrees(atan2(o.y, o.x).toDouble()).toFloat()
    /** 첫 손가락을 뗀 뒤 tapMs 안에 다시 누른 횟수까지 */
    suspend fun androidx.compose.ui.input.pointer.AwaitPointerEventScope.tapsAfterFirst(): Int {
        var n = 1
        while (n < maxTaps) {
            withTimeoutOrNull(tapMs) { awaitFirstDown(requireUnconsumed = false) } ?: break
            withTimeoutOrNull(longMs) { waitForUpOrCancellation() } ?: break
            n++
        }
        return n
    }
    awaitEachGesture {
        val down = awaitFirstDown()
        val slop = viewConfiguration.touchSlop
        val t0 = System.currentTimeMillis()
        val center = Offset(size.width / 2f, size.height / 2f)
        var mode = 0            // 0 아직 · 1 끌기(슬라이더/좌우) · 2 돌리기
        var longFired = false; var moved = false; var released = false
        var acc = 0f; var lastAngle = 0f; var angAcc = 0f
        // 실험실: 뗄 때 정해지는 누르기 (밀어내면 취소)
        if (PressSplit.applies(b)) {
            var force = down.pressure; PressSplit.heldLevel = 0; PressSplit.heldId = b.optString("id"); var out = false; var up = false
            fun level() = PressSplit.level(b, System.currentTimeMillis() - t0, longMs, force, Experiments.pressLight, Experiments.pressHard)
            try {
                while (true) {
                    val ev = withTimeoutOrNull(60) { awaitPointerEvent() }
                    if (ev != null) {
                        val c = ev.changes.firstOrNull { it.id == down.id } ?: break
                        if (!c.pressed) { up = true; break }
                        force = maxOf(force, c.pressure); if (c.isConsumed || (c.position - down.position).getDistance() > slop * 3) { out = true; break }
                    }
                    PressSplit.heldLevel = level()
                }
            } finally { PressSplit.heldId = "" }
            if (up && !out) when (level()) { 2 -> onDeep(b); 1 -> onLong(b); else -> onTap(b, Offset((down.position.x / size.width).coerceIn(0f, 1f), (down.position.y / size.height).coerceIn(0f, 1f)), tapsAfterFirst()) }
            return@awaitEachGesture
        }
        val tilt = Experiments.tilt && (slider || (dial && !b.has("longAction")))
        while (true) {
            // 실험실: 가만히 누르고 있으면 기울여 조절
            if (tilt && mode == 0 && !moved && !longFired) {
                val left = 350 - (System.currentTimeMillis() - t0)
                val ev = if (left > 0) withTimeoutOrNull(left) { awaitPointerEvent(androidx.compose.ui.input.pointer.PointerEventPass.Initial) } else null
                if (ev == null) {
                    longFired = true; Tilt.held = b
                    try { while (true) { val c = awaitPointerEvent().changes.firstOrNull { it.id == down.id } ?: break; c.consume(); if (!c.pressed) break } } finally { Tilt.held = null }
                    break
                }
            }
            val remain = longMs - (System.currentTimeMillis() - t0)
            val ev = if (!slider && mode == 0 && !longFired && !moved && remain > 0) withTimeoutOrNull(remain) { awaitPointerEvent() } else awaitPointerEvent()
            if (ev == null) { longFired = true; onLong(b); continue }
            val c = ev.changes.firstOrNull { it.id == down.id } ?: ev.changes.first()
            if (!c.pressed) { released = true; break }
            val total = c.position - down.position
            if (mode == 0 && !longFired && !moved && total.getDistance() > slop) {
                when {
                    slider -> mode = 1
                    dial -> {
                        val r = (down.position - center).getDistance()
                        mode = if (r > size.width.coerceAtMost(size.height) * 0.22f) 2 else if (abs(total.x) > abs(total.y)) 1 else 0
                        if (mode == 2) lastAngle = angle(c.position - center)
                        if (mode == 0) moved = true
                    }
                    else -> moved = true
                }
            }
            when (mode) {
                1 -> {
                    if (slider && !steps) onSlide(b, frac(c.position))
                    else {
                        acc += if (slider && vertical) -c.positionChange().y else c.positionChange().x
                        while (acc > stepPx) { onDialStep(b, 1); acc -= stepPx }
                        while (acc < -stepPx) { onDialStep(b, -1); acc += stepPx }
                    }
                    c.consume()
                }
                2 -> {
                    val a = angle(c.position - center)
                    var dd = a - lastAngle
                    if (dd > 180f) dd -= 360f
                    if (dd < -180f) dd += 360f
                    lastAngle = a; angAcc += dd
                    while (angAcc > dialDeg) { onDialStep(b, 1); angAcc -= dialDeg }
                    while (angAcc < -dialDeg) { onDialStep(b, -1); angAcc += dialDeg }
                    c.consume()
                }
                else -> if (c.isConsumed) moved = true
            }
        }
        if (!released || longFired || moved || mode != 0) return@awaitEachGesture
        if (slider) { if (!steps) onSlide(b, frac(down.position)); return@awaitEachGesture }
        val fx = (down.position.x / size.width).coerceIn(0f, 1f)
        val taps = tapsAfterFirst()
        onTap(b, Offset(fx, (down.position.y / size.height).coerceIn(0f, 1f)), taps)
    }
}

@Composable
fun DeckTile(b: JSONObject, deckLabelSize: Int, radius: Dp, running: Boolean, editMode: Boolean, modifier: Modifier, target: Boolean = false,
             sliderValue: Int? = null, dialAngle: Float = 0f, preview: Boolean = false) {
    val kind = b.kind()
    val shape = RoundedCornerShape(radius)
    val press by animateFloatAsState(if (running) 0.93f else 1f, label = "press")
    if (kind == "empty") {
        Box(modifier.then(if (editMode) Modifier.border(1.5.dp, if (target) Warn else TextSub.copy(alpha = 0.35f), shape) else Modifier), contentAlignment = Alignment.Center) {
            if (editMode) Text("빈 칸", color = TextSub, fontSize = 11.sp)
        }
        return
    }
    val id = b.optString("id")
    val on = DeckLive.isOn(b)
    val live0 = if (b.has("stateFrom")) DeckLive.states[id] else null
    val busy = live0?.s == "busy" || DeckLive.running[id] == true
    val bad = live0?.s == "bad"
    val piece = if (b.has("piece")) DeckLive.pieces[id] else null
    val color = parseColor(if (on) b.str("onColor") ?: b.str("color") else b.str("color"), Surface2)
    val img = DeckImages.get(b.str("image"))
    val iconKey = (if (on) b.str("onIcon") else null) ?: b.str("icon") ?: "bolt"
    val label = (if (on) b.str("onLabel") else null) ?: b.optString("label")
    val textColor = parseColor(b.str("textColor"), if (b.str(if (on) "onColor" else "color") == null && b.str("color") == null) TextMain else Color.White)
    val ls = b.optInt("labelSize", 0).takeIf { it > 0 } ?: deckLabelSize
    val hideLabel = b.optBoolean("hideLabel") || label.isEmpty()
    Box(
        modifier.graphicsLayer { scaleX = press; scaleY = press }.clip(shape).background(color.copy(alpha = if (running) 1f else 0.9f)).tileGloss(shape)
            .then(if (bad && !editMode) Modifier.border(2.dp, Bad, shape) else Modifier).then(if (editMode || target) Modifier.border(if (target) 3.dp else 2.dp, if (target) Warn else Color.White.copy(alpha = 0.35f), shape) else Modifier),
        contentAlignment = Alignment.Center
    ) {
        // 화면 조각: PC 창의 그 부분을 비율 그대로
        if (piece != null) Image(piece, null, Modifier.fillMaxSize().background(Color.Black).graphicsLayer { alpha = if (DeckLive.pieceErr.containsKey(id)) 0.35f else 1f }, contentScale = ContentScale.Fit)
        // 슬라이더: 값만큼 채움 (세로는 아래에서 위로, 가로는 왼쪽에서)
        if (kind == "slider" && b.optJSONObject("slider")?.optString("target") != "steps") {
            val f = ((sliderValue ?: 0) / 100f).coerceIn(0f, 1f)
            val vert = b.optJSONObject("slider")?.optBoolean("vertical", true) ?: true
            Box(Modifier.align(if (vert) Alignment.BottomCenter else Alignment.CenterStart)
                .then(if (vert) Modifier.fillMaxWidth().fillMaxHeight(f) else Modifier.fillMaxHeight().fillMaxWidth(f))
                .background(Color.White.copy(alpha = 0.22f)))
        }
        BoxWithConstraints(Modifier.fillMaxSize().padding(6.dp)) {
            val live = if (kind == "button" || kind == "toggle" || kind == "folder") b.str("live") else null
            val iconSize = maxWidth * (if (hideLabel) 0.52f else 0.34f) * (if (live != null) 0.62f else 1f)
            Column(Modifier.fillMaxSize(), horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center) {
                if (kind == "dial") {
                    // 회전 다이얼: 바깥 고리 + 돌린 만큼 움직이는 점, 가운데에 아이콘
                    val knob = iconSize * 1.7f
                    Box(Modifier.size(knob), contentAlignment = Alignment.Center) {
                        Canvas(Modifier.fillMaxSize()) {
                            val r = size.minDimension / 2f
                            drawCircle(textColor.copy(alpha = 0.28f), radius = r - 2.dp.toPx(), style = Stroke(3.dp.toPx()))
                            val rad = Math.toRadians((dialAngle - 90f).toDouble())
                            val rr = r - 9.dp.toPx()
                            drawCircle(textColor, radius = 4.dp.toPx(), center = center + Offset((cos(rad) * rr).toFloat(), (sin(rad) * rr).toFloat()))
                        }
                        if (img != null) Image(img, null, Modifier.size(knob * 0.5f).clip(CircleShape), contentScale = ContentScale.Crop)
                        else Icon(DeckIcons[iconKey] ?: Icons.Filled.Bolt, null, tint = textColor, modifier = Modifier.size(knob * 0.42f))
                    }
                }
                else if (piece != null) Spacer(Modifier.weight(1f))
                else if (img != null) Image(img, null, Modifier.size(iconSize * 1.35f).clip(RoundedCornerShape(10.dp)), contentScale = ContentScale.Crop)
                else Icon(DeckIcons[iconKey] ?: Icons.Filled.Bolt, null, tint = textColor, modifier = Modifier.size(iconSize))
                if (live != null)
                    androidx.compose.material3.Text(LiveStats.text(live), color = textColor, fontSize = (ls + 6).sp, fontWeight = FontWeight.Bold, maxLines = 1, softWrap = false)
                if (kind == "slider" && b.optJSONObject("slider")?.optString("target") != "steps" && setupHint(b) == null)
                    Text(if (sliderValue != null) "$sliderValue%" else "—", color = textColor, fontSize = (ls + 1).sp, fontWeight = FontWeight.Bold)
                if (!hideLabel) {
                    if (piece == null) Spacer(Modifier.height(4.dp))
                    androidx.compose.material3.Text(I18n.exactly(label), color = textColor, fontSize = ls.sp, lineHeight = (ls * 1.15f).sp, fontWeight = FontWeight.SemiBold, textAlign = TextAlign.Center, maxLines = if (piece != null) 1 else 2, overflow = TextOverflow.Ellipsis,
                        modifier = if (piece != null) Modifier.background(Color.Black.copy(alpha = 0.6f), RoundedCornerShape(6.dp)).padding(horizontal = 6.dp) else Modifier)
                }
            }
            when (kind) {
                "dial" -> {
                    Icon(Icons.Filled.ChevronLeft, null, tint = textColor.copy(alpha = 0.75f), modifier = Modifier.align(Alignment.CenterStart).size(maxWidth * 0.2f))
                    Icon(Icons.Filled.ChevronRight, null, tint = textColor.copy(alpha = 0.75f), modifier = Modifier.align(Alignment.CenterEnd).size(maxWidth * 0.2f))
                }
                "folder" -> Icon(Icons.Filled.FolderOpen, null, tint = textColor.copy(alpha = 0.7f), modifier = Modifier.align(Alignment.TopStart).size(16.dp))
                "toggle" -> Box(Modifier.align(Alignment.TopStart).padding(2.dp).size(10.dp).background(if (on) Good else Color.White.copy(alpha = 0.35f), CircleShape))
            }
            // 하는 중: 돌아가는 고리 · 문제: 빨간 표시 · 모름: 흐린 물음표
            if (!editMode) {
                if (busy) CircularProgressIndicator(Modifier.align(Alignment.BottomEnd).padding(2.dp).size(maxWidth * 0.17f), color = textColor, strokeWidth = 2.5.dp, trackColor = textColor.copy(alpha = 0.25f))
                else if (bad) Box(Modifier.align(Alignment.BottomEnd).size((maxWidth * 0.2f).coerceIn(16.dp, 26.dp)).background(Bad, CircleShape).border(1.5.dp, Color.White, CircleShape), contentAlignment = Alignment.Center) { androidx.compose.material3.Text("!", color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.Black, lineHeight = 13.sp) }
                else if (live0?.s == "none" && kind != "toggle") androidx.compose.material3.Text("?", color = textColor.copy(alpha = 0.55f), fontSize = 12.sp, fontWeight = FontWeight.Bold, modifier = Modifier.align(Alignment.BottomEnd).padding(horizontal = 4.dp))
                DeckLive.pieceErr[id]?.takeIf { b.has("piece") }?.let { Text(it, color = Color.White, fontSize = 10.sp, lineHeight = 12.sp, textAlign = TextAlign.Center, maxLines = 3, modifier = Modifier.align(Alignment.Center).background(Color.Black.copy(alpha = 0.6f), RoundedCornerShape(6.dp)).padding(5.dp)) }
                if (Tilt.held?.optString("id") == id) androidx.compose.material3.Text("⟷ " + Tilt.text, color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.Bold, modifier = Modifier.align(Alignment.Center).background(Color.Black.copy(alpha = 0.72f), RoundedCornerShape(8.dp)).padding(horizontal = 10.dp, vertical = 5.dp))
                if (PressSplit.heldId == id && id.isNotEmpty() && PressSplit.heldLevel > 0) Text(if (PressSplit.heldLevel == 2) "떼면: 더 길게" else "떼면: 길게", color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.Bold, modifier = Modifier.align(Alignment.Center).background(Color.Black.copy(alpha = 0.72f), RoundedCornerShape(8.dp)).padding(horizontal = 8.dp, vertical = 4.dp))
            }
            // 설정이 빠진 버튼: 아래에 '설정 필요'
            if (!preview && setupHint(b) != null)
                Text("⚠ 설정 필요", color = Color.Black, fontSize = 11.sp, fontWeight = FontWeight.Bold,
                    modifier = Modifier.align(Alignment.BottomCenter).background(Warn, RoundedCornerShape(6.dp)).padding(horizontal = 6.dp, vertical = 1.dp))
            // 오른쪽 위 점: 길게 누르기 · 두 번 · 세 번 동작 개수
            val extras = listOf("longAction", "doubleAction", "tripleAction", "deepAction").count { b.has(it) }
            if (extras > 0) Row(Modifier.align(Alignment.TopEnd).padding(3.dp), horizontalArrangement = Arrangement.spacedBy(2.dp)) {
                repeat(extras) { Box(Modifier.size(6.dp).background(Color.White.copy(alpha = 0.6f), CircleShape)) }
            }
        }
    }
}

/** 설정이 빠져 아직 쓸 수 없는 버튼이면 안내 문구, 쓸 수 있으면 null */
fun setupHint(b: JSONObject): String? {
    fun has(k: String) = !b.optJSONObject(k)?.optString("type").isNullOrEmpty()
    return when (b.kind()) {
        "dial" -> if (!has("left") && !has("right") && !has("press")) "다이얼 동작(왼쪽 · 오른쪽)을 먼저 설정하세요" else null
        "slider" -> {
            val sc = b.optJSONObject("slider")
            when (sc?.optString("target", "volume")?.ifEmpty { "volume" } ?: "volume") {
                "app" -> if (sc?.optString("app").isNullOrBlank()) "슬라이더로 조절할 앱을 먼저 고르세요" else null
                "steps" -> if (!has("left") && !has("right")) "단계 슬라이더의 위 · 아래 동작을 먼저 설정하세요" else null
                else -> null
            }
        }
        "folder" -> if (b.optString("page").isBlank()) "열 페이지를 먼저 고르세요" else null
        "empty" -> null
        else -> if (!has("action") && !has("doubleAction") && !has("tripleAction") && !has("longAction")) "이 버튼의 동작을 먼저 설정하세요" else null
    }
}

package com.pclink.companion.ui

import android.graphics.BitmapFactory
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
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
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.pclink.companion.net.PcClient
import com.pclink.companion.net.VersionMatch
import kotlinx.coroutines.launch
import org.json.JSONObject
import kotlin.math.roundToInt

/** 화면 조각 고르기: PC 창을 고르고 → 그림 위에서 끌어 네모를 정한다 (모서리를 끌면 크기, 안쪽을 끌면 자리) */
@Composable
fun PiecePicker(old: JSONObject?, onDismiss: () -> Unit, onPick: (JSONObject) -> Unit) {
    val scope = rememberCoroutineScope()
    var windows by remember { mutableStateOf<List<JSONObject>?>(null) }
    var win by remember { mutableStateOf<JSONObject?>(null) }
    var img by remember { mutableStateOf<ImageBitmap?>(null) }
    var real by remember { mutableStateOf(Size.Zero) }
    var sel by remember { mutableStateOf<Rect?>(null) }   // 그림 안의 비율 0..1
    var err by remember { mutableStateOf<String?>(null) }
    suspend fun shot(w: JSONObject) {
        err = null
        try {
            val r = PcClient.raw("/api/screen/window?side=1600&hwnd=${w.optLong("hwnd")}", null, "X-Size")
            if (r.code != 200) { err = if (r.code == 404) NEED_PC else try { JSONObject(String(r.bytes)).optString("error") } catch (_: Exception) { "HTTP ${r.code}" }; return }
            val sz = r.head.orEmpty().split('x').mapNotNull { it.toFloatOrNull() }
            img = BitmapFactory.decodeByteArray(r.bytes, 0, r.bytes.size)?.asImageBitmap(); real = if (sz.size == 2) Size(sz[0], sz[1]) else Size(img!!.width.toFloat(), img!!.height.toFloat())
            win = w
        } catch (e: Exception) { err = e.message }
    }
    LaunchedEffect(Unit) {
        if (VersionMatch.pcBelow(1, 9)) { err = NEED_PC; return@LaunchedEffect }
        try {
            val a = PcClient.getArray("/api/windows"); windows = a.objects().filter { !it.optBoolean("minimized") }
            old?.let { o -> windows?.firstOrNull { it.optString("exe").equals(o.optString("app"), true) }?.let { shot(it) } }
        } catch (e: Exception) { err = e.message }
    }
    Dialog(onDismissRequest = onDismiss, properties = DialogProperties(usePlatformDefaultWidth = false)) {
        Surface(shape = RoundedCornerShape(18.dp), color = Surface1, modifier = Modifier.fillMaxWidth(0.96f).fillMaxHeight(0.94f)) {
            Column(Modifier.padding(16.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    if (win != null) IconButton(onClick = { win = null; img = null; sel = null }) { Icon(Icons.Filled.ArrowBack, "다른 창") }
                    Column(Modifier.weight(1f)) {
                        Text(if (win == null) "어느 창을 보여 줄까요?" else "보여 줄 곳을 끌어서 고르세요", fontSize = 18.sp, fontWeight = FontWeight.Bold)
                        if (win != null) Text(win!!.optString("exe"), fontSize = 12.sp, color = TextSub, maxLines = 1)
                    }
                    if (win != null) IconButton(onClick = { scope.launch { shot(win!!) } }) { Icon(Icons.Filled.Refresh, "다시 찍기") }
                }
                err?.let { Text(it, color = Bad, fontSize = 13.sp, modifier = Modifier.padding(vertical = 6.dp)) }
                val im = img
                if (win == null || im == null) Column(Modifier.weight(1f).fillMaxWidth().padding(top = 8.dp).verticalScroll(rememberScrollState())) {
                    if (windows == null && err == null) Text("PC 의 창을 불러오는 중…", color = TextSub)
                    if (windows?.isEmpty() == true) Text("PC 에 열린 창이 없습니다 (최소화한 창은 그릴 수 없습니다)", color = TextSub)
                    windows?.forEach { w ->
                        Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).clickable { scope.launch { shot(w) } }.padding(12.dp), verticalAlignment = Alignment.CenterVertically) {
                            Icon(Icons.Filled.DesktopWindows, null, tint = TextSub); Spacer(Modifier.width(12.dp))
                            Column { androidx.compose.material3.Text(w.optString("title"), color = TextMain, maxLines = 1, overflow = TextOverflow.Ellipsis); androidx.compose.material3.Text(w.optString("exe"), color = TextSub, fontSize = 12.sp) }
                        }
                    }
                } else BoxWithConstraints(Modifier.weight(1f).fillMaxWidth().padding(vertical = 10.dp), contentAlignment = Alignment.Center) {
                    val k = minOf(maxWidth.value / im.width, maxHeight.value / im.height)
                    Box(Modifier.size((im.width * k).dp, (im.height * k).dp)) {
                        Image(im, null, Modifier.fillMaxSize(), contentScale = ContentScale.FillBounds)
                        val cur by rememberUpdatedState(sel)
                        Canvas(Modifier.fillMaxSize().pointerInput(Unit) {
                            awaitEachGesture {
                                val d = awaitFirstDown(); d.consume()
                                val w = size.width.toFloat(); val h = size.height.toFloat(); val s0 = cur
                                fun f(o: Offset) = Offset((o.x / w).coerceIn(0f, 1f), (o.y / h).coerceIn(0f, 1f))
                                val near = 26.dp.toPx()
                                // 모서리 → 반대쪽 모서리를 붙잡고 크기, 안쪽 → 옮기기, 바깥 → 새로 그리기
                                val corner = s0?.let { r -> listOf(r.topLeft to r.bottomRight, r.topRight to r.bottomLeft, r.bottomLeft to r.topRight, r.bottomRight to r.topLeft).minByOrNull { (c, _) -> (Offset(c.x * w, c.y * h) - d.position).getDistance() }?.takeIf { (c, _) -> (Offset(c.x * w, c.y * h) - d.position).getDistance() < near } }
                                val anchor = corner?.second ?: f(d.position)
                                val move = corner == null && s0 != null && s0.contains(f(d.position))
                                while (true) {
                                    val c = awaitPointerEvent().changes.firstOrNull { it.id == d.id } ?: break
                                    if (!c.pressed) break
                                    val p = f(c.position); c.consume()
                                    sel = if (move) { val o = p - f(d.position); s0!!.translate(o.x.coerceIn(-s0.left, 1f - s0.right), o.y.coerceIn(-s0.top, 1f - s0.bottom)) }
                                    else Rect(minOf(anchor.x, p.x), minOf(anchor.y, p.y), maxOf(anchor.x, p.x), maxOf(anchor.y, p.y))
                                }
                                sel?.let { if (it.width * real.width < 8 || it.height * real.height < 8) sel = s0 }
                            }
                        }) {
                            sel?.let { r ->
                                val l = r.left * size.width; val t = r.top * size.height; val rr = r.right * size.width; val b = r.bottom * size.height; val dim = Color.Black.copy(alpha = 0.55f)
                                drawRect(dim, Offset.Zero, Size(size.width, t)); drawRect(dim, Offset(0f, b), Size(size.width, size.height - b)); drawRect(dim, Offset(0f, t), Size(l, b - t)); drawRect(dim, Offset(rr, t), Size(size.width - rr, b - t))
                                drawRect(Color.White, Offset(l, t), Size(rr - l, b - t), style = Stroke(2.dp.toPx()))
                                listOf(Offset(l, t), Offset(rr, t), Offset(l, b), Offset(rr, b)).forEach { drawCircle(Accent, 7.dp.toPx(), it); drawCircle(Color.White, 7.dp.toPx(), it, style = Stroke(2.dp.toPx())) }
                            }
                        }
                    }
                }
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(sel?.let { "${(it.width * real.width).roundToInt()} × ${(it.height * real.height).roundToInt()}" } ?: "", color = TextSub, fontSize = 12.sp, modifier = Modifier.weight(1f))
                    TextButton(onClick = onDismiss) { Text("취소") }
                    Spacer(Modifier.width(6.dp))
                    Button(enabled = sel != null && win != null, onClick = {
                        val r = sel!!
                        onPick((old?.let { JSONObject(it.toString()) } ?: JSONObject().put("sec", 2)).put("app", win!!.optString("exe")).put("x", (r.left * real.width).roundToInt()).put("y", (r.top * real.height).roundToInt())
                            .put("w", (r.width * real.width).roundToInt()).put("h", (r.height * real.height).roundToInt()).put("ww", real.width.roundToInt()).put("wh", real.height.roundToInt()))
                    }) { Text("이곳으로") }
                }
            }
        }
    }
}

/** 버튼 편집의 화면 조각 칸 */
@Composable
fun PieceSection(piece: JSONObject?, click: Boolean, onPiece: (JSONObject?) -> Unit, onClick: (Boolean) -> Unit) {
    var picking by remember { mutableStateOf(false) }
    fun edit(k: String, v: Any?) { val o = JSONObject(piece.toString()); if (v == null) o.remove(k) else o.put(k, v); onPiece(o) }
    Row(verticalAlignment = Alignment.CenterVertically) {
        FilledTonalButton(onClick = { picking = true }) { Icon(Icons.Filled.Crop, null); Spacer(Modifier.width(8.dp)); Text(if (piece == null) "PC 창에서 고르기" else "다시 고르기") }
        if (piece != null) TextButton(onClick = { onPiece(null) }) { Text("빼기") }
    }
    if (piece == null) Text("PC 창의 한 부분(빌드 상태, 채팅, 미터 …)을 버튼에 그대로 보여 주고, 누르면 그 자리를 클릭합니다.", color = TextSub, fontSize = 11.sp)
    else {
        Text("${piece.optString("app")} · ${piece.optInt("w")} × ${piece.optInt("h")}", color = TextSub, fontSize = 12.sp)
        OutlinedTextField(piece.optString("title"), { edit("title", it.ifEmpty { null }) }, label = { Text("창 제목에 든 글자 (선택, 창이 여러 개일 때)") }, singleLine = true, modifier = Modifier.fillMaxWidth())
        Text("새로 그리는 간격", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 8.dp, bottom = 4.dp))
        Choice(linkedMapOf("1" to "1초", "2" to "2초", "5" to "5초", "15" to "15초"), piece.optInt("sec", 2).toString()) { edit("sec", it.toInt()) }
        Text("누르면", color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 8.dp, bottom = 4.dp))
        val how = if (!click) "no" else if (piece.optBoolean("quiet")) "quiet" else if (piece.optBoolean("stay")) "stay" else "back"
        Choice(linkedMapOf("back" to "그 자리를 클릭하고 돌아오기", "stay" to "클릭하고 그 창에 머물기", "quiet" to "창을 꺼내지 않고 클릭", "no" to "다른 동작"), how) { m ->
            onClick(m != "no"); onPiece(JSONObject(piece.toString()).apply { remove("quiet"); remove("stay"); if (m == "quiet" || m == "stay") put(m, true) })
        }
        Text(when (how) { "back" -> "그 창을 잠깐 앞으로 꺼내 클릭한 뒤, 쓰던 창과 마우스를 제자리로 돌립니다."; "stay" -> "클릭한 창이 앞에 남습니다."; "quiet" -> "쓰던 창이 그대로 앞에 있습니다. 게임이나 일부 앱은 이 클릭을 받지 않습니다."; else -> "'동작' 에서 정한 일을 합니다." }, color = TextSub, fontSize = 11.sp)
    }
    if (picking) PiecePicker(piece, onDismiss = { picking = false }) { onPiece(it); if (piece == null) onClick(true); picking = false }
}

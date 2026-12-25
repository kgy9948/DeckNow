package com.pclink.companion.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.PointerEventPass
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.input.pointer.positionChange
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.InputChannel
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.launch
import org.json.JSONObject
import kotlin.math.abs
import kotlin.math.pow
import kotlin.math.sqrt

@Composable
fun RemoteScreen() {
    val input = com.pclink.companion.net.rememberInput()
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    var sensitivity by remember { mutableFloatStateOf(1.6f) }
    var volume by remember { mutableFloatStateOf(-1f) }
    var muted by remember { mutableStateOf(false) }
    var confirm by remember { mutableStateOf<Pair<String, String>?>(null) }

    LaunchedEffect(Unit) {
        try { val v = PcClient.getJson("/api/volume"); volume = v.optInt("level").toFloat(); muted = v.optBoolean("muted") } catch (_: Exception) {}
    }

    // 왼쪽 터치패드 · 오른쪽 키보드 등
    Split(Modifier.fillMaxSize().padding(20.dp), 16.dp, 1.3f, 1f, first = { pm ->
        Column(pm) {
            Text("터치패드", fontSize = 20.sp, color = TextMain)
            Text("한 손가락: 이동 · 탭: 클릭 · 두 번 탭: 더블클릭 · 길게: 오른쪽 클릭 · 두 손가락: 스크롤 · 두 손가락 탭: 오른쪽 클릭", fontSize = 12.sp, color = TextSub)
            Spacer(Modifier.height(8.dp))
            Touchpad(input, sensitivity, Modifier.weight(1f).fillMaxWidth())
            Spacer(Modifier.height(10.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                FilledTonalButton(onClick = { input.button("left") }, modifier = Modifier.weight(1f).height(56.dp)) { Text("왼쪽 클릭") }
                FilledTonalButton(onClick = { input.button("middle") }, modifier = Modifier.weight(0.6f).height(56.dp), contentPadding = PaddingValues(horizontal = 4.dp)) { Text("가운데", maxLines = 1, softWrap = false) }
                FilledTonalButton(onClick = { input.button("right") }, modifier = Modifier.weight(1f).height(56.dp)) { Text("오른쪽 클릭") }
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text("감도", color = TextSub, fontSize = 13.sp)
                Slider(sensitivity, { sensitivity = it }, valueRange = 0.5f..4f, modifier = Modifier.padding(horizontal = 12.dp))
            }
        }
    }, second = { sm ->
        // 오른쪽: 키보드 · 미디어 · 전원
        Column(sm.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(14.dp)) {
            SectionCard("키보드") {
                var text by remember { mutableStateOf("") }
                // 연결이 끊겨 있으면 적은 글을 지우지 않는다
                fun send() { if (text.isEmpty()) return; if (input.connected) { input.text(text); text = "" } else { input.open(); toast.show("PC 에 연결되어 있지 않아 보내지 못했습니다", true) } }
                OutlinedTextField(
                    text, { text = it }, label = { Text("PC로 보낼 글자 (한글 가능)") }, modifier = Modifier.fillMaxWidth(), singleLine = true,
                    keyboardOptions = KeyboardOptions(imeAction = ImeAction.Send),
                    keyboardActions = KeyboardActions(onSend = { send() }),
                    trailingIcon = { IconButton(onClick = { send() }) { Icon(Icons.Filled.Send, "보내기") } }
                )
                Spacer(Modifier.height(8.dp))
                KeyRow(input, listOf("esc" to "Esc", "tab" to "Tab", "backspace" to "⌫", "enter" to "Enter", "delete" to "Del"))
                KeyRow(input, listOf("win" to "Win", "alt+tab" to "Alt+Tab", "ctrl+c" to "복사", "ctrl+v" to "붙여넣기", "ctrl+z" to "취소"))
                KeyRow(input, listOf("left" to "←", "up" to "↑", "down" to "↓", "right" to "→", "space" to "Space"))
                KeyRow(input, listOf("hangul" to "한/영", "ctrl+a" to "전체", "win+d" to "바탕화면", "alt+f4" to "Alt+F4", "f5" to "F5"))
            }
            SectionCard("미디어 · 볼륨") {
                Row(horizontalArrangement = Arrangement.SpaceEvenly, modifier = Modifier.fillMaxWidth()) {
                    val m = { a: String -> scope.launch { try { PcClient.post("/api/media/$a") } catch (e: Exception) { toast.show(e.message ?: "실패", true) } } }
                    IconButton(onClick = { m("prev") }) { Icon(Icons.Filled.SkipPrevious, "이전", Modifier.size(36.dp)) }
                    IconButton(onClick = { m("playpause") }) { Icon(Icons.Filled.PlayCircle, "재생", Modifier.size(44.dp)) }
                    IconButton(onClick = { m("next") }) { Icon(Icons.Filled.SkipNext, "다음", Modifier.size(36.dp)) }
                    IconButton(onClick = {
                        scope.launch { try { val v = PcClient.post("/api/volume?mute=${!muted}"); muted = v.optBoolean("muted") } catch (_: Exception) {} }
                    }) { Icon(if (muted) Icons.Filled.VolumeOff else Icons.Filled.VolumeUp, "음소거", Modifier.size(32.dp), tint = if (muted) Bad else TextMain) }
                }
                if (volume >= 0) Row(verticalAlignment = Alignment.CenterVertically) {
                    Text("${volume.toInt()}", color = TextSub, modifier = Modifier.width(36.dp))
                    Slider(volume, { volume = it }, valueRange = 0f..100f, onValueChangeFinished = {
                        scope.launch { try { PcClient.post("/api/volume?level=${volume.toInt()}") } catch (_: Exception) {} }
                    })
                }
            }
            SectionCard("전원") {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    PowerBtn("잠금", Icons.Filled.Lock) { confirm = "lock" to "PC를 잠글까요?" }
                    PowerBtn("화면 끄기", Icons.Filled.DesktopAccessDisabled) { confirm = "display_off" to "모니터를 끌까요?" }
                    PowerBtn("절전", Icons.Filled.Bedtime) { confirm = "sleep" to "PC를 절전 모드로 바꿀까요?" }
                }
                Spacer(Modifier.height(8.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    PowerBtn("다시 시작", Icons.Filled.RestartAlt) { confirm = "restart" to "PC를 5초 뒤 다시 시작할까요? 저장하지 않은 작업은 사라집니다." }
                    PowerBtn("끄기", Icons.Filled.PowerSettingsNew) { confirm = "shutdown" to "PC를 5초 뒤 끌까요? 저장하지 않은 작업은 사라집니다." }
                    PowerBtn("종료 취소", Icons.Filled.Cancel) { scope.launch { try { toast.show(PcClient.post("/api/power/cancel").optString("message")) } catch (e: Exception) { toast.show(e.message ?: "", true) } } }
                }
            }
        }
    })

    confirm?.let { (action, msg) ->
        AlertDialog(
            onDismissRequest = { confirm = null },
            title = { Text("확인") }, text = { Text(msg) },
            confirmButton = {
                Button(onClick = {
                    confirm = null
                    scope.launch { try { toast.show(PcClient.post("/api/power/$action").optString("message")) } catch (e: Exception) { toast.show(e.message ?: "실패", true) } }
                }) { Text("실행") }
            },
            dismissButton = { TextButton(onClick = { confirm = null }) { Text("취소") } }
        )
    }
}

@Composable
private fun RowScope.PowerBtn(label: String, icon: androidx.compose.ui.graphics.vector.ImageVector, onClick: () -> Unit) {
    OutlinedButton(onClick = onClick, modifier = Modifier.weight(1f), contentPadding = PaddingValues(6.dp)) {
        Column(horizontalAlignment = Alignment.CenterHorizontally) { Icon(icon, null); Text(label, fontSize = 12.sp) }
    }
}

@Composable
private fun KeyRow(input: InputChannel, keys: List<Pair<String, String>>) {
    Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.fillMaxWidth().padding(vertical = 3.dp)) {
        keys.forEach { (k, l) ->
            FilledTonalButton(onClick = { input.keys(k) }, modifier = Modifier.weight(1f), contentPadding = PaddingValues(horizontal = 2.dp, vertical = 10.dp)) {
                // 칸이 좁으면 글자를 줄여 잘리지 않게
                Text(l, fontSize = if (l.length > 5) 11.sp else 13.sp, maxLines = 1, softWrap = false)
            }
        }
    }
}

/**
 * 노트북 터치패드처럼 동작. 빠르게 움직일수록 더 멀리 가는 가속 곡선 적용.
 */
@Composable
fun Touchpad(input: InputChannel, sensitivity: Float, modifier: Modifier) {
    val haptic = LocalHapticFeedback.current
    Box(
        modifier.background(Surface1, RoundedCornerShape(20.dp))
            .pointerInput(sensitivity) {
                var lastTapUp = 0L
                awaitEachGesture {
                    val down = awaitFirstDown(requireUnconsumed = false)
                    val start = System.currentTimeMillis()
                    var moved = 0f
                    var maxPointers = 1
                    var scrollAcc = 0f
                    var longFired = false
                    var dragging = false
                    // 두 번 탭 후 그대로 끌면 드래그(왼쪽 버튼 누른 채 이동)
                    if (start - lastTapUp < 250) { input.button("left", "down"); dragging = true }
                    var resid = Offset.Zero
                    while (true) {
                        val ev = awaitPointerEvent(PointerEventPass.Main)
                        val pressed = ev.changes.filter { it.pressed }
                        if (pressed.isEmpty()) break
                        maxPointers = maxOf(maxPointers, pressed.size)
                        if (pressed.size == 1 && maxPointers == 1) {
                            val d = pressed[0].positionChange()
                            moved += abs(d.x) + abs(d.y)
                            val speed = sqrt(d.x * d.x + d.y * d.y)
                            val gain = sensitivity * (1f + (speed / 12f).pow(1.2f).coerceAtMost(3f))
                            val v = resid + d * gain
                            val ix = v.x.toInt(); val iy = v.y.toInt()
                            resid = Offset(v.x - ix, v.y - iy)
                            if (ix != 0 || iy != 0) input.move(ix.toFloat(), iy.toFloat())
                            if (!longFired && !dragging && moved < 12f && System.currentTimeMillis() - start > 550) {
                                longFired = true; haptic.performHapticFeedback(HapticFeedbackType.LongPress); input.button("right")
                            }
                        } else if (pressed.size >= 2) {
                            val dy = pressed.map { it.positionChange().y }.average().toFloat()
                            val dx = pressed.map { it.positionChange().x }.average().toFloat()
                            moved += abs(dx) + abs(dy)
                            scrollAcc += dy
                            val steps = (scrollAcc / 6f).toInt()
                            if (steps != 0) { input.scroll(steps * 20); scrollAcc -= steps * 6f }
                            if (abs(dx) > 4f) input.scroll(0, (-dx * 4).toInt())
                        }
                        ev.changes.forEach { it.consume() }
                    }
                    val dur = System.currentTimeMillis() - start
                    if (dragging) { input.button("left", "up"); lastTapUp = 0 }
                    else if (!longFired && moved < 14f && dur < 300) {
                        if (maxPointers >= 2) input.button("right") else { input.button("left"); lastTapUp = System.currentTimeMillis() }
                    }
                }
            },
        contentAlignment = Alignment.Center
    ) {
        Icon(Icons.Filled.TouchApp, null, tint = TextSub.copy(alpha = 0.25f), modifier = Modifier.size(64.dp))
    }
}

package com.pclink.companion.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.FoundHost
import com.pclink.companion.net.PcClient
import com.pclink.companion.net.SavedHost
import kotlinx.coroutines.launch

@Composable
fun ConnectScreen(onConnected: () -> Unit) {
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    var saved by remember { mutableStateOf(PcClient.savedHosts()) }
    var found by remember { mutableStateOf<List<FoundHost>>(emptyList()) }
    var scanning by remember { mutableStateOf(false) }
    var manual by remember { mutableStateOf("") }
    var pairing by remember { mutableStateOf<FoundHost?>(null) }
    var status by remember { mutableStateOf<Map<String, String>>(emptyMap()) }
    /** 깨우는 중인 PC id → 지난 초 */
    var waking by remember { mutableStateOf<Map<String, Int>>(emptyMap()) }

    var forget by remember { mutableStateOf<SavedHost?>(null) }
    forget?.let { h ->
        AlertDialog(onDismissRequest = { forget = null }, title = { Text("${h.name} 삭제") }, text = { Text("이 기기에서 이 PC 를 지울까요? 다시 쓰려면 PC 에 보이는 PIN 을 입력해야 합니다.") },
            confirmButton = { Button(onClick = { forget = null; PcClient.forget(h); saved = PcClient.savedHosts() }, colors = ButtonDefaults.buttonColors(containerColor = Bad)) { Text("삭제") } },
            dismissButton = { TextButton(onClick = { forget = null }) { Text("취소") } })
    }

    fun wake(h: SavedHost) {
        if (waking.containsKey(h.id)) return
        scope.launch {
            val sent = try { PcClient.wake(h) } catch (_: Exception) { 0 }
            if (sent == 0) { toast.show("${h.name}: 깨우기 신호를 보내지 못했습니다", true); return@launch }
            toast.show("${h.name} 에 깨우기 신호(매직 패킷)를 보냈습니다")
            waking = waking + (h.id to 0)
            val ok = PcClient.waitOnline(h, 120) { sec -> waking = waking + (h.id to sec) }
            waking = waking - h.id
            status = status + (h.id to if (ok) "온라인" else "응답 없음")
            if (ok) toast.show("${h.name} 켜짐 — 연결할 수 있습니다")
            else toast.show("${h.name}: 2분 안에 응답이 없습니다. 설정 › PC 깨우기에서 PC 쪽 준비 상태를 확인하세요.", true)
        }
    }

    fun scan() {
        scanning = true
        scope.launch {
            found = PcClient.discover()
            scanning = false
            // 저장된 PC 연결 상태 확인
            status = saved.associate { h ->
                h.id to if (PcClient.reachable(h)) "온라인" else "응답 없음"
            }
            saved = PcClient.savedHosts()   // 응답한 주소로 바뀌었을 수 있음
            // 켜져 있는 PC 는 깨우기용 MAC 을 새로 받아 둠 (어댑터를 바꿨을 수 있음)
            saved.filter { status[it.id] == "온라인" }.forEach { h -> try { PcClient.refreshWol(h) } catch (_: Exception) {} }
        }
    }
    LaunchedEffect(Unit) { scan() }

    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(24.dp)) {
        PageTitle("PC 연결", "PC에서 TapDeck 호스트를 실행하면 같은 Wi-Fi 에서 자동으로 찾습니다.") {
            Button(onClick = { scan() }, enabled = !scanning) {
                Icon(Icons.Filled.Refresh, null); Spacer(Modifier.width(6.dp)); Text(if (scanning) "찾는 중…" else "다시 찾기")
            }
        }

        if (saved.isNotEmpty()) {
            SectionCard("저장된 PC") {
                saved.forEach { h ->
                    val cur = PcClient.host?.id == h.id
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        modifier = Modifier.fillMaxWidth().background(if (cur) Accent.copy(alpha = 0.18f) else Surface2, RoundedCornerShape(12.dp))
                            .clickable { PcClient.select(h); toast.show("${h.name} 에 연결"); onConnected() }.padding(14.dp)
                    ) {
                        Icon(Icons.Filled.Computer, null, tint = if (cur) Accent else TextSub)
                        Spacer(Modifier.width(12.dp))
                        Column(Modifier.weight(1f)) {
                            Text(h.name, fontWeight = FontWeight.SemiBold)
                            Text("${h.address}:${h.port}" + (if (SavedHost.isVpn(h.address)) " (VPN)" else "") + (status[h.id]?.let { " · $it" } ?: ""), fontSize = 12.sp, color = if (status[h.id] == "온라인") Good else TextSub)
                            if (h.alts.isNotEmpty())
                                Text("다른 주소: " + h.alts.joinToString(", ") { it + if (SavedHost.isVpn(it)) " (VPN)" else "" } + " — 안 되면 자동 전환", fontSize = 11.sp, color = TextSub)
                        }
                        val canWake = PcClient.wolTargets(h).isNotEmpty()
                        waking[h.id]?.let { sec ->
                            CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp)
                            Text("깨우는 중… ${sec}초", color = Accent, fontSize = 12.sp, modifier = Modifier.padding(start = 6.dp, end = 8.dp))
                        } ?: run {
                            if (canWake && status[h.id] == "응답 없음")
                                FilledTonalButton(onClick = { wake(h) }, contentPadding = PaddingValues(horizontal = 12.dp), modifier = Modifier.padding(end = 6.dp)) {
                                    Icon(Icons.Filled.PowerSettingsNew, null, Modifier.size(18.dp)); Spacer(Modifier.width(4.dp)); Text("깨우기", fontSize = 13.sp)
                                }
                        }
                        if (cur) Text("사용 중", color = Accent, fontSize = 12.sp, modifier = Modifier.padding(end = 8.dp))
                        IconButton(onClick = { forget = h }) { Icon(Icons.Filled.Delete, "삭제", tint = TextSub) }
                    }
                    Spacer(Modifier.height(8.dp))
                }
            }
            Spacer(Modifier.height(16.dp))
        }

        SectionCard("이 네트워크에서 찾은 PC") {
            if (found.isEmpty()) Text(if (scanning) "찾는 중…" else "찾은 PC가 없습니다. PC에서 호스트가 실행 중인지, 방화벽에서 허용했는지 확인하거나 아래에 주소를 직접 입력하세요.", color = TextSub, fontSize = 13.sp)
            found.forEach { h ->
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier.fillMaxWidth().background(Surface2, RoundedCornerShape(12.dp)).clickable { pairing = h }.padding(14.dp)
                ) {
                    Icon(Icons.Filled.DesktopWindows, null, tint = Accent)
                    Spacer(Modifier.width(12.dp))
                    Column(Modifier.weight(1f)) {
                        Text(h.name, fontWeight = FontWeight.SemiBold)
                        Text("${h.address}:${h.port}", fontSize = 12.sp, color = TextSub)
                    }
                    Text(if (saved.any { it.id == h.id }) "다시 페어링" else "페어링", color = Accent)
                }
                Spacer(Modifier.height(8.dp))
            }
        }
        Spacer(Modifier.height(16.dp))

        SectionCard("주소로 연결") {
            Row(verticalAlignment = Alignment.CenterVertically) {
                val go: () -> Unit = go@{
                    if (manual.isBlank()) return@go
                    val parts = manual.trim().removePrefix("http://").removePrefix("https://").trimEnd('/').split(":")
                    val addr = parts[0]; val port = parts.getOrNull(1)?.toIntOrNull() ?: 48101
                    scope.launch {
                        try {
                            val f = PcClient.hello(addr, port)
                            // 이미 페어링한 PC (다른 주소로 찾음, 예: Tailscale) → PIN 없이 이 주소를 더해 연결
                            if (PcClient.savedHosts().any { it.id == f.id }) {
                                PcClient.useAddress(f.id, addr); saved = PcClient.savedHosts()
                                toast.show("${f.name}: 주소 $addr 추가 — 이제 자동으로 전환합니다"); onConnected()
                            } else pairing = f
                        }
                        catch (e: Exception) { toast.show("연결할 수 없습니다: ${e.message}", true) }
                    }
                }
                OutlinedTextField(manual, { manual = it }, label = { Text("PC 주소 (예: 192.168.0.6 또는 192.168.0.6:48101)") }, singleLine = true, modifier = Modifier.weight(1f),
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri, imeAction = androidx.compose.ui.text.input.ImeAction.Go), keyboardActions = androidx.compose.foundation.text.KeyboardActions(onGo = { go() }))
                Spacer(Modifier.width(12.dp))
                Button(onClick = go, enabled = manual.isNotBlank()) { Text("확인") }
            }
        }
    }

    pairing?.let { h ->
        var pin by remember(h) { mutableStateOf("") }
        var busy by remember(h) { mutableStateOf(false) }
        var err by remember(h) { mutableStateOf<String?>(null) }
        fun link() {
            if (pin.length != 6 || busy) return
            busy = true; err = null
            scope.launch {
                try {
                    PcClient.pair(h, pin)
                    saved = PcClient.savedHosts()
                    pairing = null
                    toast.show("${h.name} 연결됨")
                    onConnected()
                } catch (e: Exception) { err = e.message } finally { busy = false }
            }
        }
        // PC 에 '이 기기가 연결하려고 합니다' 알림 (PIN 함께)
        LaunchedEffect(h) { PcClient.pairHello(h) }
        AlertDialog(
            onDismissRequest = { pairing = null },
            title = { Text("${h.name} 페어링") },
            text = {
                Column {
                    Text("PC 화면의 TapDeck 창이나 PC 에 뜬 알림의 6자리 PIN을 입력하세요.", color = TextSub, fontSize = 13.sp)
                    Spacer(Modifier.height(12.dp))
                    OutlinedTextField(
                        pin, { pin = it.filter(Char::isDigit).take(6) }, singleLine = true, label = { Text("PIN") },
                        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.NumberPassword, imeAction = androidx.compose.ui.text.input.ImeAction.Go), keyboardActions = androidx.compose.foundation.text.KeyboardActions(onGo = { link() }),
                        textStyle = LocalTextStyle.current.copy(fontSize = 28.sp, letterSpacing = 6.sp)
                    )
                    err?.let { Text(it, color = Bad, fontSize = 13.sp, modifier = Modifier.padding(top = 8.dp)) }
                }
            },
            confirmButton = {
                Button(enabled = pin.length == 6 && !busy, onClick = ::link) { Text(if (busy) "연결 중…" else "연결") }
            },
            dismissButton = { TextButton(onClick = { pairing = null }) { Text("취소") } }
        )
    }
}

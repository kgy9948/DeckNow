package com.pclink.companion.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.launch
import org.json.JSONObject

/**
 * 설정 › PC 깨우기 (Wake-on-LAN / Wake-on-WLAN).
 * PC 가 켜져 있을 때: 어댑터별 준비 상태 + 'PC에서 켜기'(PC에 UAC 창). 꺼져 있을 때: 저장해 둔 MAC 으로 깨우기.
 */
@Composable
fun WolSection() {
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    val h = PcClient.host
    var status by remember { mutableStateOf<JSONObject?>(null) }
    var offline by remember { mutableStateOf(false) }
    var loaded by remember { mutableStateOf(false) }
    var busy by remember { mutableStateOf<String?>(null) }
    var fastOff by remember { mutableStateOf(true) }
    var targets by remember(h?.id) { mutableStateOf(h?.let { PcClient.wolTargets(it) } ?: emptyList()) }

    fun load() {
        val hh = h ?: return
        scope.launch {
            try {
                status = PcClient.refreshWol(hh)?.optJSONObject("status"); offline = false
            } catch (_: Exception) { offline = true }
            loaded = true
            targets = PcClient.wolTargets(hh)
        }
    }
    LaunchedEffect(h?.id) { load() }

    SectionCard("PC 깨우기 (Wake-on-LAN)") {
        if (h == null) { Text("PC에 연결하면 설정할 수 있습니다.", color = TextSub, fontSize = 13.sp); return@SectionCard }
        Text("PC가 절전 · 꺼짐 상태일 때 이 기기에서 켭니다. 이 기기와 PC가 같은 공유기(네트워크)에 있어야 합니다.", color = TextSub, fontSize = 13.sp)
        Text("유선(이더넷): 절전 · 최대 절전 · 꺼짐에서 깨움 (꺼짐은 PC BIOS 의 Wake on LAN 도 켜져 있어야 함).\nWi-Fi (Wake-on-WLAN): 절전 상태에서만 깨움 — 완전히 끈 PC 는 Wi-Fi 가 꺼져 깨울 수 없습니다.",
            color = TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 4.dp))
        Spacer(Modifier.height(10.dp))

        val st = status
        if (st != null) {
            val arr = st.optJSONArray("adapters")
            for (i in 0 until (arr?.length() ?: 0)) {
                val a = arr!!.getJSONObject(i)
                val ready = a.optBoolean("ready")
                val magic = if (a.isNull("magicPacket")) null else a.optBoolean("magicPacket")
                Row(Modifier.fillMaxWidth().padding(vertical = 3.dp).background(Surface2, RoundedCornerShape(10.dp)).padding(10.dp), verticalAlignment = Alignment.CenterVertically) {
                    Icon(if (a.optBoolean("wifi")) Icons.Filled.Wifi else Icons.Filled.SettingsEthernet, null, tint = if (ready) Good else TextSub)
                    Spacer(Modifier.width(10.dp))
                    Column(Modifier.weight(1f)) {
                        Text((if (a.optBoolean("wifi")) "Wi-Fi · " else "유선 · ") + a.optString("name"), fontWeight = FontWeight.Medium)
                        Text(a.optString("mac") + " · " + a.optString("ip"), color = TextSub, fontSize = 12.sp)
                        Text(
                            "매직 패킷: " + when (magic) { true -> "켜짐"; false -> "꺼짐"; null -> "드라이버 기본값" } +
                                " · 컴퓨터 깨우기 허용: " + (if (a.optBoolean("wakeArmed")) "켜짐" else "꺼짐"),
                            color = TextSub, fontSize = 12.sp
                        )
                    }
                    Text(if (ready) "준비됨" else "꺼짐", color = if (ready) Good else Warn, fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
                }
            }
            if ((arr?.length() ?: 0) == 0) Text("PC에서 깨우기에 쓸 수 있는 네트워크 어댑터를 찾지 못했습니다.", color = Warn, fontSize = 13.sp)
            val fast = st.optBoolean("fastStartup")
            Text(
                if (fast) "빠른 시작: 켜짐 — 많은 PC 에서 '시스템 종료' 뒤에는 깨울 수 없습니다 (절전은 괜찮음)."
                else "빠른 시작: 꺼짐",
                color = if (fast) Warn else TextSub, fontSize = 12.sp, modifier = Modifier.padding(top = 6.dp)
            )
            Spacer(Modifier.height(8.dp))
            if (fast) Row(Modifier.clickable { fastOff = !fastOff }, verticalAlignment = Alignment.CenterVertically) {
                Checkbox(fastOff, { fastOff = it })
                Text("빠른 시작도 끄기 (꺼진 PC 깨우기)", fontSize = 13.sp)
            }
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                Button(enabled = busy == null, onClick = {
                    busy = "PC 화면에서 관리자 권한 창(UAC)을 확인하세요…"
                    scope.launch {
                        try {
                            val r = PcClient.postLong("/api/wol/setup?fastStartupOff=${fast && fastOff}")
                            toast.show(r.optString("message", "설정했습니다"))
                            r.optJSONObject("status")?.let { status = it }
                        } catch (e: Exception) {
                            // 어댑터를 다시 시작하면 연결이 잠깐 끊길 수 있음 → 다시 읽어 확인
                            toast.show("결과를 받지 못했습니다 (네트워크가 잠깐 끊겼을 수 있음): ${e.message}", true)
                        } finally { busy = null; load() }
                    }
                }) { Icon(Icons.Filled.AdminPanelSettings, null, Modifier.size(18.dp)); Spacer(Modifier.width(6.dp)); Text(if (st.optBoolean("ready") && !(fast && fastOff)) "PC 설정 다시 켜기" else "PC에서 켜기 (관리자 확인)") }
                TextButton(onClick = { load() }, enabled = busy == null) { Text("새로 고침") }
            }
            Text("켜면 네트워크 어댑터가 다시 시작되어 연결이 몇 초 끊길 수 있습니다.", color = TextSub, fontSize = 12.sp)
        } else if (offline) {
            Text("${h.name}: 응답이 없습니다. 꺼져 있거나 절전 중이면 아래에서 깨우세요.", color = Warn, fontSize = 13.sp)
        } else if (loaded) {
            Text("PC 의 DeckNow 가 예전 버전이라 준비 상태를 볼 수 없습니다. PC 의 DeckNow 를 업데이트하세요. (깨우기는 저장된 MAC 으로 됩니다)", color = TextSub, fontSize = 13.sp)
        } else {
            Text("PC 상태 확인 중…", color = TextSub, fontSize = 13.sp)
        }
        busy?.let { Text(it, color = Accent, fontSize = 13.sp, modifier = Modifier.padding(top = 6.dp)) }

        HorizontalDivider(Modifier.padding(vertical = 10.dp), color = BorderC)
        Row(verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Text("저장된 MAC", color = TextMain)
                Text(if (targets.isEmpty()) "아직 없음 — PC가 켜져 있을 때 이 화면이나 연결 화면을 열면 저장됩니다."
                     else targets.joinToString("\n") { (if (it.wifi) "Wi-Fi " else "유선 ") + it.mac }, color = TextSub, fontSize = 12.sp)
            }
            FilledTonalButton(enabled = targets.isNotEmpty() && busy == null, onClick = {
                busy = "깨우기 신호를 보냈습니다. PC 응답을 기다리는 중…"
                scope.launch {
                    val sent = try { PcClient.wake(h) } catch (_: Exception) { 0 }
                    if (sent == 0) { busy = null; toast.show("깨우기 신호를 보내지 못했습니다", true); return@launch }
                    val ok = PcClient.waitOnline(h, 120) { sec -> busy = "깨우기 신호를 보냈습니다. PC 응답을 기다리는 중… ${sec}초" }
                    busy = null
                    if (ok) { toast.show("${h.name} 켜짐"); load() } else toast.show("2분 안에 PC 응답이 없습니다", true)
                }
            }) { Icon(Icons.Filled.PowerSettingsNew, null, Modifier.size(18.dp)); Spacer(Modifier.width(6.dp)); Text("지금 깨우기") }
        }
    }
}

package com.pclink.companion.ui

import android.net.Uri
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Delete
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
 * 덱 프리셋 고르기: 여러 기기(태블릿·폰)를 연결했을 때 기기마다 어떤 덱을 쓸지.
 * PC 공용 · 이 기기 전용(PC 저장) · PC 에 저장된 프리셋 · 이 태블릿에만 저장.
 */
@Composable
fun DeckPresetDialog(current: JSONObject?, onDismiss: () -> Unit) {
    val scope = rememberCoroutineScope()
    val toast = LocalToaster.current
    var status by remember { mutableStateOf<JSONObject?>(null) }
    var newName by remember { mutableStateOf("") }
    var confirmDel by remember { mutableStateOf<String?>(null) }
    suspend fun refresh() { try { status = PcClient.getJson("/api/deck/profiles") } catch (e: Exception) { toast.show("프리셋 목록: ${e.message}", true) } }
    LaunchedEffect(Unit) { refresh() }
    fun pick(mode: String, profile: String = "") { DeckSource.mode = mode; DeckSource.profile = profile; DeckSource.save(); toast.show("이 기기의 덱: ${DeckSource.label}") }

    @Composable fun Opt(sel: Boolean, title: String, desc: String, onClick: () -> Unit) =
        Row(Modifier.fillMaxWidth().clickable(onClick = onClick).padding(vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
            RadioButton(sel, onClick)
            Column(Modifier.weight(1f)) { Text(title, fontWeight = FontWeight.SemiBold); Text(desc, color = TextSub, fontSize = 12.sp) }
        }

    AlertDialog(
        onDismissRequest = onDismiss,
        confirmButton = { TextButton(onClick = onDismiss) { Text("닫기") } },
        title = { Text("덱 프리셋 · 이 기기: ${DeckSource.deviceName}") },
        text = {
            Column(Modifier.widthIn(min = 560.dp).verticalScroll(rememberScrollState())) {
                Opt(DeckSource.mode == "pc", "PC 공용 덱", "여러 기기가 같은 덱을 씁니다. PC 의 덱 편집기에서 여는 기본 덱입니다.") { pick("pc") }
                Opt(DeckSource.mode == "device", "이 기기 전용 (PC 에 저장)", "'기기 · ${DeckSource.deviceName}' 프리셋을 씁니다. 처음엔 공용 덱을 복사해 만들고, PC 에서도 편집할 수 있습니다.") { pick("device") }
                Opt(DeckSource.mode == "local", "이 태블릿에만 저장", "PC 에 저장하지 않습니다. 다른 PC 에 연결해도 같은 덱을 씁니다 (PC 덱 편집기에는 보이지 않음).") { pick("local") }

                Text("PC 에 저장된 프리셋", color = TextSub, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(top = 14.dp, bottom = 4.dp))
                val profiles = status?.optJSONArray("profiles")?.objects()?.filter { it.optString("name").isNotEmpty() } ?: emptyList()
                if (profiles.isEmpty()) Text("아직 없습니다. 아래에서 만들 수 있습니다.", color = TextSub, fontSize = 12.sp)
                profiles.forEach { p ->
                    val name = p.optString("name")
                    val users = p.optJSONArray("devices")?.let { a -> (0 until a.length()).map { a.optString(it) } } ?: emptyList()
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Box(Modifier.weight(1f)) {
                            Opt(DeckSource.mode == "profile" && DeckSource.profile == name || DeckSource.mode == "device" && DeckSource.profileName == name, name,
                                "${p.optInt("pages")}페이지 · 버튼 ${p.optInt("buttons")}개" + if (users.isNotEmpty()) " · 사용 중: ${users.joinToString()}" else "") { pick("profile", name) }
                        }
                        IconButton(onClick = { confirmDel = name }) { Icon(Icons.Filled.Delete, "지우기", tint = Bad) }
                    }
                }
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(top = 6.dp)) {
                    OutlinedTextField(newName, { newName = it }, singleLine = true, label = { Text("새 프리셋 이름") }, modifier = Modifier.weight(1f))
                    Spacer(Modifier.width(8.dp))
                    Button(enabled = newName.isNotBlank(), onClick = {
                        val name = newName.trim()
                        scope.launch {
                            try {
                                // 지금 보고 있는 덱을 복사해 만든다 (이 태블릿 덱이면 내용을 올림)
                                if (DeckSource.isLocal) {
                                    PcClient.post("/api/deck/profiles?op=create&name=${Uri.encode(name)}&from=")
                                    current?.let { PcClient.put("/api/deck?profile=${Uri.encode(name)}", it.toString()) }
                                } else PcClient.post("/api/deck/profiles?op=create&name=${Uri.encode(name)}&from=${Uri.encode(DeckSource.profileName)}")
                                newName = ""; refresh(); pick("profile", name)
                            } catch (e: Exception) { toast.show("만들기 실패: ${e.message}", true) }
                        }
                    }) { Text("지금 덱 복사해 만들기") }
                }

                val devices = status?.optJSONArray("devices")?.objects() ?: emptyList()
                Text("덱을 쓰는 기기 (최근 10분)", color = TextSub, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(top = 14.dp, bottom = 4.dp))
                if (devices.isEmpty()) Text("없음", color = TextSub, fontSize = 12.sp)
                devices.forEach { dv ->
                    Text("• ${dv.optString("name")} → ${dv.optString("label")}" + if (dv.optString("name") == DeckSource.deviceName) "  (이 기기)" else "", fontSize = 13.sp)
                }
                Text("여러 기기를 연결해도 각자 고른 프리셋으로 동작합니다. 같은 프리셋을 쓰는 기기끼리는 편집 내용이 같이 바뀝니다.", color = TextSub, fontSize = 11.sp, modifier = Modifier.padding(top = 10.dp))
            }
        }
    )
    confirmDel?.let { name ->
        AlertDialog(
            onDismissRequest = { confirmDel = null },
            title = { Text("프리셋 지우기") }, text = { Text("'$name' 프리셋을 PC 에서 지울까요? 이 프리셋을 쓰던 기기는 PC 공용 덱으로 돌아갑니다.") },
            confirmButton = {
                Button(onClick = {
                    confirmDel = null
                    scope.launch {
                        try {
                            PcClient.post("/api/deck/profiles?op=delete&name=${Uri.encode(name)}")
                            if (DeckSource.profileName == name) pick("pc")
                            refresh()
                        } catch (e: Exception) { toast.show("지우기 실패: ${e.message}", true) }
                    }
                }) { Text("지우기") }
            },
            dismissButton = { TextButton(onClick = { confirmDel = null }) { Text("취소") } }
        )
    }
}

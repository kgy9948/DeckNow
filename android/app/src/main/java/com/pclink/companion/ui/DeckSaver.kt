package com.pclink.companion.ui

import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.pclink.companion.net.ApiException
import com.pclink.companion.net.PcClient
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.File
import java.io.FileOutputStream

/** 덱 파일을 안전하게: 다 쓴 다음 바꿔 끼우고 사본을 하나 더 둔다. 깨졌으면 사본을 읽는다 */
object DeckFile {
    fun write(f: File, text: String) {
        val tmp = File(f.path + ".tmp"); f.parentFile?.mkdirs()
        FileOutputStream(tmp).use { it.write(text.toByteArray()); it.fd.sync() }
        if (!tmp.renameTo(f)) { f.delete(); if (!tmp.renameTo(f)) f.writeText(text) }
        try { File(f.path + ".bak").writeText(text) } catch (_: Exception) {}
    }
    fun read(f: File, good: (String) -> Unit): String? {
        for (x in listOf(f, File(f.path + ".bak"))) try { if (x.exists()) { val t = x.readText(); good(t); return t } } catch (_: Exception) {}
        return null
    }
    fun delete(f: File) { f.delete(); File(f.path + ".bak").delete() }
}

/**
 * 고친 덱을 PC 에 저장한다. 하나씩 차례로 보내고(먼저 보낸 것이 늦게 닿아 새 것을 덮지 않게), 밀리면 마지막 것만.
 * PC 에 닿지 못하면 파일로 지켜 두었다가 이어질 때 보낸다. 화면을 옮기거나 앱을 다시 켜도 이어진다
 */
object DeckSaver {
    /** target: PC 와 프리셋 · path: 보낼 주소 · base: 고치기 시작한 덱의 번호 */
    data class Item(val target: String, val path: String, val text: String, val base: Int) {
        fun json() = JSONObject().put("target", target).put("path", path).put("text", text).put("base", base).toString()
        companion object { fun from(s: String) = JSONObject(s).let { Item(it.getString("target"), it.getString("path"), it.getString("text"), it.optInt("base", -1)) } }
    }

    /** 닿지 못해 기다리는 중 (화면에 보임) */
    var waiting by mutableStateOf(false); private set
    /** 다른 곳에서 고친 것과 합쳐질 때마다 1씩 */
    var merged by mutableIntStateOf(0); private set
    var refused by mutableStateOf<String?>(null)
    val busy get() = next != null || sending != null
    private var next: Item? = null
    private var sending: Item? = null
    private var file: File? = null
    private var job: Job? = null
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)

    fun init(f: File) {
        file = f
        if (busy) return
        try { DeckFile.read(f) { Item.from(it) }?.let { next = Item.from(it); waiting = true; run() } } catch (_: Exception) {}
    }

    /** 아직 PC 에 없는 덱 */
    fun pending(target: String): Item? = (next ?: sending)?.takeIf { it.target == target }

    fun put(i: Item) { next = i; if (waiting) file?.let { f -> DeckFile.write(f, i.json()) }; run() }

    private fun run() {
        if (job?.isActive == true) return
        job = scope.launch {
            while (true) {
                val i = next ?: break
                // 다른 PC 로 바꿨으면 그 PC 로 돌아올 때까지 기다린다
                if (!i.target.startsWith("${PcClient.host?.id}|")) { waiting = true; keep(i); delay(3000); continue }
                next = null; sending = i
                try {
                    val r = PcClient.put(i.path + "&base=" + i.base, i.text); sending = null
                    if (DeckSource.target() == i.target && r.has("rev")) {
                        // 합쳐졌는데 그 사이 또 고쳤으면(next) 처음 번호 그대로 둔다: 합쳐 들어온 것을 모르는 덱이라 다시 합쳐야 한다
                        if (r.optInt("merged") == 0) { DeckSource.known = r.optInt("rev"); next = next?.copy(base = DeckSource.known) }
                    }
                    else if (DeckSource.target() == i.target && next == null) DeckSource.known = try { DeckSource.rev() } catch (_: Exception) { DeckSource.known }   // 1.9.1 까지의 PC
                    if (waiting) { waiting = false; withContext(Dispatchers.IO) { file?.let(DeckFile::delete) } }
                    if (r.optInt("merged") > 0 && next == null) merged++
                } catch (e: Exception) {
                    sending = null
                    if (e is ApiException && e.code in 400..499 && e.code != 401 && e.code != 408 && e.code != 429) { refused = e.message; if (waiting) { waiting = false; withContext(Dispatchers.IO) { file?.let(DeckFile::delete) } }; continue }
                    if (next == null) next = i
                    waiting = true; keep(next!!); delay(3000)
                }
            }
        }
    }
    private suspend fun keep(i: Item) = withContext(Dispatchers.IO) { try { file?.let { DeckFile.write(it, i.json()) } } catch (_: Exception) {} }
}

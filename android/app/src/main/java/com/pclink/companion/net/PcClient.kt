package com.pclink.companion.net

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.os.Build
import android.util.LruCache
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import org.json.JSONArray
import org.json.JSONObject
import java.io.IOException
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.SocketTimeoutException
import java.util.concurrent.TimeUnit

/**
 * 저장된 PC. address = 지금 쓰는 주소, alts = 이 PC 의 다른 주소들 (공유기 LAN · Tailscale 같은 VPN).
 * 지금 주소로 안 되면 alts 중 응답하는 것으로 자동 전환한다.
 */
data class SavedHost(val id: String, val name: String, val address: String, val port: Int, val token: String, val alts: List<String> = emptyList()) {
    val base get() = "http://$address:$port"
    /** 시도할 주소 전부 (지금 주소 먼저) */
    val addresses get() = (listOf(address) + alts).filter { it.isNotBlank() }.distinct()
    fun toJson() = JSONObject().put("id", id).put("name", name).put("address", address).put("port", port).put("token", token).put("alts", JSONArray(alts))
    companion object {
        fun from(o: JSONObject) = SavedHost(o.optString("id"), o.optString("name"), o.optString("address"), o.optInt("port", 48101), o.optString("token"),
            o.optJSONArray("alts")?.let { a -> (0 until a.length()).map { a.optString(it) }.filter { it.isNotBlank() } } ?: emptyList())
        /** 100.64.0.0/10 — Tailscale 등 VPN */
        fun isVpn(ip: String): Boolean { val p = ip.split('.'); return p.size == 4 && p[0] == "100" && (p[1].toIntOrNull() ?: 0) in 64..127 }
        /** 공유기 안쪽 주소 (10/8 · 172.16/12 · 192.168/16) */
        fun isLan(ip: String): Boolean {
            val p = ip.split('.').mapNotNull { it.toIntOrNull() }
            return p.size == 4 && (p[0] == 10 || (p[0] == 172 && p[1] in 16..31) || (p[0] == 192 && p[1] == 168))
        }
    }
}

/** Wake-on-LAN 으로 깨울 PC 네트워크 어댑터 (PC 가 켜져 있을 때 받아 저장해 둠) */
data class WolTarget(val name: String, val mac: String, val ip: String?, val mask: String?, val wifi: Boolean) {
    fun toJson() = JSONObject().put("name", name).put("mac", mac).put("ip", ip ?: "").put("mask", mask ?: "").put("wifi", wifi)
    companion object {
        fun from(o: JSONObject) = WolTarget(o.optString("name"), o.optString("mac"), o.optString("ip").ifEmpty { null }, o.optString("mask").ifEmpty { null }, o.optBoolean("wifi"))
    }
}

/** 검색으로 찾은 PC */
data class FoundHost(val id: String, val name: String, val address: String, val port: Int)

class ApiException(val code: Int, message: String) : IOException(message)

/**
 * DeckNow 호스트와 통신 (REST + WebSocket + UDP 검색).
 * 앱 전체에서 하나만 쓴다.
 */
object PcClient {
    private const val JSON = "application/json; charset=utf-8"
    val http: OkHttpClient = OkHttpClient.Builder()
        .connectTimeout(4, TimeUnit.SECONDS)
        .readTimeout(120, TimeUnit.SECONDS)
        .pingInterval(15, TimeUnit.SECONDS)
        .build()

    private lateinit var prefs: android.content.SharedPreferences
    var host: SavedHost? = null
        private set

    fun init(ctx: Context) {
        prefs = ctx.getSharedPreferences("pclink", Context.MODE_PRIVATE)
        val cur = prefs.getString("current", null)
        host = savedHosts().firstOrNull { it.id == cur } ?: savedHosts().firstOrNull()
        watchNetwork(ctx)
    }

    // ── 주소 자동 전환 (LAN ↔ Tailscale 같은 VPN) ──

    private val probeHttp by lazy { http.newBuilder().connectTimeout(1500, TimeUnit.MILLISECONDS).readTimeout(2, TimeUnit.SECONDS).callTimeout(3, TimeUnit.SECONDS).build() }
    private val switchLock = Any()
    private var lastSwitchAt = 0L
    /** 주소가 바뀔 때마다 늘어남 (화면이 다시 연결하도록) */
    @Volatile var addressRev = 0; private set

    /** 이 주소에서 같은 PC(id)가 응답하는지 */
    private fun probe(address: String, h: SavedHost): Boolean = probeAddrs(address, h) != null

    /** 같은 PC 가 응답하면 그 PC 가 알려 준 주소들 (예: PC 가 UPnP 로 연 공유기 바깥 주소), 아니면 null */
    private fun probeAddrs(address: String, h: SavedHost): List<String>? = try {
        probeHttp.newCall(Request.Builder().url("http://$address:${h.port}/api/hello").build()).execute().use { r ->
            if (!r.isSuccessful) null
            else JSONObject(r.body?.string() ?: "{}").let { o -> if (o.optString("id") == h.id) addrsOf(o) else null }
        }
    } catch (_: Exception) { null }

    /** 우선순위: LAN → VPN → 나머지 (같으면 지금 주소 먼저) */
    private fun ordered(h: SavedHost): List<String> =
        h.addresses.sortedBy { if (SavedHost.isLan(it)) 0 else if (SavedHost.isVpn(it)) 1 else 2 }

    /**
     * 저장된 주소들을 한꺼번에 확인해 우선순위가 가장 높은 응답 주소로 바꾼다. 바뀐 host (그대로면 같은 것, 아무도 응답 없으면 null).
     * 여러 요청이 동시에 실패해도 한 번만 확인한다.
     */
    fun switchAddress(): SavedHost? = synchronized(switchLock) {
        val h = host ?: return null
        if (System.currentTimeMillis() - lastSwitchAt < 3000) return host
        val cands = ordered(h)
        val results = cands.map { a -> java.util.concurrent.CompletableFuture.supplyAsync { probe(a, h) } }
        val pick = cands.indices.firstOrNull { i -> try { results[i].get(4, TimeUnit.SECONDS) } catch (_: Exception) { false } }?.let { cands[it] }
        lastSwitchAt = System.currentTimeMillis()
        if (pick == null) return null
        if (pick != h.address) {
            val nh = h.copy(address = pick, alts = (h.addresses - pick))
            saveHosts(savedHosts().map { if (it.id == nh.id) nh else it })
            host = nh; addressRev++
            android.util.Log.i("PcClient", "주소 전환: ${h.address} → $pick")
        }
        host
    }

    /** 저장된 PC 가 어느 주소로든 응답하는지 (응답한 주소가 다르면 그 주소로 바꿔 저장) */
    suspend fun reachable(h: SavedHost): Boolean = withContext(Dispatchers.IO) {
        for (a in ordered(h)) {
            val addrs = probeAddrs(a, h) ?: continue
            synchronized(switchLock) {
                if (a != h.address) run {
                    val cur = savedHosts().firstOrNull { it.id == h.id } ?: return@run
                    val nh = cur.copy(address = a, alts = cur.addresses - a)
                    saveHosts(savedHosts().map { if (it.id == nh.id) nh else it })
                    if (host?.id == nh.id) { host = nh; addressRev++ }
                }
                // PC 가 새로 알려 준 주소 저장 (PC 에서 UPnP 를 켜면 공유기 바깥 주소 → 집 밖에서 자동 전환)
                learnAddresses(h.id, addrs)
            }
            return@withContext true
        }
        false
    }

    /** 이미 페어링한 PC 를 다른 주소(예: Tailscale)로 찾았을 때: 다시 페어링하지 않고 그 주소로 바꿔 연결 */
    fun useAddress(id: String, address: String): SavedHost? = synchronized(switchLock) {
        val cur = savedHosts().firstOrNull { it.id == id } ?: return null
        val nh = cur.copy(address = address, alts = cur.addresses - address)
        saveHosts(savedHosts().map { if (it.id == id) nh else it })
        select(nh); addressRev++
        nh
    }

    /** 새로 알게 된 주소를 저장 (검색 · hello · pair 응답의 addrs) */
    fun learnAddresses(id: String, ips: List<String>) {
        val list = savedHosts()
        val h = list.firstOrNull { it.id == id } ?: return
        val add = ips.filter { it.isNotBlank() && it !in h.addresses }
        if (add.isEmpty()) return
        val nh = h.copy(alts = h.alts + add)
        saveHosts(list.map { if (it.id == id) nh else it })
        if (host?.id == id) host = host!!.copy(alts = nh.alts)
    }

    private fun addrsOf(o: JSONObject): List<String> = o.optJSONArray("addrs")?.let { a -> (0 until a.length()).mapNotNull { a.optJSONObject(it)?.optString("ip") } } ?: emptyList()

    /** 네트워크가 바뀌면(와이파이 ↔ 모바일 데이터 · VPN 켜고 끔) 더 나은 주소로 바꿔 둔다 */
    private fun watchNetwork(ctx: Context) {
        try {
            val cm = ctx.getSystemService(android.net.ConnectivityManager::class.java) ?: return
            cm.registerDefaultNetworkCallback(object : android.net.ConnectivityManager.NetworkCallback() {
                override fun onAvailable(network: android.net.Network) = recheck()
                override fun onLost(network: android.net.Network) = recheck()
            })
        } catch (_: Exception) {}
    }
    private fun recheck() {
        if (host == null || host!!.addresses.size < 2) return
        Thread {
            Thread.sleep(1500)   // 새 네트워크가 자리 잡을 때까지
            synchronized(switchLock) { lastSwitchAt = 0L }
            try { switchAddress() } catch (_: Exception) {}
        }.start()
    }

    fun savedHosts(): List<SavedHost> {
        val arr = JSONArray(prefs.getString("hosts", "[]"))
        return (0 until arr.length()).map { SavedHost.from(arr.getJSONObject(it)) }
    }

    private fun saveHosts(list: List<SavedHost>) {
        prefs.edit().putString("hosts", JSONArray(list.map { it.toJson() }).toString()).apply()
    }

    fun select(h: SavedHost) {
        host = h
        prefs.edit().putString("current", h.id).apply()
    }

    fun forget(h: SavedHost) {
        saveHosts(savedHosts().filterNot { it.id == h.id })
        prefs.edit().remove("wol_${h.id}").apply()
        if (host?.id == h.id) host = savedHosts().firstOrNull()
    }

    val deviceName: String get() = "${Build.MANUFACTURER} ${Build.MODEL}".trim()

    // ── 검색 / 페어링 ──

    /** LAN 브로드캐스트로 PC 호스트 찾기 (UDP 48100) */
    suspend fun discover(timeoutMs: Int = 1500): List<FoundHost> = withContext(Dispatchers.IO) {
        val found = linkedMapOf<String, FoundHost>()
        try {
            DatagramSocket().use { s ->
                s.broadcast = true
                s.soTimeout = 300
                val msg = "PCLINK_DISCOVER".toByteArray()
                for (addr in listOf("255.255.255.255", "127.0.0.1")) {
                    try { s.send(DatagramPacket(msg, msg.size, InetAddress.getByName(addr), 48100)) } catch (_: Exception) {}
                }
                val end = System.currentTimeMillis() + timeoutMs
                val buf = ByteArray(2048)
                while (System.currentTimeMillis() < end) {
                    try {
                        val p = DatagramPacket(buf, buf.size)
                        s.receive(p)
                        val o = JSONObject(String(p.data, 0, p.length))
                        if (o.optString("app") != "PcLinkHost") continue
                        val id = o.optString("id")
                        found[id] = FoundHost(id, o.optString("name"), p.address.hostAddress ?: continue, o.optInt("port", 48101))
                        learnAddresses(id, listOf(p.address.hostAddress ?: ""))
                    } catch (_: SocketTimeoutException) {
                    } catch (_: Exception) {}
                }
            }
        } catch (_: Exception) {}
        found.values.toList()
    }

    /** 주소로 직접 확인 (검색이 막힌 네트워크용) */
    suspend fun hello(address: String, port: Int): FoundHost = withContext(Dispatchers.IO) {
        val o = JSONObject(call(Request.Builder().url("http://$address:$port/api/hello").build()))
        learnAddresses(o.getString("id"), listOf(address) + addrsOf(o))
        FoundHost(o.getString("id"), o.optString("name"), address, o.optInt("port", port))
    }

    /** PIN 입력 창을 열었음을 PC 에 알림 → PC 가 PIN 과 함께 알림을 띄움 (예전 PC 버전이면 404 · 실패해도 무시) */
    suspend fun pairHello(h: FoundHost) = withContext(Dispatchers.IO) {
        try {
            val body = JSONObject().put("device", deviceName).toString()
            probeHttp.newCall(Request.Builder().url("http://${h.address}:${h.port}/api/pair/hello").post(body.toRequestBody(JSON.toMediaType())).build()).execute().close()
        } catch (_: Exception) {}
    }

    suspend fun pair(h: FoundHost, pin: String): SavedHost = withContext(Dispatchers.IO) {
        val body = JSONObject().put("pin", pin.filter { it.isDigit() }).put("device", deviceName).toString()
        val o = JSONObject(call(Request.Builder().url("http://${h.address}:${h.port}/api/pair").post(body.toRequestBody(JSON.toMediaType())).build()))
        val saved = SavedHost(o.optString("id", h.id), o.optString("name", h.name), h.address, h.port, o.getString("token"), addrsOf(o).filter { it != h.address })
        saveHosts(savedHosts().filterNot { it.id == saved.id } + saved)
        select(saved)
        try { refreshWol(saved) } catch (_: Exception) {}
        saved
    }

    // ── Wake-on-LAN / Wake-on-WLAN ──

    /** 저장해 둔 이 PC 의 어댑터 (MAC) */
    fun wolTargets(h: SavedHost): List<WolTarget> {
        val arr = try { JSONArray(prefs.getString("wol_${h.id}", "[]")) } catch (_: Exception) { JSONArray() }
        return (0 until arr.length()).map { WolTarget.from(arr.getJSONObject(it)) }.filter { it.mac.length >= 12 }
    }

    /** 켜져 있는 PC 에서 어댑터 목록 · 준비 상태를 받아 MAC 을 저장. /api/wol 응답(status 포함)을 돌려준다 */
    suspend fun refreshWol(h: SavedHost? = host): JSONObject? = withContext(Dispatchers.IO) {
        val hh = h ?: return@withContext null
        val o = JSONObject(call(Request.Builder().url(hh.base + "/api/wol").header("Authorization", "Bearer ${hh.token}").build()))
        val st = o.optJSONObject("status")
        val src = st?.optJSONArray("adapters") ?: o.optJSONArray("macs") ?: JSONArray()
        val list = (0 until src.length()).map { WolTarget.from(src.getJSONObject(it)) }.filter { it.mac.length >= 12 }
        if (list.isNotEmpty()) prefs.edit().putString("wol_${hh.id}", JSONArray(list.map { it.toJson() }).toString()).apply()
        o
    }

    private fun macBytes(mac: String): ByteArray? {
        val hex = mac.filter { it.isLetterOrDigit() }
        if (hex.length != 12) return null
        return ByteArray(6) { hex.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
    }

    /** IPv4 서브넷 브로드캐스트 (192.168.0.6 / 255.255.255.0 → 192.168.0.255) */
    private fun broadcastOf(ip: String?, mask: String?): String? = try {
        val a = InetAddress.getByName(ip ?: return null).address; val m = InetAddress.getByName(mask ?: return null).address
        if (a.size != 4 || m.size != 4) null
        else InetAddress.getByAddress(ByteArray(4) { (a[it].toInt() or m[it].toInt().inv()).toByte() }).hostAddress
    } catch (_: Exception) { null }

    /**
     * 매직 패킷 (FF×6 + MAC×16) 을 UDP 9 · 7 번으로 전체 브로드캐스트 · PC 서브넷 브로드캐스트 · 마지막 주소에 3번씩 보낸다.
     * 같은 네트워크(공유기)에 있어야 한다. 보낸 패킷 수를 돌려줌 (저장된 MAC 이 없으면 0)
     */
    suspend fun wake(h: SavedHost): Int = withContext(Dispatchers.IO) {
        val targets = wolTargets(h)
        var sent = 0
        DatagramSocket().use { s ->
            s.broadcast = true
            repeat(3) { round ->
                for (t in targets) {
                    val mac = macBytes(t.mac) ?: continue
                    val pkt = ByteArray(102).also { b -> for (i in 0 until 6) b[i] = 0xFF.toByte(); for (r in 0 until 16) mac.copyInto(b, 6 + r * 6) }
                    val dests = listOfNotNull("255.255.255.255", broadcastOf(t.ip, t.mask), t.ip, h.address).distinct()
                    for (d in dests) for (port in intArrayOf(9, 7)) {
                        try { s.send(DatagramPacket(pkt, pkt.size, InetAddress.getByName(d), port)); sent++ } catch (_: Exception) {}
                    }
                }
                if (round < 2) Thread.sleep(250)
            }
        }
        sent
    }

    /** PC 가 응답할 때까지 기다림 (깨운 뒤). onTick(지난 초) */
    suspend fun waitOnline(h: SavedHost, timeoutSec: Int = 120, onTick: (Int) -> Unit = {}): Boolean {
        val start = System.currentTimeMillis()
        while (true) {
            val sec = ((System.currentTimeMillis() - start) / 1000).toInt()
            if (sec >= timeoutSec) return false
            onTick(sec)
            if (reachable(savedHosts().firstOrNull { it.id == h.id } ?: h)) return true
            kotlinx.coroutines.delay(2500)
        }
    }

    // ── REST ──

    /** 요청이 PC 에 닿기 전에 실패했는지. 닿은 뒤 답만 못 받은 것(시간 초과 · 끊김)을 다시 보내면 버튼이 두 번 눌린다 */
    fun neverSent(e: IOException): Boolean = e is java.net.ConnectException || e is java.net.NoRouteToHostException || e is java.net.UnknownHostException ||
        (e is SocketTimeoutException && e.message?.startsWith("failed to connect", true) == true)

    private fun call(req: Request): String = callFull(req).first

    /** 연결 자체가 안 되면(주소가 바뀐 네트워크) 다른 저장 주소로 바꿔 한 번 더. 읽기만 하는 요청은 답을 못 받았을 때도 */
    private fun callFull(req: Request): Pair<String, okhttp3.Headers> {
        try { return call0(req) }
        catch (e: IOException) {
            if (e is ApiException || !(req.method == "GET" || neverSent(e))) throw e
            val h = host ?: throw e
            if (req.url.host != h.address || h.addresses.size < 2) throw e
            val nh = switchAddress() ?: throw e
            if (nh.address == h.address) throw e
            return call0(req.newBuilder().url(req.url.newBuilder().host(nh.address).build()).build())
        }
    }

    private fun call0(req: Request): Pair<String, okhttp3.Headers> {
        http.newCall(req).execute().use { r ->
            val text = r.body?.string() ?: ""
            if (!r.isSuccessful) {
                val msg = try { JSONObject(text).optString("error", text) } catch (_: Exception) { text.ifBlank { "HTTP ${r.code}" } }
                throw ApiException(r.code, msg)
            }
            return text to r.headers
        }
    }

    private fun req(path: String): Request.Builder {
        val h = host ?: throw ApiException(0, "연결된 PC가 없습니다")
        return Request.Builder().url(h.base + path).header("Authorization", "Bearer ${h.token}")
    }

    suspend fun get(path: String): String = withContext(Dispatchers.IO) { call(req(path).build()) }
    suspend fun getJson(path: String): JSONObject = JSONObject(get(path))
    /** 답과 머리글 (덱의 번호처럼) */
    suspend fun getFull(path: String): Pair<JSONObject, okhttp3.Headers> = withContext(Dispatchers.IO) { val (t, h) = callFull(req(path).build()); JSONObject(t) to h }
    suspend fun getArray(path: String): JSONArray = JSONArray(get(path))
    suspend fun post(path: String, body: JSONObject? = null): JSONObject = withContext(Dispatchers.IO) {
        val t = call(req(path).post((body?.toString() ?: "").toRequestBody(JSON.toMediaType())).build())
        if (t.isBlank()) JSONObject() else JSONObject(t)
    }
    /** 오래 걸리는 요청 (드라이버 설치처럼 PC에서 사람이 확인해야 하는 것) */
    private val slow by lazy { http.newBuilder().readTimeout(6, TimeUnit.MINUTES).build() }
    suspend fun postLong(path: String): JSONObject = withContext(Dispatchers.IO) {
        slow.newCall(req(path).post("".toRequestBody(JSON.toMediaType())).build()).execute().use { r ->
            val text = r.body?.string() ?: ""
            if (!r.isSuccessful) throw ApiException(r.code, try { JSONObject(text).optString("error", text) } catch (_: Exception) { "HTTP ${r.code}" })
            if (text.isBlank()) JSONObject() else JSONObject(text)
        }
    }
    suspend fun put(path: String, body: String): JSONObject = withContext(Dispatchers.IO) {
        JSONObject(call(req(path).put(body.toRequestBody(JSON.toMediaType())).build()))
    }
    suspend fun delete(path: String): JSONObject = withContext(Dispatchers.IO) {
        JSONObject(call(req(path).delete().build()))
    }

    /** 덱 동작 / 임의 동작 실행. key: 이 기기에만 저장한 덱의 버튼 (흐름을 다시 눌러 멈출 수 있게) */
    suspend fun action(a: JSONObject, key: String? = null) = post("/api/action" + if (key == null) "" else "?key=$key", a)

    /** 답이 글자가 아닌 요청 (화면 조각): 상태 코드 · 내용 · 머리글 하나 */
    class Raw(val code: Int, val bytes: ByteArray, val head: String?)
    suspend fun raw(path: String, body: JSONObject?, header: String): Raw = withContext(Dispatchers.IO) {
        val r = req(path).apply { if (body != null) post(body.toString().toRequestBody(JSON.toMediaType())) }.build()
        http.newCall(r).execute().use { Raw(it.code, it.body?.bytes() ?: ByteArray(0), it.header(header)) }
    }

    /** 썸네일 등 이미지 (메모리 캐시) */
    private val images = LruCache<String, Bitmap>(64)
    suspend fun image(path: String): Bitmap? = withContext(Dispatchers.IO) {
        images.get(path)?.let { return@withContext it }
        try {
            http.newCall(req(path).build()).execute().use { r ->
                if (!r.isSuccessful) return@withContext null
                val bytes = r.body?.bytes() ?: return@withContext null
                BitmapFactory.decodeByteArray(bytes, 0, bytes.size)?.also { images.put(path, it) }
            }
        } catch (_: Exception) { null }
    }

    /** 토큰을 쿼리로 붙인 URL (ExoPlayer, WebSocket) */
    fun url(path: String, ws: Boolean = false): String {
        val h = host ?: return ""
        val sep = if (path.contains('?')) '&' else '?'
        val base = if (ws) h.base.replaceFirst("http", "ws") else h.base
        return "$base$path${sep}token=${h.token}"
    }

    fun webSocket(path: String, listener: WebSocketListener): WebSocket? {
        if (host == null) return null
        return http.newWebSocket(Request.Builder().url(url(path, ws = true)).build(), listener)
    }
}

/** 화면에 있는 동안만 열어 두는 입력 연결. 앱이 뒤로 가면 닫아 PC 의 누르고 있던 키가 풀리게 한다 */
@androidx.compose.runtime.Composable
fun rememberInput(open: Boolean = true): InputChannel {
    val input = androidx.compose.runtime.remember { InputChannel() }
    val owner = androidx.lifecycle.compose.LocalLifecycleOwner.current
    androidx.compose.runtime.DisposableEffect(owner) {
        val o = androidx.lifecycle.LifecycleEventObserver { _, e ->
            if (e == androidx.lifecycle.Lifecycle.Event.ON_START && open) input.open() else if (e == androidx.lifecycle.Lifecycle.Event.ON_START) input.ready() else if (e == androidx.lifecycle.Lifecycle.Event.ON_STOP) input.close()
        }
        owner.lifecycle.addObserver(o); onDispose { owner.lifecycle.removeObserver(o); input.close() }
    }
    return input
}

/** 입력 WebSocket: 터치패드·키보드 이벤트를 순서대로 빠르게 보낸다 */
class InputChannel {
    @Volatile private var ws: WebSocket? = null
    @Volatile var connected = false
        private set
    /** 닫은 뒤에는 새로 잇지 않는다 (화면을 나가며 보낸 '키 떼기' 가 연결을 하나 더 만들어 남지 않게) */
    private var shut = false
    /** 끊길 때마다 1씩: PC 는 끊기면 누르고 있던 키를 떼므로 화면의 '누른 채' 표시도 풀어야 함 */
    val lost get() = _lost.intValue
    private val _lost = androidx.compose.runtime.mutableIntStateOf(0)

    fun open() {
        shut = false
        if (ws != null) return
        ws = PcClient.webSocket("/ws/input", object : WebSocketListener() {
            // 먼저 끊긴 옛 연결의 소식이 새 연결을 지우지 않게 자기 것일 때만
            override fun onOpen(webSocket: WebSocket, response: okhttp3.Response) { if (ws === webSocket) connected = true }
            override fun onClosing(webSocket: WebSocket, code: Int, reason: String) { webSocket.close(1000, null); gone(webSocket) }
            override fun onClosed(webSocket: WebSocket, code: Int, reason: String) = gone(webSocket)
            override fun onFailure(webSocket: WebSocket, t: Throwable, response: okhttp3.Response?) = gone(webSocket)
        })
    }
    /** 처음 보낼 때 열리게 해 둔다 */
    fun ready() { shut = false }
    private fun gone(w: WebSocket) { if (ws === w) { ws = null; connected = false; _lost.intValue++ } }

    fun close() { shut = true; val w = ws; ws = null; connected = false; if (w?.close(1000, "bye") == false) w.cancel() }

    private fun send(o: JSONObject) { if (shut) return; if (ws == null) open(); ws?.send(o.toString()) }
    fun move(dx: Float, dy: Float) = send(JSONObject().put("t", "m").put("dx", dx.toDouble()).put("dy", dy.toDouble()))
    fun moveAbs(x: Float, y: Float, monitor: Int, win: Long = 0L) = send(JSONObject().put("t", "a").put("x", x.toDouble()).put("y", y.toDouble()).put("mon", monitor).apply { if (win != 0L) put("win", win) })
    fun button(b: String = "left", a: String = "click") = send(JSONObject().put("t", "b").put("b", b).put("a", a))
    fun scroll(dy: Int, dx: Int = 0) = send(JSONObject().put("t", "s").apply { if (dy != 0) put("dy", dy); if (dx != 0) put("dx", dx) })
    fun keys(combo: String) = send(JSONObject().put("t", "k").put("keys", combo))
    fun keyDown(k: String) = send(JSONObject().put("t", "kd").put("key", k))
    fun keyUp(k: String) = send(JSONObject().put("t", "ku").put("key", k))
    fun text(s: String) = send(JSONObject().put("t", "txt").put("text", s))
}

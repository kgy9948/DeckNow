package com.pclink.companion.wear

import android.content.Context
import android.content.SharedPreferences
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.net.NetworkRequest
import android.os.Build
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.google.android.gms.wearable.Wearable
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.awaitAll
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.tasks.await
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeout
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONArray
import org.json.JSONObject
import java.io.IOException
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.SocketTimeoutException
import java.util.concurrent.TimeUnit

/** PC 가 보낸 오류 (연결은 됨: 권한 · 기능 꺼짐 · 잘못된 요청) */
class ApiError(val code: Int, message: String) : IOException(message)

/** 페어링한 PC */
data class Pc(val id: String, val name: String, val address: String, val port: Int, val token: String = "", val alts: List<String> = emptyList()) {
    fun toJson(): JSONObject = JSONObject().put("id", id).put("name", name).put("address", address).put("port", port).put("token", token).put("alts", JSONArray(alts))
    companion object {
        fun from(o: JSONObject) = Pc(o.optString("id"), o.optString("name"), o.optString("address"), o.optInt("port", 48101), o.optString("token"),
            o.optJSONArray("alts")?.let { a -> (0 until a.length()).map { a.optString(it) } } ?: emptyList())
    }
}

/** 연결 방식: 자동(PC 직접 → 안 되면 폰) · PC 직접 · 폰 경유 */
enum class Mode { AUTO, DIRECT, PHONE }
enum class Via { DIRECT, PHONE }

sealed class Status {
    data object Idle : Status()
    data object Checking : Status()
    data class Ok(val name: String, val version: String, val via: Via) : Status()
    data class Fail(val message: String) : Status()
}

object Conn {
    private const val JSON = "application/json; charset=utf-8"
    private lateinit var app: Context
    private lateinit var prefs: SharedPreferences

    var mode by mutableStateOf(Mode.AUTO); private set
    var pc by mutableStateOf<Pc?>(null); private set
    var status by mutableStateOf<Status>(Status.Idle)

    fun init(ctx: Context) {
        if (::app.isInitialized) return
        app = ctx.applicationContext
        prefs = app.getSharedPreferences("decknow_wear", Context.MODE_PRIVATE)
        mode = runCatching { Mode.valueOf(prefs.getString("mode", "AUTO")!!) }.getOrDefault(Mode.AUTO)
        pc = prefs.getString("pc", null)?.let { runCatching { Pc.from(JSONObject(it)) }.getOrNull() }
    }

    fun changeMode(m: Mode) { mode = m; prefs.edit().putString("mode", m.name).apply(); status = Status.Idle }
    fun save(p: Pc?) { pc = p; prefs.edit().apply { if (p == null) remove("pc") else putString("pc", p.toJson().toString()) }.apply(); status = Status.Idle }

    // ── Wi-Fi: 시계는 폰과 블루투스로 붙어 있으면 Wi-Fi 를 끄고 폰을 통해 인터넷을 쓴다 → 집 PC 에 못 닿음.
    //    앱을 연 동안만 Wi-Fi 를 요청해 그 네트워크로 PC 에 접속한다 (닫으면 놓아 줌 · 배터리) ──
    @Volatile var wifi: Network? = null; private set
    private var wifiCb: ConnectivityManager.NetworkCallback? = null

    fun acquireWifi() {
        if (wifiCb != null) return
        val cm = app.getSystemService(ConnectivityManager::class.java) ?: return
        val cb = object : ConnectivityManager.NetworkCallback() {
            override fun onAvailable(network: Network) { wifi = network; clients.clear() }
            override fun onLost(network: Network) { if (wifi == network) { wifi = null; clients.clear() } }
        }
        try {
            cm.requestNetwork(NetworkRequest.Builder().addTransportType(NetworkCapabilities.TRANSPORT_WIFI)
                .addCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET).build(), cb)
            wifiCb = cb
        } catch (e: Exception) { android.util.Log.w("DeckNowWear", "Wi-Fi 요청 실패: $e") }
    }

    fun releaseWifi() {
        val cb = wifiCb ?: return
        wifiCb = null; wifi = null; clients.clear()
        try { app.getSystemService(ConnectivityManager::class.java)?.unregisterNetworkCallback(cb) } catch (_: Exception) { }
    }

    private val base: OkHttpClient by lazy {
        OkHttpClient.Builder().connectTimeout(4, TimeUnit.SECONDS).readTimeout(15, TimeUnit.SECONDS).callTimeout(20, TimeUnit.SECONDS).build()
    }
    private val clients = java.util.concurrent.ConcurrentHashMap<String, OkHttpClient>()
    /** 지금 Wi-Fi 가 있으면 그 네트워크로, 없으면 기본 네트워크로 */
    private fun http(): OkHttpClient {
        val n = wifi ?: return base
        return clients.getOrPut(n.toString()) { base.newBuilder().socketFactory(n.socketFactory).build() }
    }

    // ── PC 찾기 · 페어링 (태블릿 앱과 같은 API) ──

    /** UDP 48100 브로드캐스트 "PCLINK_DISCOVER" → 응답한 PC 들 */
    suspend fun discover(timeoutMs: Int = 1800): List<Pc> = withContext(Dispatchers.IO) {
        val found = LinkedHashMap<String, Pc>()
        try {
            DatagramSocket().use { s ->
                wifi?.bindSocket(s)
                s.broadcast = true; s.soTimeout = 300
                val msg = "PCLINK_DISCOVER".toByteArray()
                s.send(DatagramPacket(msg, msg.size, InetAddress.getByName("255.255.255.255"), 48100))
                val end = System.currentTimeMillis() + timeoutMs
                val buf = ByteArray(2048)
                while (System.currentTimeMillis() < end) {
                    try {
                        val p = DatagramPacket(buf, buf.size); s.receive(p)
                        val o = JSONObject(String(p.data, 0, p.length))
                        if (o.optString("app") != "PcLinkHost") continue
                        val id = o.optString("id")
                        found.putIfAbsent(id, Pc(id, o.optString("name"), p.address.hostAddress ?: continue, o.optInt("port", 48101)))
                    } catch (_: SocketTimeoutException) { }
                }
            }
        } catch (e: Exception) { android.util.Log.w("DeckNowWear", "검색 실패: $e") }
        found.values.toList()
    }

    suspend fun hello(address: String, port: Int): Pc = withContext(Dispatchers.IO) {
        val o = JSONObject(exec(Request.Builder().url("http://$address:$port/api/hello").build()))
        Pc(o.optString("id"), o.optString("name"), address, o.optInt("port", port))
    }

    suspend fun pair(p: Pc, pin: String): Pc = withContext(Dispatchers.IO) {
        val body = JSONObject().put("pin", pin).put("device", deviceName())
        val o = JSONObject(exec(Request.Builder().url("http://${p.address}:${p.port}/api/pair").post(body.toString().toRequestBody(JSON.toMediaType())).build()))
        val alts = o.optJSONArray("addrs")?.let { a -> (0 until a.length()).mapNotNull { a.optJSONObject(it)?.optString("ip")?.takeIf { ip -> ip.isNotBlank() && ip != p.address } } } ?: emptyList()
        Pc(o.optString("id", p.id), o.optString("name", p.name), p.address, p.port, o.getString("token"), alts).also { save(it) }
    }

    fun deviceName(): String = "${Build.MANUFACTURER} ${Build.MODEL} (" + t("시계", "watch") + ")"

    private fun exec(req: Request): String = http().newCall(req).execute().use { r ->
        val text = r.body?.string() ?: ""
        if (!r.isSuccessful) throw ApiError(r.code, runCatching { JSONObject(text).optString("error", text) }.getOrDefault(text).ifBlank { "HTTP ${r.code}" })
        text
    }

    // ── 요청: 방식에 따라 PC 직접 / 폰 경유 (자동이면 직접 먼저) ──

    private fun order(): List<Via> = when (mode) {
        Mode.DIRECT -> listOf(Via.DIRECT)
        Mode.PHONE -> listOf(Via.PHONE)
        Mode.AUTO -> if (pc != null) listOf(Via.DIRECT, Via.PHONE) else listOf(Via.PHONE)
    }
    @Volatile private var lastVia: Via? = null

    suspend fun get(path: String): String = call("GET", path, null)
    suspend fun post(path: String, body: String? = null): String = call("POST", path, body ?: "")
    suspend fun getJson(path: String) = JSONObject(get(path))

    suspend fun call(method: String, path: String, body: String?): String {
        // 지난번에 된 방식을 먼저
        val vias = order().sortedBy { if (it == lastVia) 0 else 1 }
        var last: Exception? = null
        for (v in vias) {
            try {
                val r = if (v == Via.DIRECT) direct(method, path, body) else phone(method, path, body)
                lastVia = v
                return r
            } catch (e: ApiError) { lastVia = v; throw e }
            // 버튼 누르기(POST)는 PC 에 닿지 않은 것이 확실할 때만 다른 길로 다시 보낸다. 답만 못 받은 것이면 두 번 눌린다
            catch (e: Exception) { last = e; if (method != "GET" && !neverSent(e)) break }
        }
        throw (last as? IOException) ?: IOException(last?.message ?: t("연결 안 됨", "Not connected"), last)
    }

    private class NotSent(message: String?, cause: Throwable? = null) : IOException(message, cause)
    private fun neverSent(e: Throwable): Boolean = e is NotSent || e is java.net.ConnectException || e is java.net.NoRouteToHostException || e is java.net.UnknownHostException ||
        (e is SocketTimeoutException && e.message?.startsWith("failed to connect", true) == true)

    private suspend fun direct(method: String, path: String, body: String?): String = withContext(Dispatchers.IO) {
        val p = pc ?: throw NotSent(t("페어링한 PC 가 없습니다", "No paired PC"))
        fun build(addr: String) = Request.Builder().url("http://$addr:${p.port}$path").header("Authorization", "Bearer ${p.token}").apply {
            if (method == "POST") post((body ?: "").toRequestBody(JSON.toMediaType()))
        }.build()
        try { exec(build(p.address)) }
        catch (e: ApiError) { throw e }
        catch (e: IOException) {
            if (method != "GET" && !neverSent(e)) throw e
            // 주소가 바뀌었을 수 있음 (LAN ↔ VPN): 다른 주소 중 같은 PC 가 답하는 곳으로
            val alt = p.alts.firstOrNull { a -> runCatching { hello(a, p.port).id == p.id }.getOrDefault(false) } ?: throw e
            save(p.copy(address = alt, alts = (p.alts - alt) + p.address))
            exec(build(alt))
        }
    }

    // 폰(또는 태블릿)의 DeckNow 앱이 PC 에 대신 요청 (Wear Data Layer · 블루투스로도 됨)
    private var phoneNode: Pair<String, Long>? = null
    private suspend fun phone(method: String, path: String, body: String?): String {
        val node = phoneNode?.takeIf { System.currentTimeMillis() - it.second < 30_000 }?.first ?: run {
            val cap = withTimeout(5000) { Wearable.getCapabilityClient(app).getCapability(RelayWire.PHONE_CAPABILITY, com.google.android.gms.wearable.CapabilityClient.FILTER_REACHABLE).await() }
            val n = cap.nodes.firstOrNull { it.isNearby } ?: cap.nodes.firstOrNull()
                ?: throw NotSent(t("폰의 TapDeck 앱이 연결되어 있지 않습니다", "TapDeck on your phone is not reachable"))
            phoneNode = n.id to System.currentTimeMillis(); n.id
        }
        val bytes = try {
            withTimeout(15_000) { Wearable.getMessageClient(app).sendRequest(node, RelayWire.PATH, RelayWire.request(method, path, body)).await() }
        } catch (e: Exception) { phoneNode = null; throw IOException(t("폰 응답 없음", "Phone did not answer") + ": " + (e.message ?: e.javaClass.simpleName), e) }
        val (code, text) = RelayWire.response(bytes)
        if (code == 0) text.ifBlank { t("폰이 PC 에 연결되어 있지 않습니다", "Your phone is not connected to a PC") }.let { throw if (runCatching { JSONObject(String(bytes)).optString("k") == "nopc" }.getOrDefault(false)) NotSent(it) else IOException(it) }
        if (code !in 200..299) throw ApiError(code, runCatching { JSONObject(text).optString("error", text) }.getOrDefault(text))
        return text
    }

    /** 연결 확인 (/api/info) → status */
    suspend fun check(): Status {
        status = Status.Checking
        val s = try {
            val o = getJson("/api/info")
            Status.Ok(o.optString("name", pc?.name ?: "PC"), o.optString("version"), lastVia ?: Via.DIRECT)
        } catch (e: ApiError) {
            if (e.code == 401) Status.Fail(t("PC 에서 이 시계의 페어링이 지워졌습니다. 다시 페어링하세요", "The PC no longer knows this watch. Pair again"))
            else Status.Fail(e.message ?: "HTTP ${e.code}")
        } catch (e: Exception) {
            Status.Fail(if (pc == null && mode != Mode.PHONE) t("눌러서 PC 를 페어링하세요 (또는 폰 경유)", "Tap to pair a PC (or use your phone)") else e.message ?: t("연결 안 됨", "Not connected"))
        }
        status = s
        return s
    }

    /** 폰 경유가 되는지 (설정 화면 표시용) */
    suspend fun phoneInfo(): String? = try {
        JSONObject(phone("GET", "/api/info", null)).optString("name").ifBlank { "PC" }
    } catch (_: Exception) { null }

    /** 여러 요청을 한꺼번에 (실패한 것은 null) */
    suspend fun <T> all(vararg calls: suspend () -> T): List<T?> = coroutineScope {
        calls.map { c -> async { runCatching { c() }.getOrNull() } }.awaitAll()
    }

}

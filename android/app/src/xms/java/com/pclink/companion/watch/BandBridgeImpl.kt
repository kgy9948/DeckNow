package com.pclink.companion.watch

import android.content.Context
import android.content.pm.PackageManager
import android.os.Handler
import android.os.Looper
import android.util.Log
import android.widget.Toast
import com.xiaomi.xms.wearable.Wearable
import com.xiaomi.xms.wearable.auth.Permission
import com.xiaomi.xms.wearable.message.OnMessageReceivedListener
import com.xiaomi.xms.wearable.service.OnServiceConnectionListener
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.launch
import org.json.JSONObject

/**
 * 밴드 ↔ 폰: Mi Fitness (com.mi.health) 를 거치는 Xiaomi interconnect.
 * 밴드가 보냄 {id, m, p, b} → WatchRelay.handle → 밴드로 {id, c, b}.
 * 밴드 앱과 이 앱의 패키지 이름 · 서명이 같아야 한다 (밴드 rpk 는 DeckNow 키로 서명).
 * 이 앱이 떠 있는 동안만 동작 (Mi Fitness 가 앱을 깨우지 않음).
 */
object BandBridgeImpl {
    private const val TAG = "DeckNowBand"
    private val main = Handler(Looper.getMainLooper())
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private lateinit var app: Context
    private var started = false
    private val listening = mutableSetOf<String>()
    private var toasted = false
    private var asked = mutableSetOf<String>()

    @JvmStatic
    fun start(ctx: Context) {
        if (started) { connect(); return }
        app = ctx.applicationContext
        // Mi Fitness / Xiaomi Wear 가 없으면 (태블릿 · 다른 폰) 아무 것도 안 함
        if (listOf("com.mi.health", "com.xiaomi.wearable").none { installed(it) }) { set("no Mi Fitness"); return }
        started = true
        Wearable.getServiceApi(app).registerServiceConnectionListener(object : OnServiceConnectionListener {
            override fun onServiceConnected() { Log.i(TAG, "Mi Fitness service connected"); connect() }
            override fun onServiceDisconnected() { set("Mi Fitness disconnected"); synchronized(listening) { listening.clear() }; retry(15_000) }
        })
        connect()
    }

    private fun installed(pkg: String) = try { app.packageManager.getPackageInfo(pkg, 0); true } catch (_: PackageManager.NameNotFoundException) { false }

    private fun set(s: String) { BandBridge.status = s; Log.i(TAG, s) }

    private var pending = false
    private fun retry(ms: Long) {
        if (pending) return
        pending = true
        main.postDelayed({ pending = false; connect() }, ms)
    }

    private fun connect() {
        Wearable.getNodeApi(app).connectedNodes
            .addOnSuccessListener { nodes ->
                if (nodes.isNullOrEmpty()) { set("no band connected"); retry(20_000); return@addOnSuccessListener }
                for (n in nodes) listen(n.id, n.name ?: n.id)
            }
            .addOnFailureListener { set("nodes failed: ${it.message}"); retry(20_000) }
    }

    private fun listen(nodeId: String, name: String) {
        if (synchronized(listening) { nodeId in listening }) return
        val auth = Wearable.getAuthApi(app)
        auth.checkPermissions(nodeId, arrayOf(Permission.DEVICE_MANAGER))
            .addOnSuccessListener { granted ->
                if (granted.isNotEmpty() && granted[0]) addListener(nodeId, name)
                else if (asked.add(nodeId)) {
                    set("asking permission on $name")
                    // Mi Fitness 가 허용 창을 띄움 (한 번)
                    auth.requestPermission(nodeId, Permission.DEVICE_MANAGER)
                        .addOnSuccessListener { addListener(nodeId, name) }
                        .addOnFailureListener { set("permission refused: ${it.message}"); retry(30_000) }
                } else { set("permission not granted"); addListener(nodeId, name) }
            }
            .addOnFailureListener { set("permission check failed: ${it.message}"); addListener(nodeId, name) }
    }

    private fun addListener(nodeId: String, name: String) {
        val msg = Wearable.getMessageApi(app)
        msg.addListener(nodeId, OnMessageReceivedListener { did, bytes -> onMessage(did ?: nodeId, bytes) })
            .addOnSuccessListener {
                synchronized(listening) { listening += nodeId }
                set("listening: $name")
                if (!toasted) { toasted = true; main.post { Toast.makeText(app, "DeckNow ↔ $name", Toast.LENGTH_SHORT).show() } }
            }
            .addOnFailureListener { set("listen failed: ${it.message}"); retry(20_000) }
    }

    private fun onMessage(nodeId: String, bytes: ByteArray) {
        scope.launch {
            val id = runCatching { JSONObject(String(bytes)).opt("id") }.getOrNull()
            val out = try {
                JSONObject(String(WatchRelay.handle(app, bytes)))
            } catch (e: Exception) {
                JSONObject().put("c", 0).put("b", e.message ?: "relay error")
            }
            if (id != null) out.put("id", id)
            Wearable.getMessageApi(app).sendMessage(nodeId, out.toString().toByteArray())
                .addOnFailureListener { Log.w(TAG, "reply failed: ${it.message}") }
        }
    }
}

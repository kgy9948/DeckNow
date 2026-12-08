package com.pclink.companion.watch

import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.ServiceConnection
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
 * 밴드 ↔ 폰: Mi Fitness (com.mi.health · com.xiaomi.wearable) 또는 Notify for Xiaomi (com.mc.xiaomi1) 를 거치는 Xiaomi interconnect.
 * 두 앱 모두 같은 XMS_WEARABLE_SERVICE 를 연다. Xiaomi AAR 은 Mi Fitness 에만 붙으므로, Mi Fitness 가 없고 Notify 가 있으면
 * bindNotify() 가 AAR 의 연결 객체(com.xiaomi.xms.wearable.d)를 Notify 서비스에 대신 붙인다 (Notify 의 SDK 도 이 클래스만 다름).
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
    private val MI_FITNESS = listOf("com.mi.health", "com.xiaomi.wearable")
    private val NOTIFY = listOf("com.mc.xiaomi1", "com.mc.xiaomi1.huawei")
    /** 밴드와 이어 주는 폰 앱: Mi Fitness 패키지 이름, Notify 패키지 이름, 또는 null */
    @Volatile var hostPkg: String? = null; private set
    private val hostName get() = if (hostPkg in NOTIFY) "Notify" else "Mi Fitness"

    @JvmStatic
    fun start(ctx: Context) {
        if (started) { connect(); return }
        app = ctx.applicationContext
        // Mi Fitness 가 먼저, 없으면 Notify for Xiaomi. 둘 다 없으면 (태블릿 · 다른 폰) 아무 것도 안 함
        hostPkg = MI_FITNESS.firstOrNull { hasService(it) } ?: NOTIFY.firstOrNull { hasService(it) }
            ?: (MI_FITNESS + NOTIFY).firstOrNull { installed(it) }
        if (hostPkg == null) { set("no Mi Fitness / Notify"); return }
        started = true
        Log.i(TAG, "band host: $hostPkg")
        bindNotify()
        Wearable.getServiceApi(app).registerServiceConnectionListener(object : OnServiceConnectionListener {
            override fun onServiceConnected() { Log.i(TAG, "$hostName service connected"); connect() }
            override fun onServiceDisconnected() { set("$hostName disconnected"); synchronized(listening) { listening.clear() }; retry(15_000) }
        })
        connect()
    }

    private fun service(pkg: String) = Intent("com.xiaomi.wearable.XMS_WEARABLE_SERVICE").setPackage(pkg)
    private fun hasService(pkg: String) = try { app.packageManager.resolveService(service(pkg), 0) != null } catch (_: Exception) { false }

    /**
     * Notify 일 때: AAR 의 연결 객체 d (public 필드: c = Context, d = 묶는 중/묶임, f = 서비스, i = ServiceConnection)를
     * Notify 의 서비스에 묶는다. 먼저 d = true 로 두면 AAR 은 Mi Fitness 에 묶으려 하지 않는다. 연결이 끊기면 AAR 이 d 를
     * false 로 되돌리므로 connect() 마다 다시 부른다. proguard-rules.pro 가 이 클래스 이름을 지킨다.
     */
    private fun bindNotify() {
        val pkg = hostPkg ?: return
        if (pkg !in NOTIFY) return
        try {
            val cls = Class.forName("com.xiaomi.xms.wearable.d")
            val inst = cls.getMethod("a", Context::class.java).invoke(null, app)
            if (cls.getField("f").get(inst) != null || cls.getField("d").getBoolean(inst)) return
            val conn = cls.getField("i").get(inst) as ServiceConnection
            val ok = app.bindService(service(pkg), conn, Context.BIND_AUTO_CREATE)
            cls.getField("d").setBoolean(inst, ok)
            if (!ok) set("Notify service not found ($pkg)")
        } catch (e: Exception) { set("Notify bind failed: ${e.javaClass.simpleName} ${e.message ?: ""}") }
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
        bindNotify()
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
                    // Mi Fitness / Notify 가 허용 창을 띄움 (한 번)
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

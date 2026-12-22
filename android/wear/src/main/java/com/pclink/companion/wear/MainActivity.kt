package com.pclink.companion.wear

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        Conn.init(this)
        // 개발용 (debug 빌드만): adb shell am start -n com.pclink.companion/com.pclink.companion.wear.MainActivity --es route media
        val route = if (BuildConfig.DEBUG) intent?.getStringExtra("route") else null
        setContent { WearApp(startRoute = route) }
        NowBoot.play(this, savedInstanceState, true)
    }

    override fun onStart() { super.onStart(); Conn.acquireWifi() }
    override fun onStop() { Conn.releaseWifi(); super.onStop() }
}

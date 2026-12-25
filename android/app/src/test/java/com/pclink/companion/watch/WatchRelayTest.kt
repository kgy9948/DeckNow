package com.pclink.companion.watch

import org.junit.Assert.*
import org.junit.Test

class WatchRelayTest {
    @Test fun allowsOnlyWatchApis() {
        assertTrue(WatchRelay.allowed("GET", "/api/info", null))
        assertFalse(WatchRelay.allowed("POST", "/api/deck/run/%2e%2e/%2E%2E/power/shutdown", ""))
        assertTrue(WatchRelay.allowed("GET", "/api/deck?device=Pixel%20Watch", null))
        assertTrue(WatchRelay.allowed("POST", "/api/deck/run/b1?part=press", ""))
        assertTrue(WatchRelay.allowed("POST", "/api/media/playpause", ""))
        assertTrue(WatchRelay.allowed("POST", "/api/volume?level=40", ""))
        assertTrue(WatchRelay.allowed("POST", "/api/action", """{"type":"replay","op":"save"}"""))
        assertFalse(WatchRelay.allowed("POST", "/api/action", """{"type":"command","cmd":"del"}"""))
        assertFalse(WatchRelay.allowed("POST", "/api/power/shutdown", ""))
        assertFalse(WatchRelay.allowed("GET", "/api/files/get?box=inbox&name=x", null))
        assertFalse(WatchRelay.allowed("POST", "/api/media/../files/delete", ""))
        assertFalse(WatchRelay.allowed("PUT", "/api/deck", "{}"))
    }

    @Test fun slimDeckDropsImages() {
        val s = WatchRelay.slimDeck("""{"pages":[{"buttons":[{"id":"a","image":"data:image/png;base64,AAAA","label":"x"}]}]}""")
        assertFalse(s.contains("image")); assertTrue(s.contains("\"label\":\"x\""))
    }
}

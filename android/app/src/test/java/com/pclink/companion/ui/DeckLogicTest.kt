package com.pclink.companion.ui

import androidx.compose.ui.geometry.Offset
import org.json.JSONObject
import org.junit.Assert.*
import org.junit.Test
import java.io.File
import java.util.Calendar

class DeckLogicTest {
    private fun at(s: String) = Calendar.getInstance().apply { clear(); val (d, t) = s.split('T'); val x = d.split('-').map { it.toInt() }; val y = t.split(':').map { it.toInt() }; set(x[0], x[1] - 1, x[2], y[0], y[1]) }

    /** PC 의 DeckRules.cs 와 같은 표 */
    @Test fun rulesMatchThePc() {
        val t = JSONObject(File("../../tests/rules.json").readText())
        t.getJSONArray("cases").objects().forEachIndexed { i, c ->
            val h = DeckRules.pick(t.getJSONObject("deck"), c.getString("exe"), at(c.getString("at")), c.getString("device"))
            assertEquals("case $i", if (c.isNull("hit")) null else c.getString("hit"), h?.key); assertEquals("page $i", c.str("page"), h?.page)
        }
    }
    @Test fun oldDecksHaveNoRules() { assertFalse(DeckRules.uses(JSONObject("""{"pages":[{"id":"a"}]}"""))); assertTrue(DeckRules.uses(JSONObject("""{"autoSwitch":true}"""))) }

    @Test fun flowsAreToldFromMacros() {
        assertFalse(isFlow(JSONObject("""{"type":"macro","steps":[{"type":"delay","ms":5},{"type":"text"}]}""")))
        assertTrue(isFlow(JSONObject("""{"type":"macro","steps":[{"type":"macro","steps":[{"type":"if"}]}]}""")))
        assertTrue(isFlow(JSONObject("""{"type":"command","cmd":"x","wait":true}"""))); assertFalse(isFlow(null))
    }

    /** 폰에 칸이 없는 동작 · 칸을 다시 열었다 저장해도 그대로 */
    @Test fun editingKeepsWhatItDoesNotKnow() {
        for (s in listOf("""{"type":"sound","file":"a.mp3","volume":50}""", """{"type":"mic","mute":"on"}""", """{"type":"app_volume","app":"discord","mute":"toggle"}""", """{"type":"obs","action":"scene","scene":"Game"}""", """{"type":"command","cmd":"dir","wait":true}""", """{"type":"something_new","x":1}"""))
            assertEquals(JSONObject(s).toString(), ActionState(JSONObject(s)).build().first.toString())
    }

    /** 1.9.2: 음소거 끄기/켜기가 '전환' 으로 바뀌지 않고, 종류를 바꿔도 앞 종류의 값이 따라오지 않는다 */
    @Test fun editingDoesNotChangeTheAction() {
        for (s in listOf("""{"type":"volume","mute":"on"}""", """{"type":"volume","mute":"off"}""", """{"type":"renow_mixer","channel":"mic","mute":"on"}""", """{"type":"volume","delta":-5}""", """{"type":"key","key":"a","state":"down"}""", """{"type":"replay","op":"short","seconds":30}"""))
            assertEquals(JSONObject(s).toString(), ActionState(JSONObject(s)).build().first.toString())
        val st = ActionState(JSONObject("""{"type":"window","op":"close","app":"chrome"}"""))
        st.pick("replay"); assertEquals("save", st.build().first!!.getString("op"))
        st.pick("power"); assertEquals("lock", st.build().first!!.getString("action"))
        st.pick("window"); assertEquals("""close chrome""", st.build().first!!.let { it.getString("op") + " " + it.getString("app") })
        val m = ActionState(JSONObject("""{"type":"launch_multi","from":"path","apps":[{"path":"C:\\a.exe","args":"-x","cwd":"C:\\w","name":"A"},{"path":"b.exe"}]}""")).build().first!!.getJSONArray("apps")
        assertEquals("C:\\w A -x", m.getJSONObject(0).let { it.optString("cwd") + " " + it.optString("name") + " " + it.optString("args") })
    }
    @Test fun changesAreNoticed() { val a = ActionState(JSONObject("""{"type":"hotkey","keys":"f5"}""")); val s = a.sig(); a.fields["from"] = "path"; assertEquals(s, a.sig()); a.fields["keys"] = "f6"; assertNotEquals(s, a.sig()) }

    @Test fun longMacrosRunOn() {
        assertFalse(runsOn(JSONObject("""{"type":"macro","steps":[{"type":"delay","ms":500}]}"""))); assertTrue(runsOn(JSONObject("""{"type":"macro","steps":[{"type":"delay","ms":60000}]}""")))
    }

    @Test fun deckFileSurvivesACutWrite() {
        val f = File(kotlin.io.path.createTempDirectory("td").toFile(), "d.json"); val good = { s: String -> JSONObject(s).getJSONArray("pages"); Unit }
        assertNull(DeckFile.read(f, good)); DeckFile.write(f, """{"pages":[],"v":1}"""); DeckFile.write(f, """{"pages":[],"v":2}"""); assertTrue(DeckFile.read(f, good)!!.contains("2"))
        f.writeText("{\"pages\":["); assertTrue(DeckFile.read(f, good)!!.contains("2")); f.parentFile!!.deleteRecursively()
        val i = DeckSaver.Item("h|p", "/api/deck?x", "{}", 7); assertEquals(i, DeckSaver.Item.from(i.json()))
    }
    /** 답만 못 받은 요청을 다시 보내면 버튼이 두 번 눌린다 */
    @Test fun onlyUnsentRequestsAreRepeated() {
        val c = com.pclink.companion.net.PcClient
        assertTrue(c.neverSent(java.net.ConnectException("x"))); assertTrue(c.neverSent(java.net.SocketTimeoutException("failed to connect to /1.2.3.4 (port 1) after 4000ms")))
        assertFalse(c.neverSent(java.net.SocketTimeoutException("timeout"))); assertFalse(c.neverSent(java.io.IOException("unexpected end of stream")))
    }

    @Test fun tapInsideAPiece() {
        assertEquals(Offset(0.5f, 0.5f), DeckLive.fit(Offset(0.5f, 0.5f), 2f)); assertEquals(0f, DeckLive.fit(Offset(0.5f, 0.25f), 2f).y, 0.001f); assertEquals(1f, DeckLive.fit(Offset(0.5f, 0.9f), 2f).y, 0.001f)
        assertEquals(0.5f, DeckLive.fit(Offset(0.5f, 0.1f), 0.5f).x, 0.001f); assertEquals(0f, DeckLive.fit(Offset(0.2f, 0.1f), 0.5f).x, 0.001f)
    }

    @Test fun pressLevels() {
        val b = JSONObject("""{"longAction":{},"deepAction":{}}"""); val only = JSONObject("""{"longAction":{}}""")
        fun time(ms: Long, x: JSONObject = b) = PressSplit.level(x, ms, 500, 0.5f, 0f, 0f)
        assertEquals(0, time(499)); assertEquals(1, time(500)); assertEquals(2, time(1250)); assertEquals(1, time(5000, only))
        fun force(f: Float) = PressSplit.level(b, 9000, 500, f, 0.2f, 0.8f)
        assertEquals(0, force(0.3f)); assertEquals(1, force(0.55f)); assertEquals(2, force(0.8f))
    }

    @Test fun tilt() {
        assertEquals(50, Tilt.slider(50, 3f)); assertEquals(72, Tilt.slider(50, 14f)); assertEquals(28, Tilt.slider(50, -14f)); assertEquals(100, Tilt.slider(90, 80f))
        assertEquals(0, Tilt.steps(11f)); assertEquals(1, Tilt.steps(12.5f)); assertEquals(-2, Tilt.steps(-21f))
        assertEquals(0f, Tilt.roll(0f, 6.9f, 6.9f, 0), 0.01f); assertEquals(30f, Tilt.roll(-4.9f, 0f, 8.5f, 0), 0.3f)   // 오른쪽이 내려감
        assertEquals(30f, Tilt.roll(0f, 4.9f, 8.5f, 1), 0.3f); assertEquals(30f, Tilt.roll(0f, -4.9f, 8.5f, 3), 0.3f)
    }

    @Test fun phoneHistory() {
        val dir = File.createTempFile("deck", "").apply { delete() }; DeckHist.dir = dir
        fun d(l: String, on: Boolean = false) = JSONObject("""{"pages":[{"id":"p","buttons":[{"id":"1","label":"$l","kind":"toggle","state":$on}]}]}""").toString()
        fun label(s: String?) = JSONObject(s!!).getJSONArray("pages").getJSONObject(0).getJSONArray("buttons").getJSONObject(0).let { it.getString("label") + it.getBoolean("state") }
        DeckHist.edited("local", null, d("a")); assertNull(DeckHist.step("local", d("a"), false))
        DeckHist.edited("local", d("a"), d("b")); DeckHist.edited("local", d("b"), d("b", true)); DeckHist.edited("local", d("b", true), d("c", true))
        assertEquals(2, DeckHist.list("local").size)
        val u = DeckHist.step("local", d("c", true), false); assertEquals("btrue", label(u))
        assertEquals("atrue", label(DeckHist.step("local", u!!, false))); assertEquals("btrue", label(DeckHist.step("local", d("a", true), true)))
        for (i in 0..40) DeckHist.edited("local", d("x$i"), d("x${i + 1}"))
        assertEquals(20, dir.listFiles()!!.size); dir.deleteRecursively()
    }
}

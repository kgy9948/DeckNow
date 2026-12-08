package com.pclink.companion.wear

import org.junit.Assert.*
import org.junit.Test

class DeckParseTest {
    private val deck = """
    {"pages":[
      {"id":"main","name":"Main","buttons":[
        {"id":"b1","label":"Replay","icon":"replay","color":"#E5484D","action":{"type":"replay","op":"save"}},
        {"id":"t1","kind":"toggle","label":"Mic on","onLabel":"Mic off","onIcon":"mic","icon":"micon","state":true,"action":{"type":"hotkey","keys":"ctrl+m"}},
        {"id":"f1","kind":"folder","label":"Apps","page":"apps"},
        {"id":"s1","kind":"slider","label":"Vol","slider":{"target":"volume"}},
        {"id":"d1","kind":"dial","label":"Dial","left":{"type":"media","action":"prev"}},
        {"id":"d2","kind":"dial","label":"Dial2","press":{"type":"media","action":"playpause"}},
        {"id":"e1","kind":"empty","label":""},
        {"id":"n1","label":"Unset"}
      ]},
      {"id":"apps","name":"Apps","buttons":[
        {"id":"bk","label":"Back","icon":"back","action":{"type":"page"}}
      ]}
    ]}"""

    @Test fun parsesWatchButtons() {
        val pages = DeckParse.pages(deck)
        assertEquals(2, pages.size)
        val ids = pages[0].buttons.map { it.id }
        assertEquals(listOf("b1", "t1", "f1", "d2"), ids)
        val tog = pages[0].buttons[1]
        assertTrue(tog.on); assertEquals("Mic off", tog.label); assertEquals("mic", tog.icon)
        assertEquals("apps", pages[0].buttons[2].page)
        assertEquals("press", pages[0].buttons[3].part)
        val back = pages[1].buttons[0]
        assertEquals("page", back.kind); assertNull(back.page)
    }

    @Test fun countsTabletOnly() {
        // slider + dial without press + button without action (empty is not counted)
        assertEquals(3, DeckParse.hiddenCount(deck))
    }

    @Test fun colors() {
        assertEquals(0xFFE5484D, parseColor("#E5484D"))
        assertEquals(0xFF3E63DD, parseColor("nope"))
        assertTrue(isLight(parseColor("#FFFFFF"))); assertFalse(isLight(parseColor("#111116")))
        assertEquals("airhorn", soundTitle("airhorn.mp3"))
    }

    @Test fun relayWire() {
        val req = String(RelayWire.request("POST", "/api/media/next", ""))
        assertTrue(req.contains("\"p\":\"/api/media/next\""))
        assertEquals(200 to "{}", RelayWire.response("""{"c":200,"b":"{}"}""".toByteArray()))
    }
}

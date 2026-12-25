package com.pclink.companion.ui

import org.json.JSONArray
import org.json.JSONObject
import java.io.File

/**
 * 폰이 지키는 되돌리기 기록: 이 기기에만 저장한 덱(파일로 남아 앱을 다시 켜도 됨)과, 기록이 없는 예전 PC 의 덱(앱이 켜져 있는 동안만).
 * 1.9 이상의 PC 에 있는 덱은 PC 가 기록한다.
 */
object DeckHist {
    lateinit var dir: File
    class Item(val at: Long, val deck: String)
    private const val KEEP = 20
    private val undo = HashMap<String, ArrayList<Item>>()
    private val redo = HashMap<String, ArrayList<Item>>()

    private fun stack(key: String): ArrayList<Item> = undo.getOrPut(key) {
        ArrayList<Item>().also { l ->
            if (key == "local") dir.listFiles()?.filter { it.name.endsWith(".json") }?.sortedBy { it.name }?.forEach { f -> try { l.add(Item(f.name.removeSuffix(".json").toLong(), f.readText())) } catch (_: Exception) {} }
        }
    }
    private fun push(key: String, deck: String) {
        val s = stack(key); val it = Item(maxOf(System.currentTimeMillis(), (s.lastOrNull()?.at ?: 0) + 1), deck); s.add(it)
        if (key == "local") try { dir.mkdirs(); File(dir, "${it.at}.json").writeText(deck) } catch (_: Exception) {}
        while (s.size > KEEP) drop(key, s.removeAt(0))
    }
    private fun drop(key: String, i: Item) { if (key == "local") File(dir, "${i.at}.json").delete() }

    @Synchronized fun edited(key: String, before: String?, after: String) {
        if (before == null || plain(before) == plain(after)) return
        push(key, before); redo.remove(key)
    }
    @Synchronized fun step(key: String, now: String, again: Boolean): String? {
        val s = stack(key); val r = redo.getOrPut(key) { ArrayList() }
        val it = (if (again) r else s).removeLastOrNullCompat() ?: return null
        if (again) push(key, now) else { drop(key, it); r.add(Item(System.currentTimeMillis(), now)) }
        return keepStates(it.deck, now)
    }
    @Synchronized fun list(key: String): List<Item> = stack(key).reversedCopy()
    @Synchronized fun canRedo(key: String) = redo[key]?.isNotEmpty() == true

    // ArrayList.removeLast 는 Android 15 아래에서 튕길 수 있어 직접
    private fun <T> ArrayList<T>.removeLastOrNullCompat(): T? = if (isEmpty()) null else removeAt(size - 1)
    private fun <T> ArrayList<T>.reversedCopy(): List<T> = ArrayList(this).also { java.util.Collections.reverse(it) }

    private fun eachButton(d: JSONObject, f: (JSONObject) -> Unit) = d.optJSONArray("pages")?.objects()?.forEach { p -> (p.optJSONArray("buttons") ?: JSONArray()).objects().forEach(f) }
    /** 켜기/끄기의 지금 상태는 편집으로 치지 않는다 */
    private fun plain(s: String): String = try { JSONObject(s).also { d -> eachButton(d) { it.remove("state") } }.toString() } catch (_: Exception) { s }
    fun keepStates(old: String, now: String): String = try {
        val st = HashMap<String, Any>(); eachButton(JSONObject(now)) { b -> b.opt("state")?.let { st[b.optString("id")] = it } }
        JSONObject(old).also { d -> eachButton(d) { b -> st[b.optString("id")]?.let { b.put("state", it) } } }.toString()
    } catch (_: Exception) { old }
}

package com.pclink.companion.ui

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.ImageDecoder
import android.net.Uri
import android.os.Build
import android.util.Base64
import android.util.LruCache
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import org.json.JSONArray
import org.json.JSONObject
import java.io.ByteArrayOutputStream

/** 아이콘: 키(덱 파일에 저장) · 그림 · 한글 이름(검색용). PC 덱 편집기의 목록과 같은 키를 쓴다. */
data class DeckIcon(val key: String, val icon: ImageVector, val ko: String)

@Suppress("DEPRECATION")
val DeckIconList: List<DeckIcon> = listOf(
    DeckIcon("bolt", Icons.Filled.Bolt, "번개 기본"), DeckIcon("replay", Icons.Filled.FiberManualRecord, "리플레이 녹화 저장"), DeckIcon("timer", Icons.Filled.Timer, "타이머 초"),
    DeckIcon("screenshot", Icons.Filled.Screenshot, "스크린샷 캡처"), DeckIcon("monitor", Icons.Filled.MonitorHeart, "작업 관리자 모니터"), DeckIcon("display", Icons.Filled.Monitor, "모니터 화면"),
    DeckIcon("desktop", Icons.Filled.DesktopWindows, "바탕 화면"), DeckIcon("prev", Icons.Filled.SkipPrevious, "이전"), DeckIcon("play", Icons.Filled.PlayArrow, "재생"),
    DeckIcon("pause", Icons.Filled.Pause, "일시정지"), DeckIcon("next", Icons.Filled.SkipNext, "다음"), DeckIcon("stop", Icons.Filled.Stop, "정지"),
    DeckIcon("mute", Icons.Filled.VolumeOff, "음소거 소리"), DeckIcon("volup", Icons.Filled.VolumeUp, "볼륨 올리기 소리"), DeckIcon("voldown", Icons.Filled.VolumeDown, "볼륨 내리기 소리"),
    DeckIcon("mic", Icons.Filled.MicOff, "마이크 끄기"), DeckIcon("micon", Icons.Filled.Mic, "마이크 켜기"), DeckIcon("headset", Icons.Filled.Headset, "헤드셋"),
    DeckIcon("speaker", Icons.Filled.Speaker, "스피커"), DeckIcon("calc", Icons.Filled.Calculate, "계산기"), DeckIcon("web", Icons.Filled.Language, "웹 인터넷 브라우저"),
    DeckIcon("copy", Icons.Filled.ContentCopy, "복사"), DeckIcon("paste", Icons.Filled.ContentPaste, "붙여넣기"), DeckIcon("cut", Icons.Filled.ContentCut, "잘라내기"),
    DeckIcon("lock", Icons.Filled.Lock, "잠금"), DeckIcon("unlock", Icons.Filled.LockOpen, "잠금 해제"), DeckIcon("windows", Icons.Filled.Tab, "창 전환 탭"),
    DeckIcon("undo", Icons.Filled.Undo, "실행 취소"), DeckIcon("redo", Icons.Filled.Redo, "다시 실행"), DeckIcon("save", Icons.Filled.Save, "저장"),
    DeckIcon("macro", Icons.Filled.AutoAwesome, "매크로 자동"), DeckIcon("folder", Icons.Filled.Folder, "폴더"), DeckIcon("folderopen", Icons.Filled.FolderOpen, "폴더 열기"),
    DeckIcon("game", Icons.Filled.SportsEsports, "게임 패드"), DeckIcon("music", Icons.Filled.MusicNote, "음악"), DeckIcon("chat", Icons.Filled.Chat, "채팅 메시지"),
    DeckIcon("power", Icons.Filled.PowerSettingsNew, "전원 끄기"), DeckIcon("restart", Icons.Filled.RestartAlt, "다시 시작 재부팅"), DeckIcon("sleep", Icons.Filled.Bedtime, "절전 잠자기"),
    DeckIcon("star", Icons.Filled.Star, "별 즐겨찾기"), DeckIcon("heart", Icons.Filled.Favorite, "하트 좋아요"), DeckIcon("camera", Icons.Filled.Videocam, "카메라 영상"),
    DeckIcon("photo", Icons.Filled.PhotoCamera, "사진"), DeckIcon("keyboard", Icons.Filled.Keyboard, "키보드"), DeckIcon("mouse", Icons.Filled.Mouse, "마우스"),
    DeckIcon("home", Icons.Filled.Home, "홈 집"), DeckIcon("search", Icons.Filled.Search, "검색"), DeckIcon("settings", Icons.Filled.Settings, "설정"),
    DeckIcon("terminal", Icons.Filled.Terminal, "터미널 명령"), DeckIcon("code", Icons.Filled.Code, "코드 개발"), DeckIcon("bug", Icons.Filled.BugReport, "버그 디버그"),
    DeckIcon("cloud", Icons.Filled.Cloud, "클라우드"), DeckIcon("download", Icons.Filled.Download, "다운로드"), DeckIcon("upload", Icons.Filled.Upload, "업로드"),
    DeckIcon("mail", Icons.Filled.Mail, "메일"), DeckIcon("phone", Icons.Filled.Phone, "전화"), DeckIcon("calendar", Icons.Filled.CalendarMonth, "달력 일정"),
    DeckIcon("clock", Icons.Filled.Schedule, "시계 시간"), DeckIcon("alarm", Icons.Filled.Alarm, "알람"), DeckIcon("light", Icons.Filled.LightMode, "밝게 라이트"),
    DeckIcon("dark", Icons.Filled.DarkMode, "어둡게 다크"), DeckIcon("brightness", Icons.Filled.Brightness6, "밝기"), DeckIcon("wifi", Icons.Filled.Wifi, "와이파이"),
    DeckIcon("bluetooth", Icons.Filled.Bluetooth, "블루투스"), DeckIcon("battery", Icons.Filled.BatteryFull, "배터리"), DeckIcon("print", Icons.Filled.Print, "인쇄"),
    DeckIcon("share", Icons.Filled.Share, "공유"), DeckIcon("link", Icons.Filled.Link, "링크"), DeckIcon("edit", Icons.Filled.Edit, "편집 연필"),
    DeckIcon("delete", Icons.Filled.Delete, "삭제 휴지통"), DeckIcon("add", Icons.Filled.Add, "추가 더하기"), DeckIcon("remove", Icons.Filled.Remove, "빼기"),
    DeckIcon("check", Icons.Filled.Check, "확인 체크"), DeckIcon("close", Icons.Filled.Close, "닫기"), DeckIcon("refresh", Icons.Filled.Refresh, "새로고침"),
    DeckIcon("up", Icons.Filled.ArrowUpward, "위 화살표"), DeckIcon("down", Icons.Filled.ArrowDownward, "아래 화살표"), DeckIcon("left", Icons.Filled.ArrowBack, "왼쪽 화살표"),
    DeckIcon("right", Icons.Filled.ArrowForward, "오른쪽 화살표"), DeckIcon("fullscreen", Icons.Filled.Fullscreen, "전체 화면"), DeckIcon("zoomin", Icons.Filled.ZoomIn, "확대"),
    DeckIcon("zoomout", Icons.Filled.ZoomOut, "축소"), DeckIcon("record", Icons.Filled.RadioButtonChecked, "녹화"), DeckIcon("live", Icons.Filled.LiveTv, "라이브 방송"),
    DeckIcon("stream", Icons.Filled.Cast, "스트리밍 송출"), DeckIcon("discord", Icons.Filled.Forum, "디스코드 커뮤니티"), DeckIcon("youtube", Icons.Filled.SmartDisplay, "유튜브 동영상"),
    DeckIcon("spotify", Icons.Filled.LibraryMusic, "스포티파이 음악 목록"), DeckIcon("steam", Icons.Filled.VideogameAsset, "스팀 게임"), DeckIcon("twitch", Icons.Filled.Podcasts, "트위치 방송"),
    DeckIcon("obs", Icons.Filled.VideoCameraFront, "OBS 방송 카메라"), DeckIcon("document", Icons.Filled.Description, "문서"), DeckIcon("note", Icons.Filled.StickyNote2, "메모"),
    DeckIcon("chart", Icons.Filled.BarChart, "차트 그래프"), DeckIcon("cpu", Icons.Filled.Memory, "CPU 칩"), DeckIcon("memory", Icons.Filled.DeveloperBoard, "메모리 보드"),
    DeckIcon("storage", Icons.Filled.Storage, "저장소 디스크"), DeckIcon("fire", Icons.Filled.LocalFireDepartment, "불 핫"), DeckIcon("rocket", Icons.Filled.RocketLaunch, "로켓 시작"),
    DeckIcon("flag", Icons.Filled.Flag, "깃발"), DeckIcon("pin", Icons.Filled.PushPin, "고정 핀"), DeckIcon("bookmark", Icons.Filled.Bookmark, "북마크"),
    DeckIcon("tag", Icons.Filled.Sell, "태그"), DeckIcon("gift", Icons.Filled.CardGiftcard, "선물"), DeckIcon("shop", Icons.Filled.ShoppingCart, "쇼핑 장바구니"),
    DeckIcon("car", Icons.Filled.DirectionsCar, "자동차"), DeckIcon("travel", Icons.Filled.Flight, "여행 비행기"), DeckIcon("coffee", Icons.Filled.Coffee, "커피"),
    DeckIcon("food", Icons.Filled.Restaurant, "음식 식당"), DeckIcon("pets", Icons.Filled.Pets, "반려동물"), DeckIcon("sports", Icons.Filled.SportsSoccer, "스포츠 축구"),
    DeckIcon("fitness", Icons.Filled.FitnessCenter, "운동 헬스"), DeckIcon("person", Icons.Filled.Person, "사람"), DeckIcon("group", Icons.Filled.Group, "그룹 사람들"),
    DeckIcon("smile", Icons.Filled.EmojiEmotions, "웃음 이모지"), DeckIcon("translate", Icons.Filled.Translate, "번역"), DeckIcon("dictionary", Icons.Filled.MenuBook, "사전 책"),
    DeckIcon("school", Icons.Filled.School, "학교 공부"), DeckIcon("work", Icons.Filled.Work, "일 업무"), DeckIcon("money", Icons.Filled.Payments, "돈 결제"),
    DeckIcon("key", Icons.Filled.Key, "열쇠"), DeckIcon("shield", Icons.Filled.Shield, "보안 방패"), DeckIcon("eye", Icons.Filled.Visibility, "보기 눈"),
    DeckIcon("eyeoff", Icons.Filled.VisibilityOff, "숨기기"), DeckIcon("back", Icons.Filled.ArrowBackIosNew, "뒤로"), DeckIcon("apps", Icons.Filled.Apps, "앱"),
    DeckIcon("grid", Icons.Filled.GridView, "격자"), DeckIcon("list", Icons.Filled.List, "목록"), DeckIcon("dial", Icons.Filled.Tune, "다이얼 조절"),
    DeckIcon("toggle", Icons.Filled.ToggleOn, "스위치 켜기 끄기")
)
val DeckIcons: Map<String, ImageVector> = DeckIconList.associate { it.key to it.icon }

val DeckColors = listOf(
    "#E5484D", "#F76B15", "#FFC53D", "#F5D90A", "#99D52A", "#3DD68C", "#12A594", "#0090FF", "#3E63DD", "#5865F2", "#6E56CF", "#8E4EC6",
    "#AB4ABA", "#D6409F", "#E54666", "#A18072", "#8E8C99", "#5B5B66", "#2C2C36", "#111116", "#FFFFFF", "#1DB954", "#FF0000", "#9146FF"
)

val ActionTypes = linkedMapOf(
    "hotkey" to "단축키", "text" to "글자 입력", "key" to "키 하나", "launch" to "프로그램 실행", "launch_multi" to "여러 프로그램", "url" to "웹 주소", "http" to "웹 요청", "window" to "창 제어", "media" to "미디어",
    "volume" to "볼륨", "app_volume" to "앱 볼륨", "mic" to "마이크", "obs" to "OBS", "power" to "전원", "now" to "Now 앱", "replay" to "Rewynd 리플레이", "renow_mixer" to "Rewynd 믹서", "macro" to "흐름 · 매크로", "command" to "명령 실행", "page" to "페이지 이동"
)
/** 폰에 편집 칸이 없는 PC 전용 동작 (소리 · 출력 장치 …): 이름만 보여 주고 내용은 그대로 둔다 */
val PcOnlyTypes = linkedMapOf("audio_device" to "출력 장치 바꾸기", "sound" to "소리 재생", "sound_stop" to "소리 모두 멈춤", "clipboard_text" to "클립보드에 글자 넣기", "open_folder" to "받은 파일 폴더 열기", "piece" to "화면 조각 누르기")

/** 버튼 위에 크게 보여 줄 실시간 값 (LiveStats) */
val LiveKinds = linkedMapOf("" to "없음", "clock" to "시계", "date" to "날짜", "cpu" to "CPU 사용률", "cputemp" to "CPU 온도", "gpu" to "GPU 사용률", "gputemp" to "GPU 온도",
    "ram" to "메모리 사용률", "down" to "내려받기 속도", "up" to "올리기 속도", "volume" to "PC 볼륨")

val ButtonKinds = linkedMapOf("button" to "버튼", "toggle" to "켜기/끄기", "dial" to "회전 다이얼", "slider" to "슬라이더", "folder" to "폴더", "empty" to "빈 칸")

/** 슬라이더가 조절하는 것 */
val SliderTargets = linkedMapOf("volume" to "PC 볼륨", "app" to "앱 볼륨", "mic" to "마이크 볼륨", "renow" to "Rewynd 녹음 믹서", "steps" to "단계 (끈 만큼 동작 반복)")

fun JSONObject.kind() = optString("kind").ifBlank { "button" }
fun JSONObject.str(k: String): String? = if (has(k) && !isNull(k)) optString(k).takeIf { it.isNotEmpty() } else null
fun JSONArray.objects(): List<JSONObject> = (0 until length()).mapNotNull { optJSONObject(it) }
fun newId(prefix: String = "u") = prefix + System.currentTimeMillis().toString(36) + (0..999).random()

/** 버튼 그림(data URL) 디코딩 캐시 */
object DeckImages {
    private val cache = LruCache<Int, ImageBitmap>(48)
    fun get(dataUrl: String?): ImageBitmap? {
        if (dataUrl.isNullOrEmpty()) return null
        val key = dataUrl.hashCode()
        cache.get(key)?.let { return it }
        return try {
            val b64 = dataUrl.substringAfter(',', "")
            val bytes = Base64.decode(b64, Base64.DEFAULT)
            BitmapFactory.decodeByteArray(bytes, 0, bytes.size)?.asImageBitmap()?.also { cache.put(key, it) }
        } catch (_: Exception) { null }
    }

    /** 갤러리 그림 → 가운데 정사각형 192px PNG data URL */
    fun fromUri(ctx: Context, uri: Uri): String {
        val src: Bitmap = if (Build.VERSION.SDK_INT >= 28) {
            ImageDecoder.decodeBitmap(ImageDecoder.createSource(ctx.contentResolver, uri)) { d, info, _ ->
                d.allocator = ImageDecoder.ALLOCATOR_SOFTWARE
                val s = minOf(info.size.width, info.size.height)
                if (s > 768) d.setTargetSampleSize(s / 768)
            }
        } else ctx.contentResolver.openInputStream(uri).use { BitmapFactory.decodeStream(it) } ?: error("그림을 읽지 못했습니다")
        val side = minOf(src.width, src.height)
        val crop = Bitmap.createBitmap(src, (src.width - side) / 2, (src.height - side) / 2, side, side)
        val out = Bitmap.createScaledBitmap(crop, 192, 192, true)
        val bos = ByteArrayOutputStream()
        out.compress(Bitmap.CompressFormat.PNG, 100, bos)
        return "data:image/png;base64," + Base64.encodeToString(bos.toByteArray(), Base64.NO_WRAP)
    }
}

/** 동작 하나의 편집 상태 (종류 + 필드 문자열 + 매크로 JSON) */
class ActionState(private val init: JSONObject?) {
    var type by mutableStateOf(init?.optString("type")?.ifBlank { null } ?: "hotkey")
    val fields = mutableStateMapOf<String, String>().apply {
        init?.keys()?.forEach { k -> if (k != "type" && k != "steps" && k != "apps") put(k, init.opt(k).toString()) }
        init?.optJSONArray("apps")?.let { put("apps", appsToText(it)) }
        if (init?.has("name") == true) put("namefor", init.optString("path"))
        if (init?.optString("type") == "volume" || init?.optString("type") == "renow_mixer" || init?.optString("type") == "app_volume") put("mode", if (init.has("level")) "level" else if (init.has("mute")) "mute" else "delta")
    }
    private val stash = HashMap<String, Map<String, String>>()
    /** 종류 바꾸기. 칸 이름이 같은 종류끼리(미디어 · 전원 · OBS 의 action, 창 · 리플레이의 op) 앞 종류의 값이 따라가지 않게 종류마다 따로 둔다 */
    fun pick(t: String) {
        if (t == type) return
        stash[type] = fields.toMap(); type = t; fields.clear(); stash[t]?.let { fields.putAll(it) }
    }
    /** 바뀌었는지 볼 때 쓰는 글 (화면이 스스로 채우는 칸은 빼고) */
    fun sig() = type + fields.filter { it.key != "from" && it.key != "namefor" && it.value.isNotEmpty() }.toSortedMap() + if (type == "macro") steps.filterNot { it.isWhitespace() } else ""

    var steps by mutableStateOf(
        init?.optJSONArray("steps")?.toString(2)
            ?: "[\n  {\"type\": \"hotkey\", \"keys\": \"ctrl+c\"},\n  {\"type\": \"delay\", \"ms\": 200},\n  {\"type\": \"hotkey\", \"keys\": \"ctrl+v\"}\n]"
    )

    /** (동작, 오류) */
    fun build(): Pair<JSONObject?, String?> {
        val a = JSONObject().put("type", type)
        fun f(k: String) = fields[k]?.trim().orEmpty()
        when (type) {
            "hotkey" -> { if (f("keys").isEmpty()) return null to "키 조합을 적으세요"; a.put("keys", f("keys")) }
            "text" -> a.put("text", fields["text"] ?: "")
            "key" -> { if (f("key").isEmpty()) return null to "키를 적으세요"; a.put("key", f("key")); if (f("state") == "down" || f("state") == "up") a.put("state", f("state")) }
            "launch" -> {
                if (f("path").isEmpty()) return null to "프로그램 경로를 적으세요"; a.put("path", f("path"))
                if (f("args").isNotEmpty()) a.put("args", f("args")); if (f("cwd").isNotEmpty()) a.put("cwd", f("cwd"))
                a.put("from", f("from").ifEmpty { "path" }); if (f("name").isNotEmpty() && f("namefor") == f("path")) a.put("name", f("name"))
            }
            "launch_multi" -> { val arr = textToApps(fields["apps"].orEmpty()); keepAppFields(arr, init?.optJSONArray("apps")); if (arr.length() == 0) return null to "실행할 프로그램을 한 줄에 하나씩 적으세요"; a.put("apps", arr); a.put("from", f("from").ifEmpty { "path" }) }
            "url" -> { if (f("url").isEmpty()) return null to "주소를 적으세요"; a.put("url", f("url")) }
            "http" -> {
                if (!f("url").startsWith("http://") && !f("url").startsWith("https://")) return null to "http:// 또는 https:// 로 시작하는 주소를 적으세요"
                a.put("method", f("method").ifEmpty { "GET" }); a.put("url", f("url"))
                if (f("body").isNotEmpty()) a.put("body", fields["body"] ?: ""); if (f("contentType").isNotEmpty()) a.put("contentType", f("contentType"))
                if (f("headers").isNotEmpty()) a.put("headers", f("headers"))
            }
            "window" -> {
                val op = f("op").ifEmpty { "focus" }; a.put("op", op)
                if (op == "focus" && f("app").isEmpty()) return null to "앞으로 가져올 앱(실행 파일 이름)을 적으세요"
                if (f("app").isNotEmpty()) a.put("app", f("app")); if (op == "focus" && f("path").isNotEmpty()) a.put("path", f("path"))
            }
            "media" -> a.put("action", f("action").ifEmpty { "playpause" })
            "volume" -> when (f("mode").ifEmpty { "delta" }) {
                "mute" -> a.put("mute", f("mute").ifEmpty { "toggle" })
                "level" -> a.put("level", f("level").toIntOrNull()?.coerceIn(0, 100) ?: return null to "볼륨은 0~100 숫자")
                else -> a.put("delta", f("delta").toIntOrNull() ?: return null to "변화량은 숫자 (예: 10, -10)")
            }
            "app_volume" -> {
                if (f("app").isEmpty()) return null to "앱 이름을 적으세요 (예: spotify.exe)"; a.put("app", f("app"))
                when (f("mode").ifEmpty { "delta" }) {
                    "mute" -> a.put("mute", f("mute").ifEmpty { "toggle" })
                    "level" -> a.put("level", f("level").toIntOrNull()?.coerceIn(0, 100) ?: return null to "볼륨은 0~100 숫자")
                    else -> a.put("delta", f("delta").toIntOrNull() ?: return null to "변화량은 숫자 (예: 10, -10)")
                }
            }
            "mic" -> if (f("level").isNotEmpty()) a.put("level", f("level").toIntOrNull()?.coerceIn(0, 100) ?: return null to "볼륨은 0~100 숫자") else a.put("mute", f("mute").ifEmpty { "toggle" })
            "obs" -> {
                val op = f("action").ifEmpty { "record" }; a.put("action", op)
                if (op == "scene") { if (f("scene").isEmpty()) return null to "장면 이름을 적으세요"; a.put("scene", f("scene")) }
                listOf("input", "source", "scene", "state").forEach { k -> if (op != "scene" && f(k).isNotEmpty()) a.put(k, f(k)) }
            }
            "power" -> a.put("action", f("action").ifEmpty { "lock" })
            "replay" -> { a.put("op", f("op").ifEmpty { "save" }); if (f("op") == "short") a.put("seconds", f("seconds").toIntOrNull() ?: 15) }
            "macro" -> try { a.put("steps", JSONArray(steps)) } catch (e: Exception) { return null to "매크로 JSON 오류: ${e.message}" }
            "command" -> { if (f("cmd").isEmpty()) return null to "명령을 적으세요"; a.put("cmd", f("cmd")); if (f("wait") == "true") a.put("wait", true) }
            "renow_mixer" -> {
                a.put("channel", f("channel").ifEmpty { "desktop" })
                when (f("mode").ifEmpty { "mute" }) {
                    "level" -> a.put("level", f("level").toIntOrNull()?.coerceIn(0, 200) ?: return null to "음량은 0~200 숫자")
                    "delta" -> a.put("delta", f("delta").toIntOrNull() ?: return null to "변화량은 숫자 (예: 10, -10)")
                    else -> a.put("mute", f("mute").ifEmpty { "toggle" })
                }
            }
            "now" -> {
                if (f("app").isEmpty()) return null to "Now 앱을 고르세요"
                val op = f("op").ifEmpty { "open" }; a.put("app", f("app")).put("op", op)
                val ps = NowCatalog.params(NowCatalog.ops(NowCatalog.find(f("app"))).firstOrNull { it.optString("id") == op })
                // 목록을 못 불러왔으면 (옛 PC · 연결 끊김) 저장돼 있던 칸을 그대로 둔다
                if (NowCatalog.find(f("app")) == null) fields.forEach { (k, v) -> if (k !in setOf("app", "op", "namefor", "mode") && v.isNotBlank()) a.put(k, v.trim()) }
                ps.forEach { p ->
                    val v = f(p.optString("key"))
                    if (v.isNotEmpty()) a.put(p.optString("key"), v) else if (!p.optBoolean("optional")) return null to "'${p.optString("label")}' 칸을 채우세요"
                }
            }
            "page" -> if (f("page").isNotEmpty()) a.put("page", f("page"))
            // 폰에 칸이 없는 동작 (PC 에서 만든 것 · 새 버전의 것)은 받은 그대로
            else -> if (init?.optString("type") == type) return JSONObject(init.toString()) to null
        }
        return a to null
    }
}

private fun muteText(a: JSONObject) = when (a.optString("mute")) { "on" -> "소리 끄기"; "off" -> "소리 켜기"; else -> "음소거 전환" }

fun actionSummary(a: JSONObject?): String {
    if (a == null) return "없음"
    return when (a.optString("type")) {
        "hotkey" -> "단축키 ${a.optString("keys")}"
        "text" -> "글자: ${a.optString("text").take(16)}"
        "key" -> "키 ${a.optString("key")}"
        "launch" -> "실행: ${a.optString("name").ifEmpty { a.optString("path").substringAfterLast('\\') }.take(20)}"
        "launch_multi" -> "${a.optJSONArray("apps")?.length() ?: 0}개 실행: " + (a.optJSONArray("apps")?.objects()?.joinToString(", ") { it.optString("path").substringAfterLast('\\').substringBeforeLast('.') } ?: "").take(24)
        "url" -> "열기: ${a.optString("url").take(24)}"
        "http" -> "${a.optString("method", "GET")} ${a.optString("url").substringAfter("://").take(22)}"
        "window" -> "창 ${a.optString("op", "focus")}" + (a.optString("app").takeIf { it.isNotEmpty() }?.let { ": $it" } ?: "")
        "media" -> "미디어 ${a.optString("action")}"
        "volume" -> if (a.has("level")) "볼륨 ${a.optInt("level")}" else if (a.has("mute")) muteText(a) else "볼륨 ${if (a.optInt("delta") > 0) "+" else ""}${a.optInt("delta")}"
        "power" -> "전원 ${a.optString("action")}"
        "app_volume" -> a.optString("app") + " " + if (a.has("level")) "볼륨 ${a.optInt("level")}" else if (a.has("mute")) muteText(a) else "볼륨 ${if (a.optInt("delta") > 0) "+" else ""}${a.optInt("delta")}"
        "mic" -> if (a.has("level")) "마이크 볼륨 ${a.optInt("level")}" else when (a.optString("mute")) { "on" -> "마이크 끄기"; "off" -> "마이크 켜기"; else -> "마이크 켜기/끄기" }
        "obs" -> "OBS ${a.optString("action")} ${a.optString("scene")}".trim()
        "piece" -> "화면 조각 누르기"
        "replay" -> "리플레이 ${a.optString("op")}"
        "macro" -> (if (isFlow(a)) "흐름 " else "매크로 ") + "${a.optJSONArray("steps")?.length() ?: 0}단계"
        "command" -> "명령: ${a.optString("cmd").take(20)}"
        "renow_mixer" -> "Rewynd ${a.optString("channel")} " + if (a.has("level")) "${a.optInt("level")}%" else if (a.has("delta")) "${a.optInt("delta")}" else muteText(a)
        "now" -> "${a.optString("app")} · ${NowCatalog.opLabel(a.optString("app"), a.optString("op").ifEmpty { "open" })}"
        "page" -> "페이지 이동"
        else -> a.optString("type")
    }
}

/** 여러 프로그램 목록 ↔ 편집 글자 (한 줄에 하나, '경로 | 인수') */
fun appsToText(apps: JSONArray): String = apps.objects().joinToString("\n") { o -> o.optString("path") + (o.optString("args").takeIf { it.isNotEmpty() }?.let { " | $it" } ?: "") }
/** 글자로 고칠 때 보이지 않는 칸(이름 · 작업 폴더)은 같은 경로의 것을 이어받는다 */
private fun keepAppFields(now: JSONArray, old: JSONArray?) = now.objects().forEach { n -> old?.objects()?.firstOrNull { it.optString("path") == n.optString("path") }?.let { o -> o.keys().forEach { k -> if (k != "args" && !n.has(k)) n.put(k, o.get(k)) } } }
fun textToApps(text: String): JSONArray = JSONArray().apply {
    text.lines().map { it.trim() }.filter { it.isNotEmpty() && !it.startsWith("#") }.forEach { line ->
        val path = line.substringBefore('|').trim().trim('"'); val args = if ('|' in line) line.substringAfter('|').trim() else ""
        if (path.isNotEmpty()) put(JSONObject().put("path", path).apply { if (args.isNotEmpty()) put("args", args) })
    }
}

-dontwarn okhttp3.**
-dontwarn okio.**
# 밴드 다리: BandBridge 가 리플렉션으로 부름 (AAR 없이 빌드하면 이 클래스는 없음)
-keep class com.pclink.companion.watch.BandBridgeImpl { public static void start(android.content.Context); }
-dontwarn com.xiaomi.xms.**
# 밴드 다리: Notify for Xiaomi 에 묶을 때 BandBridgeImpl 이 리플렉션으로 씀 (필드 c · d · f · i, 메서드 a(Context))
-keep class com.xiaomi.xms.wearable.d { public *; }

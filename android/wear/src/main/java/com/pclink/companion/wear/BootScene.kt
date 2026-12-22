// DeckNow 부팅 애니메이션 장면 (NowKit/Boot/gen_boot.py 가 만든 파일. 고치려면 거기서)
package com.pclink.companion.wear

internal object BootScene {
    const val LIGHT = 0xFF9A8BFF.toInt()
    const val DARK = 0xFF5E47E6.toInt()
    const val MS = 980f
    val PARTS = arrayOf(
        "S|M39,35h7a4,4 0 0,1 4,4v7a4,4 0 0,1 -4,4h-7a4,4 0 0,1 -4,-4v-7a4,4 0 0,1 4,-4z|p 42.5 42.5;s 80 300 0 1 b",
        "S|M39,58h7a4,4 0 0,1 4,4v7a4,4 0 0,1 -4,4h-7a4,4 0 0,1 -4,-4v-7a4,4 0 0,1 4,-4z|p 42.5 65.5;s 170 390 0 1 b",
        "S|M62,58h7a4,4 0 0,1 4,4v7a4,4 0 0,1 -4,4h-7a4,4 0 0,1 -4,-4v-7a4,4 0 0,1 4,-4z|p 65.5 65.5;s 260 480 0 1 b",
        "F|M61.5,32h8.0a6.5,6.5 0 0,1 6.5,6.5v8.0a6.5,6.5 0 0,1 -6.5,6.5h-8.0a6.5,6.5 0 0,1 -6.5,-6.5v-8.0a6.5,6.5 0 0,1 6.5,-6.5z|p 65.5 42.5;s 350 580 0 1 b;s 660 730 1 0.8;s 730 860 1 1.25 b",
        "W|730",
    )
}

package com.pclink.companion.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

/**
 * 두 칸 배치: 좌우(Row). DeckNow 는 가로 화면 전용 (AndroidManifest: sensorLandscape) 이라 세로 배치는 없다.
 * 각 칸에는 무게(weight)와 꽉 채우기가 들어간 Modifier 가 넘어간다.
 */
@Composable
fun Split(
    modifier: Modifier, gap: Dp = 16.dp, firstWeight: Float = 1f, secondWeight: Float = 1f,
    first: @Composable (Modifier) -> Unit, second: @Composable (Modifier) -> Unit
) {
    Row(modifier, horizontalArrangement = Arrangement.spacedBy(gap)) {
        first(Modifier.weight(firstWeight).fillMaxHeight()); second(Modifier.weight(secondWeight).fillMaxHeight())
    }
}

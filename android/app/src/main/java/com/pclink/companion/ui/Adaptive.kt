package com.pclink.companion.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

/** 폰 세로처럼 좁은 화면 (가로 600dp 미만): 두 칸을 위아래로 쌓고, 탭 · 버튼을 작게 */
@Composable
fun isNarrow(): Boolean = LocalConfiguration.current.screenWidthDp < 600

/** 폰 가로처럼 낮은 화면 (세로 480dp 미만) */
@Composable
fun isShort(): Boolean = LocalConfiguration.current.screenHeightDp < 480

/**
 * 두 칸 배치: 넓은 화면은 좌우(Row), 좁은 화면(폰 세로)은 위아래(Column).
 * 각 칸에는 무게(weight)와 꽉 채우기가 들어간 Modifier 가 넘어간다.
 */
@Composable
fun Split(
    modifier: Modifier, gap: Dp = 16.dp, firstWeight: Float = 1f, secondWeight: Float = 1f,
    first: @Composable (Modifier) -> Unit, second: @Composable (Modifier) -> Unit
) {
    if (isNarrow()) Column(modifier, verticalArrangement = Arrangement.spacedBy(gap)) {
        first(Modifier.weight(firstWeight).fillMaxWidth()); second(Modifier.weight(secondWeight).fillMaxWidth())
    } else Row(modifier, horizontalArrangement = Arrangement.spacedBy(gap)) {
        first(Modifier.weight(firstWeight).fillMaxHeight()); second(Modifier.weight(secondWeight).fillMaxHeight())
    }
}

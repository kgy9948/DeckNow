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

/** 세로 화면(폭이 높이보다 좁고 840dp 미만): 옆으로 나란한 칸을 위아래로 쌓는다 */
@Composable
fun isPortrait(): Boolean {
    val c = LocalConfiguration.current
    return c.screenHeightDp > c.screenWidthDp && c.screenWidthDp < 840
}

/**
 * 두 칸 배치: 가로 화면이면 좌우(Row), 세로 화면이면 위아래(Column).
 * 각 칸에는 무게(weight)와 꽉 채우기가 들어간 Modifier 가 넘어간다.
 */
@Composable
fun Split(
    modifier: Modifier, gap: Dp = 16.dp, firstWeight: Float = 1f, secondWeight: Float = 1f,
    portraitFirstWeight: Float = firstWeight, portraitSecondWeight: Float = secondWeight,
    first: @Composable (Modifier) -> Unit, second: @Composable (Modifier) -> Unit
) {
    if (isPortrait())
        Column(modifier, verticalArrangement = Arrangement.spacedBy(gap)) {
            first(Modifier.weight(portraitFirstWeight).fillMaxWidth()); second(Modifier.weight(portraitSecondWeight).fillMaxWidth())
        }
    else
        Row(modifier, horizontalArrangement = Arrangement.spacedBy(gap)) {
            first(Modifier.weight(firstWeight).fillMaxHeight()); second(Modifier.weight(secondWeight).fillMaxHeight())
        }
}

# DeckNow 아이콘: 보라 둥근 사각형 + 3x2 키 (왼쪽 위 한 칸은 초록 강조). ICO(PNG 묶음) + 512 PNG 생성
param([string]$Ico, [string]$Png)
Add-Type -AssemblyName System.Drawing
function RR($g, $brush, [float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
  $p = New-Object System.Drawing.Drawing2D.GraphicsPath
  $d = 2 * $r
  $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
  $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90); $p.CloseFigure()
  $g.FillPath($brush, $p); $p.Dispose()
}
function Draw([int]$n) {
  $b = New-Object System.Drawing.Bitmap $n, $n
  $g = [System.Drawing.Graphics]::FromImage($b)
  $g.SmoothingMode = 'AntiAlias'; $g.Clear([System.Drawing.Color]::Transparent)
  $bg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(124, 92, 255))
  RR $g $bg 0 0 $n $n ([Math]::Max(1, $n * 0.22))
  $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
  $green = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(61, 220, 151))
  $pad = $n * 0.17; $gap = [Math]::Max(1, $n * 0.07); $top = $n * 0.26
  $kw = ($n - 2 * $pad - 2 * $gap) / 3; $kh = ($n - 2 * $top - $gap) / 2
  for ($r = 0; $r -lt 2; $r++) { for ($c = 0; $c -lt 3; $c++) {
    $br = if ($r -eq 0 -and $c -eq 0) { $green } else { $white }
    RR $g $br ($pad + $c * ($kw + $gap)) ($top + $r * ($kh + $gap)) $kw $kh ([Math]::Max(0.5, $kw * 0.22))
  } }
  $g.Dispose(); return $b
}
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pngs = foreach ($s in $sizes) { $bm = Draw $s; $ms = New-Object System.IO.MemoryStream; $bm.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bm.Dispose(); ,$ms.ToArray() }
$fs = [System.IO.File]::Create($Ico); $w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
  $s = $sizes[$i]; $dim = if ($s -ge 256) { 0 } else { $s }
  $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
  $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$off); $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Close()
$big = Draw 512; $big.Save($Png, [System.Drawing.Imaging.ImageFormat]::Png); $big.Dispose()
"ok"

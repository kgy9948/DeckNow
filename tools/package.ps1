# 배포 파일 만들기 → release\ (먼저 tools\build.ps1)
#   DeckNow-<ver>-Setup.exe      설치 프로그램 (DeckNow + ReNow 같이 설치 + 태블릿 APK)
#   ReNow-<ver>-Setup.exe        설치 프로그램 (ReNow 단독)
#   DeckNow-<ver>-Portable\ .zip 설치 없이 바로 실행 (DeckNow.exe + ReNow\(ReNow.exe · ReNow 설치 프로그램) + Android\DeckNow-<ver>.apk)
#   ReNow-<ver>-Portable\   .zip 설치 없이 바로 실행 (ReNow 단독)
#   DeckNow-Wear-<ver>.zip   Wear OS 시계 (zip 안에 apk: 릴리스에 .apk 가 둘이면 폰 앱 업데이트가 시계 APK 를 고를 수 있음) · DeckNow-Band-<ver>.rpk / DeckNow-Watch-<ver>.rpk  샤오미 밴드 · 시계 (있으면)
# DeckNow 안의 ReNow 폴더에 ReNow 설치 프로그램을 넣어 둔다 → DeckNow 의 'ReNow 설치' 가 설치 프로그램으로 설치(앱 목록 등록)
# -Dest: 다른 폴더에 만들기 (release 안의 exe 가 실행 중이라 지울 수 없을 때)
# 필요: .NET SDK (설치 프로그램 껍데기 빌드), Python 3 (zip · 설치 파일 묶기)
param([string]$Ver = '1.0.0', [string]$ReNowVer = '1.0.0', [string]$Dest)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $Dest) { $Dest = "$root\release" }
$txt  = "$PSScriptRoot\release-txt"
$apk  = "$root\android\app\build\outputs\apk\release\app-release.apk"
$stage = Join-Path $env:TEMP 'decknow-package-stage'
$wear = "$root\android\wear\build\outputs\apk\release\wear-release.apk"
$vela = "$root\android\vela\work\out"
if (-not (Test-Path $apk)) { throw "release APK 가 없습니다: tools\build.ps1 (또는 android\gradlew assembleRelease)" }
if (-not (Test-Path "$root\dist\host\DeckNow.exe")) { throw "dist\host 가 없습니다: tools\build.ps1" }
New-Item -ItemType Directory -Force $Dest | Out-Null

# PS 5.1 Compress-Archive 는 경로에 '\' 를 넣고 한글 이름 플래그가 없어 → python zipfile (UTF-8 이름, '/' 구분)
$py = "import zipfile,os,sys`nsrc,z=sys.argv[1],sys.argv[2]`nb=os.path.dirname(src)`nwith zipfile.ZipFile(z,'w',zipfile.ZIP_DEFLATED,compresslevel=9) as f:`n for r,_,fs in os.walk(src):`n  for n in fs:`n   p=os.path.join(r,n); f.write(p, os.path.relpath(p,b).replace(os.sep,'/'))"

function Show-Files([string]$dir, [string]$name) {
    Get-ChildItem $dir -Recurse -File | ForEach-Object {
        [pscustomobject]@{ File = "$name\" + $_.FullName.Substring($dir.Length + 1); MB = [math]::Round($_.Length / 1MB, 2); SHA256 = (Get-FileHash $_.FullName).Hash.Substring(0, 16) }
    } | Format-Table -AutoSize | Out-String -Width 200
}

function New-Portable([string]$name, [scriptblock]$fill) {
    $out = Join-Path $Dest $name; $zip = "$out.zip"
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    New-Item -ItemType Directory -Force $out | Out-Null
    & $fill $out
    if (Test-Path $zip) { Remove-Item $zip -Force }
    python -c $py $out $zip
    Show-Files $out $name
    "ZIP {0:N1} MB  {1}" -f ((Get-Item $zip).Length / 1MB), $zip
}

# ── 설치 프로그램 ──
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force "$stage\decknow\app\ReNow", "$stage\decknow\app\Android", "$stage\decknow\extra", "$stage\renow\app" | Out-Null
Copy-Item "$root\dist\host\DeckNow.exe" "$stage\decknow\app"
Copy-Item "$root\dist\host\ReNow\ReNow.exe", "$root\dist\host\ReNow\ReNow.exe.config" "$stage\decknow\app\ReNow"   # 나중에 앱 안에서 ReNow 설치용
Copy-Item $apk "$stage\decknow\app\Android\DeckNow-$Ver.apk"
Copy-Item "$txt\decknow\THIRD-PARTY-NOTICES.txt" "$stage\decknow\app" -ErrorAction SilentlyContinue
Copy-Item "$root\dist\host\ReNow\ReNow.exe", "$root\dist\host\ReNow\ReNow.exe.config" "$stage\decknow\extra"
Copy-Item "$root\dist\host\ReNow\ReNow.exe", "$root\dist\host\ReNow\ReNow.exe.config" "$stage\renow\app"
$renowIco = if (Test-Path "$root\replaylite\app.ico") { "$root\replaylite\app.ico" } else { Join-Path (Split-Path $root -Parent) 'ReNow\app.ico' }
foreach ($p in @(@{ n = 'DeckNow'; ico = "$root\host\app.ico" }, @{ n = 'ReNow'; ico = $renowIco })) {
    $o = "$root\installer\out\$($p.n)"
    & dotnet build "$root\installer\Setup.csproj" -c Release -nologo -v q "-p:Product=$($p.n)" "-p:ProductIcon=$($p.ico)" -o $o 2>&1 | Select-String -Pattern ' error ' | ForEach-Object { throw "설치 프로그램 빌드 실패: $_" }
    $ini = (Get-Content "$root\installer\$($p.n).ini" -Raw -Encoding utf8).Replace('{ver}', $Ver).Replace('{renowver}', $ReNowVer)
    [IO.File]::WriteAllText("$stage\$($p.n).ini", $ini, (New-Object Text.UTF8Encoding $false))
}
python "$root\installer\make_setup.py" "$root\installer\out\ReNow\ReNow-Setup.exe" "$Dest\ReNow-$ReNowVer-Setup.exe" "$stage\ReNow.ini" "app=$stage\renow\app"
Copy-Item "$Dest\ReNow-$ReNowVer-Setup.exe" "$stage\decknow\app\ReNow"
python "$root\installer\make_setup.py" "$root\installer\out\DeckNow\DeckNow-Setup.exe" "$Dest\DeckNow-$Ver-Setup.exe" "$stage\DeckNow.ini" "app=$stage\decknow\app" "extra=$stage\decknow\extra"

# ── 포터블 (다이렉트 실행) ──
New-Portable "DeckNow-$Ver-Portable" {
    param($o)
    New-Item -ItemType Directory -Force "$o\ReNow", "$o\Android" | Out-Null
    Copy-Item "$root\dist\host\DeckNow.exe" $o
    Copy-Item "$root\dist\host\ReNow\ReNow.exe", "$root\dist\host\ReNow\ReNow.exe.config", "$Dest\ReNow-$ReNowVer-Setup.exe" "$o\ReNow"
    Copy-Item $apk "$o\Android\DeckNow-$Ver.apk"
    Copy-Item "$txt\decknow\*.txt" $o
}

# ── 시계 · 밴드 (릴리스에 따로 올리는 파일) ──
if (Test-Path $wear) { $wt = Join-Path $env:TEMP "decknow-wear-$Ver"; New-Item -ItemType Directory -Force $wt | Out-Null; Copy-Item $wear "$wt\DeckNow-Wear-$Ver.apk"; Compress-Archive -Force -Path "$wt\DeckNow-Wear-$Ver.apk" -DestinationPath "$Dest\DeckNow-Wear-$Ver.zip"; Remove-Item -Recurse -Force $wt } else { Write-Warning "Wear OS APK 없음: $wear" }
foreach ($v in @(@{ n = 'band'; o = 'Band' }, @{ n = 'watch'; o = 'Watch' })) {
    $r = Get-ChildItem $vela -Filter "DeckNow-$($v.n)-*.rpk" -ErrorAction SilentlyContinue | Where-Object { $_.Name -notmatch 'debug|fetchtest' } | Sort-Object LastWriteTime | Select-Object -Last 1
    if ($r) { Copy-Item $r.FullName "$Dest\DeckNow-$($v.o)-$Ver.rpk" } else { Write-Warning "샤오미 $($v.o) rpk 없음 (tools\build.ps1 · android\vela)" }
}
New-Portable "ReNow-$ReNowVer-Portable" {
    param($o)
    Copy-Item "$root\dist\host\ReNow\ReNow.exe", "$root\dist\host\ReNow\ReNow.exe.config" $o
    Copy-Item "$txt\renow\*.txt" $o
}

Copy-Item "$txt\top\*.txt" $Dest -ErrorAction SilentlyContinue
Get-ChildItem $Dest -File | ForEach-Object { [pscustomobject]@{ File = $_.Name; MB = [math]::Round($_.Length / 1MB, 1); SHA256 = (Get-FileHash $_.FullName).Hash.Substring(0, 16) } } | Format-Table -AutoSize | Out-String -Width 200

# 배포 파일 만들기 → release\ (먼저 tools\build.ps1)
#   DeckNow-<ver>-Setup.exe      설치 프로그램 (DeckNow + 태블릿 APK)
#   DeckNow-<ver>-Portable\ .zip 설치 없이 바로 실행 (DeckNow.exe + Android\DeckNow-<ver>.apk)
#   DeckNow-Wear-<ver>.zip   Wear OS 시계 (zip 안에 apk: 릴리스에 .apk 가 둘이면 폰 앱 업데이트가 시계 APK 를 고를 수 있음) · DeckNow-Band-<ver>.rpk / DeckNow-Watch-<ver>.rpk  샤오미 밴드 · 시계 (있으면)
# ReNow 는 따로 설치하는 앱이라 넣지 않는다 (있으면 연동만)
# -Dest: 다른 폴더에 만들기 (release 안의 exe 가 실행 중이라 지울 수 없을 때)
# 필요: .NET SDK (설치 프로그램 껍데기 빌드), Python 3 (zip · 설치 파일 묶기)
param([string]$Ver = '1.0.0', [string]$Dest)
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
New-Item -ItemType Directory -Force "$stage\decknow\app\Android" | Out-Null
Copy-Item "$root\dist\host\DeckNow.exe" "$stage\decknow\app"
Copy-Item $apk "$stage\decknow\app\Android\DeckNow-$Ver.apk"
Copy-Item "$txt\decknow\THIRD-PARTY-NOTICES.txt" "$stage\decknow\app" -ErrorAction SilentlyContinue
$o = "$root\installer\out\DeckNow"
& dotnet build "$root\installer\Setup.csproj" -c Release -nologo -v q "-p:Product=DeckNow" "-p:ProductIcon=$root\host\app.ico" -o $o 2>&1 | Select-String -Pattern ' error ' | ForEach-Object { throw "설치 프로그램 빌드 실패: $_" }
$ini = (Get-Content "$root\installer\DeckNow.ini" -Raw -Encoding utf8).Replace('{ver}', $Ver)
[IO.File]::WriteAllText("$stage\DeckNow.ini", $ini, (New-Object Text.UTF8Encoding $false))
python "$root\installer\make_setup.py" "$root\installer\out\DeckNow\DeckNow-Setup.exe" "$Dest\DeckNow-$Ver-Setup.exe" "$stage\DeckNow.ini" "app=$stage\decknow\app"

# ── 포터블 (다이렉트 실행) ──
New-Portable "DeckNow-$Ver-Portable" {
    param($o)
    New-Item -ItemType Directory -Force "$o\Android" | Out-Null
    Copy-Item "$root\dist\host\DeckNow.exe" $o
    Copy-Item $apk "$o\Android\DeckNow-$Ver.apk"
    Copy-Item "$txt\decknow\*.txt" $o
}

# ── 시계 · 밴드 (릴리스에 따로 올리는 파일) ──
if (Test-Path $wear) { $wt = Join-Path $env:TEMP "decknow-wear-$Ver"; New-Item -ItemType Directory -Force $wt | Out-Null; Copy-Item $wear "$wt\DeckNow-Wear-$Ver.apk"; Compress-Archive -Force -Path "$wt\DeckNow-Wear-$Ver.apk" -DestinationPath "$Dest\DeckNow-Wear-$Ver.zip"; Remove-Item -Recurse -Force $wt } else { Write-Warning "Wear OS APK 없음: $wear" }
foreach ($v in @(@{ n = 'band'; o = 'Band' }, @{ n = 'watch'; o = 'Watch' })) {
    $r = Get-ChildItem $vela -Filter "DeckNow-$($v.n)-*.rpk" -ErrorAction SilentlyContinue | Where-Object { $_.Name -notmatch 'debug|fetchtest' } | Sort-Object LastWriteTime | Select-Object -Last 1
    if ($r) { Copy-Item $r.FullName "$Dest\DeckNow-$($v.o)-$Ver.rpk" } else { Write-Warning "샤오미 $($v.o) rpk 없음 (tools\build.ps1 · android\vela)" }
}
Copy-Item "$txt\top\*.txt" $Dest -ErrorAction SilentlyContinue
Get-ChildItem $Dest -File | ForEach-Object { [pscustomobject]@{ File = $_.Name; MB = [math]::Round($_.Length / 1MB, 1); SHA256 = (Get-FileHash $_.FullName).Hash.Substring(0, 16) } } | Format-Table -AutoSize | Out-String -Width 200

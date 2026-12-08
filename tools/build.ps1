# DeckNow · ReNow 빌드 → dist\host (DeckNow.exe 단일 파일) · dist\host\ReNow (ReNow.exe) · android release APK (폰·태블릿 + Wear OS 시계)
#   + 샤오미 Vela 시계 · 밴드 앱 (android\vela: node + npm install 이 되어 있으면 → android\vela\work\out\DeckNow-{watch,band}-<ver>.rpk)
#   powershell -ExecutionPolicy Bypass -File tools\build.ps1 [-ReNow <ReNow 소스 폴더>] [-NoAndroid]
#   ReNow 소스: 이 폴더 옆 replaylite\ (작업 폴더) 가 있으면 그것, 없으면 ..\ReNow (github.com/kgy9948/ReNow 를 옆에 clone)
# 필요: .NET 10 SDK, (안드로이드) JDK 17 + Android SDK 35. 서명 키(android\signing\keystore.properties)가 없으면 debug 키로 서명
param([string]$ReNow, [switch]$NoAndroid)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $ReNow) { $ReNow = if (Test-Path "$root\replaylite\ReplayLite.csproj") { "$root\replaylite" } else { Join-Path (Split-Path $root -Parent) 'ReNow' } }
if (-not (Test-Path "$ReNow\ReplayLite.csproj")) { throw "ReNow 소스를 찾지 못했습니다: $ReNow (-ReNow 로 지정)" }
dotnet publish "$root\host\PcLinkHost.csproj" -c Release -o "$root\dist\host"
if ($LASTEXITCODE) { throw 'DeckNow 빌드 실패' }
dotnet build "$ReNow\ReplayLite.csproj" -c Release -o "$root\dist\host\ReNow"
if ($LASTEXITCODE) { throw 'ReNow 빌드 실패' }
if (-not $NoAndroid) {
    Push-Location "$root\android"
    try { .\gradlew.bat assembleRelease; if ($LASTEXITCODE) { throw 'APK 빌드 실패' } } finally { Pop-Location }
    # 샤오미 시계 · 밴드 (rpk). 툴킷(node_modules)이 없으면 건너뜀
    if ((Test-Path "$root\android\vela\node_modules") -and (Get-Command node -ErrorAction SilentlyContinue)) {
        Push-Location "$root\android\vela"
        try { foreach ($v in 'watch', 'band') { node scripts/build.js $v --release; if ($LASTEXITCODE) { throw "Vela $v 빌드 실패" } } } finally { Pop-Location }
    } else { Write-Warning 'android\vela 툴킷이 없어 시계 · 밴드(rpk)는 건너뜁니다 (cd android\vela; npm install)' }
}
"빌드 완료 → $root\dist\host"

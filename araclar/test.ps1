# Tezgâhsız testler. Mach3'e dokunmaz; geçici klasörde derler ve çalıştırır.
param([switch]$Ekran, [int]$Saniye = 600)   # -Ekran: arayüzü sahte Mach3 ile elle denemek için açar
$ErrorActionPreference = 'Stop'
$kok = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$g = Join-Path ([IO.Path]::GetTempPath()) ('mach3uzaktan_' + $(if ($Ekran) { 'ekran' } else { 'test' }))
New-Item -ItemType Directory -Force $g | Out-Null
& (Join-Path $PSScriptRoot 'derle.ps1') -Cikti $g
foreach ($p in 'JogTest', 'SahteMach3') {
    & $csc /nologo /platform:x86 /codepage:65001 "/out:$g\$p.exe" "/r:$g\Mach3UzaktanCekirdek.dll" /r:System.Windows.Forms.dll `
        "$kok\testler\$p.cs" "$kok\testler\SahteMakine.cs"
    if ($LASTEXITCODE) { throw "$p derlenemedi." }
}
$env:MACH3_UZAKTAN_KLASOR = "$g\ayar"
if ($Ekran) {
    New-Item -ItemType Directory -Force "$g\ayar" | Out-Null
    Set-Content "$g\ayar\ayarlar.json" '{"surum":1,"port":8031,"pin":"1234"}'
    Write-Host 'Sahte Mach3: http://127.0.0.1:8031  PIN 1234'
    & "$g\SahteMach3.exe" "$g\Mach3Uzaktan.dll" $Saniye
    exit $LASTEXITCODE
}
& "$g\JogTest.exe"
$kod = $LASTEXITCODE
# DLL, .NET yüklü OLMAYAN 32-bit bir süreçte de açılmalı (Mach3 böyledir).
# Ayrı klasör: çekirdek DLL yanında olmasın, gömülü kopyadan yüklensin.
New-Item -ItemType Directory -Force "$g\yerli" | Out-Null
Copy-Item "$g\Mach3Uzaktan.dll" "$g\yerli\" -Force
$p = Start-Process (Join-Path $env:WINDIR 'SysWOW64\rundll32.exe') "`"$g\yerli\Mach3Uzaktan.dll`",PostInitControl" -PassThru -WindowStyle Hidden -RedirectStandardError "$g\yerli\hata.txt"
$null = $p.Handle
if (-not $p.WaitForExit(15000)) { $p.Kill(); Write-Host 'KALDI  yerel surecte yukleme: zaman asimi'; exit 1 }
if ($p.ExitCode -ne 0 -or (Get-Item "$g\yerli\hata.txt").Length) { Write-Host "KALDI  yerel surecte yukleme: $($p.ExitCode)"; Get-Content "$g\yerli\hata.txt"; exit 1 }
Write-Host 'Yerel 32-bit surecte yukleme: gecti'
exit $kod

# Eklentiyi Mach3'e kurar ya da kaldırır. Mach3 açıkken dokunmaz.
param([string]$Mach3 = 'C:\Mach3', [switch]$Kaldir)
$ErrorActionPreference = 'Stop'
$exe = Join-Path $Mach3 'Mach3.exe'
if (-not (Test-Path $exe)) { Write-Host "Mach3 bulunamadi: $exe  (baska klasordeyse: kur.ps1 -Mach3 'D:\Mach3')"; exit 1 }
$acik = Get-Process Mach3 -ErrorAction SilentlyContinue | Where-Object { -not $_.Path -or $_.Path -eq (Resolve-Path $exe).Path }
if ($acik) { Write-Host 'Mach3 acik. Isiniz bitince Mach3''u kapatip yeniden calistirin; hicbir sey degistirilmedi.'; exit 2 }
$hedef = Join-Path $Mach3 'Plugins\Mach3Uzaktan.dll'
if ($Kaldir) {
    if (Test-Path $hedef) { Remove-Item $hedef; Write-Host "Kaldirildi: $hedef" } else { Write-Host 'Zaten kurulu degil.' }
    exit 0
}
& (Join-Path $PSScriptRoot 'derle.ps1')
New-Item -ItemType Directory -Force (Split-Path $hedef) | Out-Null
Copy-Item (Join-Path $PSScriptRoot '..\dist\Mach3Uzaktan.dll') $hedef -Force
Write-Host "Kuruldu: $hedef"
Write-Host ''
Write-Host '1) Mach3''u her zamanki gibi acin.'
Write-Host '2) Config > Config Plugins: Mach3Uzaktan satirindaki X''i tiklayip yesil yapin.'
Write-Host '3) Ayni satirda CONFIG''e basin: telefon adresi ve PIN orada.'
Write-Host '4) Mach3''u kapatip acin. Windows guvenlik duvari sorarsa izin verin.'

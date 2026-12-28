# Mach3Uzaktan.dll'i derler. Windows'la gelen .NET 4 araçları yeter, indirme yapılmaz.
param([string]$Cikti = (Join-Path $PSScriptRoot '..\dist'))
$ErrorActionPreference = 'Stop'
$kok = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$net = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
New-Item -ItemType Directory -Force $Cikti | Out-Null
$Cikti = (Resolve-Path $Cikti).Path
$gecici = Join-Path ([IO.Path]::GetTempPath()) ('mach3uzaktan_' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $gecici | Out-Null
try {
    $web = Get-ChildItem (Join-Path $kok 'eklenti\web') -File | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
    $kaynak = Get-ChildItem (Join-Path $kok 'eklenti\*.cs') | ForEach-Object { $_.FullName }
    & (Join-Path $net 'csc.exe') /nologo /target:library /platform:x86 /optimize+ /warnaserror+ /codepage:65001 `
        "/out:$gecici\Mach3UzaktanCekirdek.dll" $web `
        /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll $kaynak
    if ($LASTEXITCODE) { throw 'C# derlenemedi.' }

    # Mach3'ün aradığı C işlevleri: ad, IL parametreleri, dönüş
    $islevler = @(
        @('InitControl', 'native int a, native int b, native int c, native int d', 'int32'),
        @('SetDoButton', 'native int a', 'void'), @('SetSetDRO', 'native int a', 'void'),
        @('SetGetDRO', 'native int a', 'void'), @('SetGetLED', 'native int a', 'void'),
        @('SetCode', 'native int a', 'void'), @('SetProName', 'native int a', 'native int'),
        @('PostInitControl', '', 'void'), @('Config', '', 'void'), @('Reset', '', 'void'),
        @('JogOn', 'int16 a, int16 b, float64 c', 'void'), @('JogOff', 'int16 a', 'void'),
        @('Update', '', 'void'), @('StopPlug', '', 'void'))
    $il = [IO.File]::ReadAllText("$kok\eklenti\giris.il"); $n = 0
    foreach ($f in $islevler) {
        $n++
        $adet = @($f[1] -split ',' | Where-Object { $_.Trim() }).Count
        $tur = ($f[1] -split ',' | ForEach-Object { $_.Trim() -replace ' \w$', '' }) -join ', '
        $yukle = (0..9 | Select-Object -First $adet | ForEach-Object { "ldarg.s $_" }) -join "`n  "
        # Ayrı iç yöntem: çekirdek, Hazirla() çalışmadan yüklenmeye kalkmasın.
        $il += "`n.method private static $($f[2]) Ic$($f[0])($($f[1])) cil managed noinlining`n{ .maxstack 8`n  $yukle`n" +
               "  call $($f[2]) [Mach3UzaktanCekirdek]Mach3Uzaktan.Giris::$($f[0])($tur)`n  ret }`n" +
               ".method public static $($f[2]) modopt([mscorlib]System.Runtime.CompilerServices.CallConvCdecl) $($f[0])($($f[1])) cil managed`n" +
               "{ .vtentry 1 : $n`n  .export [$n] as $($f[0])`n  .maxstack 8`n  call void Yukleyici::Hazirla()`n  $yukle`n" +
               "  call $($f[2]) Ic$($f[0])($tur)`n  ret }`n"
    }
    [IO.File]::WriteAllText("$gecici\giris.il", $il, (New-Object Text.UTF8Encoding($true)))
    Push-Location $gecici
    try { & (Join-Path $net 'ilasm.exe') /nologo /quiet /dll /base=0x1E000000 "/output=$gecici\Mach3Uzaktan.dll" giris.il }
    finally { Pop-Location }
    if ($LASTEXITCODE) { throw 'IL derlenemedi.' }
    Copy-Item "$gecici\Mach3Uzaktan.dll" "$Cikti\Mach3Uzaktan.dll" -Force
    Copy-Item "$gecici\Mach3UzaktanCekirdek.dll" "$Cikti\Mach3UzaktanCekirdek.dll" -Force   # yalnızca testler için
    Write-Host "Hazir: $Cikti\Mach3Uzaktan.dll"
}
finally { Remove-Item -Recurse -Force $gecici }

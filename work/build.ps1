$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
New-Item -ItemType Directory -Force -Path outputs | Out-Null
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$opts = @('/nologo','/optimize+','/codepage:65001',"/lib:$framework\WPF",'/r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Windows.Forms.dll,System.Drawing.dll','/resource:work\Panel.xaml,Panel.xaml','work\EdgeDots.cs','work\Landscape.cs')
$opts += 'work\MouseLook.cs','work\Contrast.cs','work\Inverse.cs','work\Gamepad.cs','/resource:LICENSE,LICENSE'
$opts += '/win32icon:assets\EdgeDots.ico','/resource:assets\EdgeDots.ico,EdgeDots.ico'
& "$framework\csc.exe" /target:winexe /out:outputs\EdgeDots-2.6.3.exe @opts
if ($LASTEXITCODE -ne 0) { exit 1 }
& "$framework\csc.exe" /target:exe /main:Check /out:work\check.exe @opts work\check.cs
exit $LASTEXITCODE

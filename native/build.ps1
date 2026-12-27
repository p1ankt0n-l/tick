param([switch]$TestBuild)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
[IO.Directory]::CreateDirectory((Join-Path (Get-Location).Path 'build\native')) | Out-Null
$libPath="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$compiler="$libPath\csc.exe"
$options=@('/nologo','/target:winexe','/platform:x64','/optimize+','/langversion:5','/codepage:65001','/win32icon:src\icon.ico','/win32manifest:src\app.manifest','/r:System.dll','/r:System.Core.dll','/r:System.Xaml.dll','/r:System.Web.Extensions.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:Microsoft.VisualBasic.dll',"/r:$libPath\WPF\PresentationCore.dll","/r:$libPath\WPF\PresentationFramework.dll","/r:$libPath\WPF\WindowsBase.dll")
if($TestBuild){ $options+='/define:CHECK','/out:build\native\Verify.exe','tests\NativeCheck.cs','tests\DeleteCheck.cs','tests\OrderCheck.cs','tests\UpgradeCheck.cs' }
else { $options+='/out:build\native\Tick.exe' }
# Pack the private typefaces as WPF resources for both entry assemblies.
$assembly = if ($TestBuild) { 'Verify' } else { 'Tick' }
$fontResource=Join-Path (Get-Location).Path "build\native\$assembly.g.resources"
$writer=[System.Resources.ResourceWriter]::new($fontResource)
try {
  foreach ($font in 'Inter-Regular.ttf','Inter-SemiBold.ttf','LICENSE.txt') {
    $file=(Resolve-Path -LiteralPath "native\fonts\$font").Path
    $writer.AddResource('fonts/'+$font.ToLowerInvariant(),[IO.File]::OpenRead($file),$true)
  }
} finally { $writer.Dispose() }
$options+="/resource:$fontResource,$assembly.g.resources"
$old=$env:LIB
try {
 $env:LIB=''
 & $compiler @options native\*.cs
 if($LASTEXITCODE -ne 0){throw 'Build failed'}
} finally {$env:LIB=$old}

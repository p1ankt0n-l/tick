# Windows desktop build. The old web prototype is no longer used or bundled.
param([switch]$QA)
$ErrorActionPreference='Stop'
& "$PSScriptRoot\native\build.ps1" -TestBuild:$QA
if(!$QA) {
  $dir=Join-Path $PSScriptRoot 'dist'
  [IO.Directory]::CreateDirectory($dir) | Out-Null
  Copy-Item -LiteralPath "$PSScriptRoot\build\native\Tick.exe" -Destination "$dir\Tick.exe"
}

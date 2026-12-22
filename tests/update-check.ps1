param([switch]$Live)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$dir=New-Item -ItemType Directory -Path ('build\update-check-'+[guid]::NewGuid().ToString('N'))
$exe=Join-Path $dir.FullName 'Tick.exe'
$old=$env:LIB
try {
    $env:LIB=''
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /platform:x64 "/out:$exe" /r:System.Web.Extensions.dll native\Updates.cs tests\update-check.cs
    if($LASTEXITCODE){throw 'Test compilation failed'}
    $parameters=@((Resolve-Path 'build\native\Tick.exe').Path)
    if($Live){$parameters+='--live'}
    & $exe @parameters
    if($LASTEXITCODE){throw 'Update test failed'}
} finally { $env:LIB=$old }

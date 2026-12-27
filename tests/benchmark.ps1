param([switch]$Baseline)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$base=(Get-Location).Path
$target=Join-Path $base ('build\perf-'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($target) | Out-Null
if($Baseline) {
  git archive --format=zip --output="$target\source.zip" v2.5.1 native src
  if ($LASTEXITCODE) { throw 'Baseline archive failed' }
  Expand-Archive -LiteralPath "$target\source.zip" -DestinationPath $target
} else {
  Copy-Item -LiteralPath .\native,.\src -Destination $target -Recurse
}
[IO.Directory]::CreateDirectory("$target\tests") | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot\Benchmark.cs" -Destination "$target\tests\NativeCheck.cs"
foreach ($name in 'DeleteCheck','OrderCheck','UpgradeCheck') {[IO.File]::WriteAllText("$target\tests\$name.cs",'')}
& "$target\native\build.ps1" -TestBuild
Set-Location -LiteralPath $base
$job=Start-Process -FilePath "$target\build\native\Verify.exe" -WindowStyle Hidden -PassThru
if (!$job.WaitForExit(60000)){throw 'Benchmark timed out'}
$out=Join-Path $target ('build\native\native-test-'+$job.Id+'\result.txt')
Write-Output $out
$lines=Get-Content -LiteralPath $out
$lines
if($lines[-1] -ne 'PASS'){throw 'Benchmark failed'}

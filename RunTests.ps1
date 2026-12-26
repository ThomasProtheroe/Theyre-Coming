<#
Runs the project's automated tests (Unity Test Framework, edit-mode runner) in batch mode and prints
a summary. Unity must not have this project open.

  .\RunTests.ps1                      all tests
  .\RunTests.ps1 -Filter RulesTests   only tests whose name matches (class or test name, regex)

Tests live in Assets/Editor/Tests:
  DataValidationTests  CSV/prefab/scene checks (known issues reported as warnings, not failures)
  RulesTests           wave generation, scavenging, recipes (no scene, a few seconds)
  CoopTests            two-player endless: HUDs, cameras, items, enemy targeting, revives (about 30s)
  StoryLoopTests       plays intro -> prep -> night 1 -> downtime -> sleep -> night 2 (about a minute)

Full results: Logs/TestResults/results.xml (NUnit XML) and Logs/TestResults/unity.log.
Exit code: 0 all passed, 1 failures, 2 couldn't run.
#>
param([string]$Filter = "")

$ErrorActionPreference = "Stop"
$project = $PSScriptRoot

$version = (Select-String -Path "$project\ProjectSettings\ProjectVersion.txt" -Pattern '^m_EditorVersion: (.+)$').Matches[0].Groups[1].Value.Trim()
$unity = "C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe"
if (-not (Test-Path $unity)) { Write-Host "Unity $version not found at $unity (install it through Unity Hub)" -ForegroundColor Red; exit 2 }

# Unity holds Temp\UnityLockfile open while the project is open in the editor
$lock = "$project\Temp\UnityLockfile"
if (Test-Path $lock) {
    try { $f = [System.IO.File]::Open($lock, 'Open', 'ReadWrite', 'None'); $f.Close() }
    catch { Write-Host "The project is open in the Unity editor. Close it (or run the tests from Window > General > Test Runner)." -ForegroundColor Red; exit 2 }
}

$out = "$project\Logs\TestResults"
New-Item -ItemType Directory -Force $out | Out-Null
$results = "$out\results.xml"
$log = "$out\unity.log"
Remove-Item $results -ErrorAction SilentlyContinue

$unityArgs = @('-batchmode', '-projectPath', "`"$project`"", '-runTests', '-testPlatform', 'EditMode',
               '-testResults', "`"$results`"", '-logFile', "`"$log`"")
if ($Filter) { $unityArgs += @('-testFilter', "`"$Filter`"") }

Write-Host "Running tests with Unity $version$(if ($Filter) { " (filter: $Filter)" })..."
$started = Get-Date
$p = Start-Process -FilePath $unity -ArgumentList $unityArgs -PassThru -Wait
$elapsed = [int]((Get-Date) - $started).TotalSeconds

if (-not (Test-Path $results)) {
    Write-Host "No results after ${elapsed}s (Unity exit code $($p.ExitCode)). Compile errors or a crash? Last log lines:" -ForegroundColor Red
    Select-String -Path $log -Pattern 'error CS|Exception|Aborting' | Select-Object -Last 15 | ForEach-Object { "  " + $_.Line }
    exit 2
}

[xml]$xml = Get-Content $results
$run = $xml.'test-run'
$cases = $xml.SelectNodes('//test-case')
$failed = @($cases | Where-Object { $_.result -eq 'Failed' })
$warned = @($cases | Where-Object { ($_.output.'#cdata-section' | Out-String) -match 'KNOWN ISSUE' })

foreach ($c in $failed) {
    Write-Host "FAIL  $($c.fullname)" -ForegroundColor Red
    $msg = ($c.failure.message.'#cdata-section' | Out-String).Trim()
    if ($msg) { $msg -split "`n" | Select-Object -First 12 | ForEach-Object { "      " + $_.TrimEnd() } }
}
foreach ($c in $warned) {
    Write-Host "WARN  $($c.fullname)" -ForegroundColor Yellow
    ($c.output.'#cdata-section' | Out-String) -split "`n" | Where-Object { $_ -match 'KNOWN ISSUE' } | ForEach-Object { "      " + $_.Trim() }
}

$color = if ($failed.Count -gt 0) { 'Red' } else { 'Green' }
Write-Host ("{0} tests: {1} passed, {2} failed, {3} with known issues, {4} skipped  ({5}s)" -f `
    $run.total, $run.passed, $failed.Count, $warned.Count, $run.skipped, $elapsed) -ForegroundColor $color
Write-Host "Details: $results"
if ($failed.Count -gt 0) { exit 1 } else { exit 0 }

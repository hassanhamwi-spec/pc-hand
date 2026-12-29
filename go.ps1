# go.ps1 : one call = hands and eyes, on top of hand.exe (its guards stay; this never adds --approved).
#   .\go.ps1 [-s NAME] [-n] "step" "step" ...   do the steps, settle, show a short screen
#   .\go.ps1 -f NAME [value ...]                replay a kept flow; typed text becomes $1 $2, also inside its checks
#   A step "look" shows the screen there; only what is new since the last look is printed.
#   -s keeps the flow only if every step passed and it has a check (wait or gone). -n: no last screen.
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = $PSScriptRoot; $flows = Join-Path $root 'flows'
if (-not (Test-Path $flows)) { New-Item -ItemType Directory $flows | Out-Null }
$sw = [Diagnostics.Stopwatch]::StartNew()
$a = @($args); $save = ''; $replay = ''; $noScreen = $false
while ($a.Count -and $a[0] -match '^-[sfn]$') {
  $flag = $a[0]; $a = @($a | Select-Object -Skip 1)
  if ($flag -eq '-n') { $noScreen = $true; continue }
  if (-not $a.Count) { "$flag needs a value"; exit 1 }
  if ($flag -eq '-s') { $save = $a[0] } else { $replay = $a[0] }
  $a = @($a | Select-Object -Skip 1)
}
foreach ($n in @($save, $replay)) { if ($n -and $n -notmatch '^[\w\-]+$') { "bad flow name: $n"; exit 1 } }
if ($replay) {
  $file = Join-Path $flows "$replay.txt"
  if (-not (Test-Path $file)) { "no flow: $replay. kept: " + ((Get-ChildItem $flows -Filter *.txt).BaseName -join ', '); exit 1 }
  $steps = @(Get-Content $file -Encoding UTF8 | Where-Object { $_ } | ForEach-Object {
    $line = $_
    foreach ($m in [regex]::Matches($_, '\$(\d+)')) {
      $i = [int]$m.Groups[1].Value - 1
      if ($i -ge $a.Count) { throw "missing value $($i + 1)" }
      $line = $line.Replace($m.Value, ($a[$i] -replace "`r?`n", '\n'))
    }
    $line
  })
} else { $steps = @($a) }
if (-not $steps.Count) { 'no steps'; exit 1 }

$seen = New-Object Collections.Generic.HashSet[string]
$script:block = $null
function Flush {
  if ($null -eq $script:block) { return }
  $texts = New-Object Collections.Generic.List[string]; $buttons = New-Object Collections.Generic.List[string]
  $row = New-Object Collections.Generic.List[string]
  foreach ($line in $script:block) {
    if ($line -notmatch '^\d+ (.*?)(?:  id:(.*?))?  -?\d+,-?\d+$') { continue }
    $body = $Matches[1]; $id = "$($Matches[2])"
    if ($id -match '^view_\d+$') { if ($body -match '^\[field\]') { $texts.Add($body) }; continue }
    if ($id -match '^(Minimize|Maximize|Close)$' -or $body -match '\[grey\]|^\[tabitem\]') { continue }
    if ($body -match '^\[dataitem\] ?(.*)$') { $cell = $Matches[1].Trim(); if ($cell) { $row.Add($cell) } elseif ($row.Count) { $texts.Add($row -join ' / '); $row.Clear() }; continue }
    if ($row.Count) { $texts.Add($row -join ' / '); $row.Clear() }
    if ($body -match '^\[button\] ?(.*)$') { $b = $Matches[1].Trim(); if (-not $b) { $b = "id:$id" }; $buttons.Add($b) } else { $texts.Add($body) }
  }
  if ($row.Count) { $texts.Add($row -join ' / ') }
  $texts | Where-Object { $seen.Add("t:$_") } | Select-Object -First 60
  $new = @($buttons | Where-Object { $seen.Add("b:$_") } | Select-Object -First 60)
  if ($new.Count) { 'buttons: ' + ($new -join ' | ') }
  $script:block = $null
}
function Show($lines) {
  foreach ($line in $lines) {
    if ($line -match '^ok \d+ms see\b.*?(?:-> (.*))?$') { Flush; "--- $($Matches[1])"; $script:block = New-Object Collections.Generic.List[string]; continue }
    if ($line -match '^\d+ ' -and $null -ne $script:block) { $script:block.Add($line); continue }
    Flush
    if ($line -notmatch '^ok \d+ms (quiet|settle|wait|gone|tap|click|type|add|key|open|in|clear|scroll|seek)\b') { $line }
  }
  Flush
}
$run = @('quiet') + @($steps | ForEach-Object { if ($_ -eq 'look') { 'settle'; 'see' } else { $_ } })
if (-not $noScreen -and $steps[-1] -ne 'look') { $run += @('settle', 'see') }
$tmp = Join-Path $env:TEMP ("go-" + $PID + ".txt")
[IO.File]::WriteAllLines($tmp, [string[]]$run)
try { $out = @(& "$root\hand.exe" "@$tmp"); $rc = $LASTEXITCODE } finally { Remove-Item $tmp -ErrorAction SilentlyContinue }
Show $out
if ($rc -ne 0 -and -not $noScreen) { 'screen where it stopped:'; Show (@(& "$root\hand.exe" "see")) }
if ($save -and $rc -eq 0) {
  if (-not ($steps -match '^(wait|gone) ')) { 'not kept: no check step (wait or gone)' }
  else {
    $values = New-Object Collections.Generic.List[string]
    $kept = @($steps | ForEach-Object {
      if ($_ -match '^(type|add) (.+)$') { $values.Add($Matches[2]); "$($Matches[1]) `$$($values.Count)" }
      elseif ($_ -match '^(wait|gone) ') { $line = $_; for ($i = 0; $i -lt $values.Count; $i++) { $line = $line.Replace($values[$i], "`$$($i + 1)") }; $line }
      else { $_ }
    })
    [IO.File]::WriteAllLines((Join-Path $flows "$save.txt"), [string[]]$kept); "kept flow: $save"
  }
}
"--- $($sw.ElapsedMilliseconds) ms (exit $rc)"
exit $rc

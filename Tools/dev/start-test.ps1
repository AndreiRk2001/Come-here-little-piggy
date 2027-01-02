# Starts a clean 4-player Multiplayer Play Mode scenario and (optionally) chooses the characters.
#   .\Tools\dev\start-test.ps1                       # characters chosen: host Wolf, others the three Pigs
#   .\Tools\dev\start-test.ps1 -Roles "1,2,3,0"        # roles per client (0 Wolf, 1 Nif-Nif, 2 Nuf-Nuf, 3 Naf-Naf); client 0 = host
#   .\Tools\dev\start-test.ps1 -NoChoose             # leave everybody on the selection screen
# Needs the Unity Editor open on this project (the `unity` CLI talks to it). Run from the project root, or from anywhere.
param([string]$Roles = "0,1,2,3", [switch]$NoChoose)
$RoleList = $Roles -split "," | ForEach-Object { [int]$_.Trim() }
$d = $PSScriptRoot
function Ev($f) { (unity command eval --file ((Join-Path $d $f) -replace "\\", "/") --result-only 2>&1 | Out-String).Trim() }
function Choose($cid, $val) {
    $c = (Get-Content (Join-Path $d "choose-character.template.cs") -Raw).Replace("__CID__", "$cid").Replace("__VAL__", "$val")
    $tmp = ((Join-Path $env:TEMP "piggy-choose.cs") -replace "\\", "/"); Set-Content $tmp -Encoding utf8 -Value $c
    (unity command eval --file $tmp --result-only 2>&1 | Out-String).Trim() | Out-Null
}
unity command editor.playmode stop_scenario 2>&1 | Out-Null
Ev "save-scene.cs" | Out-Null                                   # always save before Play (an unsaved scene blocks everything)
Ev "autostart-once.cs" | Out-Null                              # the real main menu would wait for a click: let the test start the network by itself
unity command editor.playmode start_scenario 2>&1 | Out-Null
$join = (Join-Path $d "join.cs") -replace "\\", "/"
$deadline = (Get-Date).AddMinutes(2)
do {
    Start-Sleep 2; $r = Ev "status.cs"
    # a clone tries to join only once by itself, often before the host is ready: ask again the ones that are not in
    if ($r -match "listening=True" -and $r -notmatch "clients=4") { foreach ($n in 2, 3, 4) { unity command --instance "Player $n" eval --file $join --result-only 2>&1 | Out-Null } }
} while ($r -notmatch "clients=4" -and (Get-Date) -lt $deadline)
"status: $r"
if (-not $NoChoose) {
    Start-Sleep 3
    for ($i = 0; $i -lt 4; $i++) { Choose $i $RoleList[$i] }
    $deadline = (Get-Date).AddSeconds(40)
    do { Start-Sleep 2; $s = Ev "lobby-status.cs" } while ($s -notmatch "started=True" -and (Get-Date) -lt $deadline)
    "lobby: $s"
}
"console: " + ((unity command console status --result-only | Select-String '"consoleErrors"|"consoleWarnings"' | ForEach-Object { $_.Line.Trim() }) -join " ")

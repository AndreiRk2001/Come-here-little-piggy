# After editing/saving the scene: stop the scenario, then run this so Player 2-4 open the latest Main.unity.
$d = $PSScriptRoot
unity command editor.playmode stop_scenario 2>&1 | Out-Null
foreach ($p in "Player 2", "Player 3", "Player 4") { "$p : " + (unity command --instance $p eval --file (Join-Path $d "reload-scene.cs") --result-only 2>&1 | Out-String).Trim() }

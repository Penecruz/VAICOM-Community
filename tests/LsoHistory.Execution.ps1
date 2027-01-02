# Run after building VAICOM.Light: powershell -ExecutionPolicy Bypass -File tests\LsoHistory.Execution.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $root 'VAICOM.Light\bin\Debug\net472\VAICOMPRO.dll'))
$historyType = $assembly.GetType('VAICOM.Extensions.Kneeboard.LsoHistory', $true)
$bridgeType = $assembly.GetType('VAICOM.Extensions.Kneeboard.OpenKneeboardBridge', $true)
$contextType = $historyType.GetNestedType('Context', [Reflection.BindingFlags]'NonPublic')
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$prefix = Join-Path $PSScriptRoot ('lso-check-' + [Guid]::NewGuid().ToString('N'))
$path = $prefix + '.json'
$other = $prefix + '-other.json'
$blocked = $prefix + '-blocker'
function Check($condition, $message) { if (-not $condition) { throw $message } }
function Call($name, [object[]]$arguments) {
	if ($name -eq 'Action' -and $arguments.Length -eq 3) { $arguments += $null }
	for ($i = 0; $i -lt $arguments.Length; $i++) { if ($null -ne $arguments[$i]) { $arguments[$i] = $arguments[$i].PSObject.BaseObject } }
	return $historyType.GetMethod($name, $flags).Invoke($null, $arguments)
}
function Context($identity, $dayNight, $connected = $true) {
	$context = [Activator]::CreateInstance($contextType, $true)
	$context.Connected = $connected; $context.MissionIdentity = $identity
	$context.MissionDateTime = '2024-06-21 12:00:00'; $context.MissionDay = 1; $context.Aircraft = 'F/A-18C'; $context.DayNight = $dayNight
	return $context
}
function Packet($text) { return @{ event = 'landing_quality_mark'; attribution = 'local_player'; comment = $text; place = 'CVN-71' } | ConvertTo-Json -Compress }
function Snapshot($p, $context) { return (Call 'Snapshot' @($p, $true, $context)) }
try {
	$defaults = $assembly.GetType('VAICOM.Settings.Configs', $true).GetField('Defaultconfig').GetValue($null)
	Check (-not $defaults.OpenKneeboard_LsoEnabled) 'LSO must default off'
	$day = Context 'mission|start1' 'Day'
	$night = Context 'mission|start1' 'Night'
	Check (-not (Call 'Snapshot' @($path, $false, $day)).Enabled) 'Snapshot disabled flag'
	Check ((Snapshot $path $day).Enabled) 'Snapshot enabled flag'
	Check (-not (Call 'Action' @($path, 'start', (Context 'mission|start1' 'Day' $false)))) 'Disconnected start accepted'
	Check ((Snapshot $path $day).Error -match 'Connect') 'Disconnected start error missing'
	Check (-not (Call 'Action' @($path, 'end', $day))) 'End without CQ accepted'
	Check ((Snapshot $path $day).Error -match 'No active') 'Missing end error'
	Check (-not (Call 'Action' @($path, 'invalid', $day))) 'Invalid action accepted'
	Check ((Snapshot $path $day).Error -match 'Unknown LSO action') 'Missing invalid action error'
	Check (Call 'Action' @($path, 'start', $day)) 'Start failed'
	$comments = @('LSO: GRADE:(OK) : WX  WIRE# 3[BC]', 'LSO: GRADE:--- : _LULIM_  WIRE# 3[BC]', 'LSO: GRADE:_OK_ : bolter', 'LSO: GRADE:WO : waveoff', 'LSO: GRADE:OK : WIRE# 5')
	foreach ($comment in $comments) { Call 'Record' @($path, (Packet $comment), $day) }
	Call 'Record' @($path, (Packet 'LSO: GRADE:OK : WIRE# 4'), $night)
	$snapshot = Snapshot $path $day
	Check ($snapshot.Passes.Count -eq 6) 'Expected six recorded passes'
	Check ($snapshot.Passes[0].Grade -eq '(OK)' -and $snapshot.Passes[0].Wire -eq '3' -and $snapshot.Passes[0].RawComment -ceq $comments[0]) 'First supplied DCS log parsed incorrectly'
	Check ($snapshot.Passes[1].Grade -eq '---' -and $snapshot.Passes[1].Wire -eq '3' -and $snapshot.Passes[1].RawComment -ceq $comments[1]) 'Second supplied DCS log parsed incorrectly'
	Check ($snapshot.Passes[2].Grade -eq '_OK_' -and $snapshot.Passes[2].Wire -eq 'Bolter' -and $snapshot.Passes[3].Wire -eq 'Unknown' -and $snapshot.Passes[4].Wire -eq 'Unknown') 'Bolter, missing/invalid wire or underscore grade incorrect'
	Check ($snapshot.Passes[0].Case -eq 'CASE I' -and $snapshot.Passes[5].Case -eq 'CASE I' -and $snapshot.Passes[5].DayNight -eq 'Night') 'DCS case or night incorrect'
	Check ($snapshot.Sessions[0].DayNight -eq 'Mixed') 'Mixed session not detected'
	Check (Call 'Action' @($path, 'end', $day)) 'End failed'
	Call 'Record' @($path, (Packet 'LSO: GRADE:OK'), (Context 'mission|start1' $null))
	Check ((Snapshot $path $day).Passes[6].DayNight -eq 'Unknown') 'Missing day/night should be Unknown'
	[void](Snapshot $other $day)
	$reloaded = Snapshot $path $day
	Check ($reloaded.Sessions[0].Status -eq 'Ended' -and $reloaded.Passes.Count -eq 7 -and $null -eq $reloaded.Passes[6].SessionId) 'Persistence reload failed'
	Check (Call 'Action' @($path, 'start', $day)) 'Second start failed'
	$changed = Context 'mission|start2' 'Day'
	Check ((Snapshot $path $changed).Sessions[1].Status -eq 'Interrupted') 'Mission identity change did not interrupt'
	Check (Call 'Action' @($path, 'start', $changed)) 'Restarted mission start failed'
	Call 'Interrupt' @($path)
	Check ((Snapshot $path $changed).Sessions[2].Status -eq 'Interrupted') 'Event interruption failed'
	Check (Call 'Action' @($path, 'start', $changed)) 'Start before reload failed'
	[void](Snapshot $other $day)
	Check ((Snapshot $path $changed).Sessions[3].Status -eq 'Interrupted') 'Reload interruption failed'
	$deletePath = $prefix + '-delete.json'
	Call 'Record' @($deletePath, (Packet 'LSO: GRADE:OK'), $day)
	$standalone = (Snapshot $deletePath $day).Passes[0].Id
	Check (Call 'Action' @($deletePath, 'start', $day)) 'Delete test CQ start failed'
	Call 'Record' @($deletePath, (Packet 'LSO: GRADE:OK : WIRE# 2'), $day)
	$first = Snapshot $deletePath $day
	$sessionId = $first.Sessions[0].Id; $linked = $first.Passes[1].Id
	Check (-not (Call 'Action' @($deletePath, 'delete-pass', $day, $linked))) 'Active CQ pass deletion accepted'
	Check (-not (Call 'Action' @($deletePath, 'delete-session', $day, $sessionId))) 'Active session deletion accepted'
	Check (-not (Call 'Action' @($deletePath, 'delete-pass', $day, 'missing'))) 'Missing pass deletion accepted'
	Check (-not (Call 'Action' @($deletePath, 'delete-session', $day, ''))) 'Missing session ID accepted'
	Check (Call 'Action' @($deletePath, 'end', $day)) 'Delete test CQ end failed'
	Check (-not (Call 'Action' @($deletePath, 'delete-pass', $day, $linked))) 'Ended CQ pass deletion accepted'
	Check (Call 'Action' @($deletePath, 'start', $day)) 'Second delete test CQ start failed'
	Call 'Record' @($deletePath, (Packet 'LSO: GRADE:OK : WIRE# 1'), $day)
	$second = Snapshot $deletePath $day
	$secondId = $second.Sessions[1].Id; $secondPass = $second.Passes[2].Id
	$lockedDelete = [IO.File]::Open($deletePath + '.new', [IO.FileMode]::Create, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
	try { Check (-not (Call 'Action' @($deletePath, 'delete-session', $day, $sessionId))) 'Failed delete reported success' } finally { $lockedDelete.Dispose() }
	Check ((Snapshot $deletePath $day).Sessions.Count -eq 2 -and (Snapshot $deletePath $day).Passes.Count -eq 3) 'Failed delete was not rolled back'
	Check (Call 'Action' @($deletePath, 'delete-session', $day, $sessionId)) 'Ended session delete failed while another CQ active'
	$remaining = Snapshot $deletePath $day
	Check ($remaining.Sessions.Count -eq 1 -and $remaining.Sessions[0].Id -eq $secondId -and $remaining.Passes.Count -eq 2 -and $remaining.Passes[0].Id -eq $standalone -and $remaining.Passes[1].Id -eq $secondPass) 'Session deletion affected other history'
	Check (Call 'Action' @($deletePath, 'delete-pass', $day, $standalone)) 'Standalone pass delete failed'
	[void](Snapshot $other $day)
	$remaining = Snapshot $deletePath $day
	Check ($remaining.Sessions.Count -eq 1 -and $remaining.Sessions[0].Id -eq $secondId -and $remaining.Passes.Count -eq 1 -and $remaining.Passes[0].Id -eq $secondPass) 'Targeted deletes did not persist'
	$eventPath = $prefix + '-events.json'
	$eventDay1 = Context 'mission-events' 'Day'
	$eventDay2 = Context 'mission-events' 'Day'; $eventDay2.MissionDay = 2; $eventDay2.MissionDateTime = '2024-06-22 00:01:00'
	Call 'Record' @($eventPath, (Packet 'LSO: GRADE:OK'), $eventDay1)
	Check (Call 'Action' @($eventPath, 'start', $eventDay1)) 'Event CQ start failed'
	Call 'Record' @($eventPath, (Packet 'LSO: GRADE:OK'), $eventDay1)
	$eventCq = Snapshot $eventPath $eventDay1
	Check ($null -eq $eventCq.Passes[1].Event -and $eventCq.Passes[1].SessionId -eq $eventCq.Sessions[0].Id) 'CQ pass event was assigned incorrectly'
	Check (Call 'Action' @($eventPath, 'end', $eventDay1)) 'Event CQ end failed'
	Check (Call 'Action' @($eventPath, 'delete-session', $eventDay1, $eventCq.Sessions[0].Id)) 'Event CQ deletion failed'
	Call 'Record' @($eventPath, (Packet 'LSO: GRADE:OK'), $eventDay1)
	$events = Snapshot $eventPath $eventDay1
	Check ($events.Passes[0].Event -eq '1A' -and $events.Passes[1].Event -eq '1B') 'First day event sequence incorrect'
	Check (Call 'Action' @($eventPath, 'delete-pass', $eventDay1, $events.Passes[0].Id)) 'Event deletion failed'
	[void](Snapshot $other $day)
	Call 'Record' @($eventPath, (Packet 'LSO: GRADE:OK'), $eventDay1)
	Call 'Record' @($eventPath, (Packet 'LSO: GRADE:OK'), $eventDay2)
	Call 'Record' @($eventPath, (Packet 'LSO: GRADE:OK'), $eventDay2)
	$events = Snapshot $eventPath $eventDay2
	Check ($events.Passes[0].Event -eq '1B' -and $events.Passes[1].Event -eq '1C' -and $events.Passes[2].Event -eq '2A' -and $events.Passes[3].Event -eq '2B') 'Event sequence did not persist or advance at midnight'
	$eventOtherMission = Context 'another-mission' 'Day'
	Call 'Record' @($eventPath, (Packet 'LSO: GRADE:OK'), $eventOtherMission)
	$unknownDay = Context 'missing-date' 'Day'; $unknownDay.MissionDay = 0
	Call 'Record' @($eventPath, (Packet 'LSO: GRADE:OK'), $unknownDay)
	$events = Snapshot $eventPath $eventDay1
	Check ($events.Passes[4].Event -eq '1A' -and $events.Passes[5].Event -eq 'Unknown') 'Mission scope or missing-date event incorrect'
	$eventLocked = [IO.File]::Open($eventPath + '.new', [IO.FileMode]::Create, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
	try { Call 'Record' @($eventPath, (Packet 'LSO: GRADE:OK'), $eventDay1) } finally { $eventLocked.Dispose() }
	Call 'Record' @($eventPath, (Packet 'LSO: GRADE:OK'), $eventDay1)
	Check ((Snapshot $eventPath $eventDay1).Passes[6].Event -eq '1D') 'Failed write consumed an event number'
	1..22 | ForEach-Object { Call 'Record' @($eventPath, (Packet 'LSO: GRADE:OK'), $eventDay1) }
	Call 'Record' @($eventPath, (Packet 'LSO: GRADE:OK'), $eventDay1)
	Check ((Snapshot $eventPath $eventDay1).Passes[29].Event -eq '1AA') 'Alphabetic event rollover incorrect'
	Check (Call 'Action' @($eventPath, 'clear', $eventDay1)) 'Event history clear failed'
	Call 'Record' @($eventPath, (Packet 'LSO: GRADE:OK'), $eventDay1)
	Check ((Snapshot $eventPath $eventDay1).Passes[0].Event -eq '1A') 'Clear history did not reset events'
	# Seed near the limits, then exercise the actual mutation and trimming paths.
	$sessions = @(1..100 | ForEach-Object { @{ Id = "s$_"; Status = 'Ended'; DayNight = 'Unknown' } })
	$passes = @(1..2000 | ForEach-Object { @{ Id = "p$_"; SessionId = $null; Grade = 'OK'; Wire = 'Unknown' } })
	@{ Sessions = $sessions; Passes = $passes } | ConvertTo-Json -Depth 6 -Compress | Set-Content -LiteralPath $other -Encoding UTF8
	[void](Snapshot $path $day); [void](Snapshot $other $day)
	Check (Call 'Action' @($other, 'start', $day)) 'Bounded session start failed'
	Call 'Record' @($other, (Packet 'LSO: GRADE:OK'), $day)
	$bounded = Snapshot $other $day
	Check ($bounded.Sessions.Count -eq 100 -and $bounded.Sessions[0].Id -eq 's2' -and $bounded.Passes.Count -eq 2000 -and $bounded.Passes[0].Id -eq 'p2') 'History bounds failed'
	# Force a real filesystem failure; the pass must not appear and the warning must survive later validation.
	Set-Content -LiteralPath $blocked -Value 'not a directory'
	$failurePath = Join-Path $blocked 'history.json'
	Call 'Record' @($failurePath, (Packet 'LSO: GRADE:OK'), $day)
	$failed = Snapshot $failurePath $day
	Check ($failed.Passes.Count -eq 0 -and $failed.Error -match 'not recorded') 'Failed recording was reported as successful'
	[void](Call 'Action' @($failurePath, 'end', $day))
	Check ((Snapshot $failurePath $day).Error -match 'not recorded') 'Failed recording warning was cleared'
	$retryPath = $prefix + '-retry.json'
	$locked = [IO.File]::Open($retryPath + '.new', [IO.FileMode]::Create, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
	try { Call 'Record' @($retryPath, (Packet 'LSO: GRADE:OK'), $day) } finally { $locked.Dispose() }
	Call 'Record' @($retryPath, (Packet 'LSO: GRADE:OK : WIRE# 1'), $day)
	$retry = Snapshot $retryPath $day
	Check ($retry.Passes.Count -eq 1 -and $retry.Passes[0].Wire -eq '1' -and $retry.Error -match 'not recorded') 'Successful later write hid the lost recording'
	# Moose debriefs as captured from a multiplayer session.
	$moosePath = $prefix + '-moose.json'
	function MoosePacket($text) { return @{ event = 'moose_grade'; attribution = 'local_player'; comment = $text } | ConvertTo-Json -Compress }
	Check (Call 'Action' @($moosePath, 'start', $day)) 'Moose CQ start failed'
	Call 'Record' @($moosePath, (@{ event = 'land'; attribution = 'local_player'; place = 'USS George Washington' } | ConvertTo-Json -Compress), $day)
	Call 'Record' @($moosePath, (MoosePacket "LSO: OK 4.0 PT -  (DR)IM  (H)IC (H)AR   3-wire`nTime in the groove 15.4 seconds."), $day)
	Call 'Record' @($moosePath, (MoosePacket 'LSO: -- (BOLTER) 2.5 PT -   _LUL_IM'), $day)
	Call 'Record' @($moosePath, (MoosePacket 'LSO: WOFD n/a PT - Foul deck'), $day)
	Call 'Record' @($moosePath, (MoosePacket "LSO: OK 4.0 PT - 3-wire`nRecovery Case: 2"), $day)
	Call 'Record' @($moosePath, (MoosePacket "LSO: _OK_ 5.0 PT - 3-wire`nCASE III"), $night)
	Call 'Record' @($moosePath, (MoosePacket 'LSO: Welcome aboard.'), $day)
	$moose = Snapshot $moosePath $day
	Check ($moose.Passes.Count -eq 5) 'Expected five Moose passes'
	Check ($moose.Passes[0].Source -eq 'LSO(M)' -and $moose.Passes[0].Grade -eq 'OK' -and $moose.Passes[0].Wire -eq '3' -and $moose.Passes[0].Carrier -eq 'USS George Washington' -and $moose.Passes[0].Case -eq 'Unknown') 'Moose trap parsed incorrectly'
	Check ($moose.Passes[1].Grade -eq '-- (BOLTER)' -and $moose.Passes[1].Wire -eq 'Bolter' -and $moose.Passes[1].Carrier -eq 'USS George Washington') 'Moose bolter parsed incorrectly'
	Check ($moose.Passes[2].Grade -eq 'WOFD' -and $moose.Passes[2].Case -eq 'Unknown') 'Moose foul deck parsed incorrectly'
	Check ($moose.Passes[3].Case -eq 'CASE II' -and $moose.Passes[4].Case -eq 'CASE III' -and $moose.Passes[4].DayNight -eq 'Night') 'Explicit Moose recovery case parsed incorrectly'
	[void](Snapshot $path $day)
	$mooseReloaded = Snapshot $moosePath $day
	Check ($mooseReloaded.Passes[1].Wire -eq 'Bolter' -and $mooseReloaded.Passes[4].Case -eq 'CASE III') 'Moose case or bolter did not persist'
	$legacyPath = $prefix + '-legacy.json'
	@{ Sessions = @(); Passes = @(
		@{ Id = 'dcs'; Grade = '---'; Wire = 'Unknown'; RawComment = 'LSO: GRADE:--- : bolter' },
		@{ Id = 'moose'; Source = 'LSO(M)'; Grade = '-- (BOLTER)'; Wire = 'Unknown'; RawComment = 'LSO: -- (BOLTER) 2.5 PT - CASE 1' },
		@{ Id = 'invalid'; Source = 'LSO(M)'; Grade = 'OK'; Wire = '3'; RawComment = 'LSO: OK 4.0 PT - Case 12, bolter' }
	) } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $legacyPath -Encoding UTF8
	$legacy = Snapshot $legacyPath $day
	Check ($legacy.Passes[0].Case -eq 'CASE I' -and $legacy.Passes[0].Wire -eq 'Bolter' -and $null -eq $legacy.Passes[0].Event) 'Legacy DCS pass not normalized'
	Check ($legacy.Passes[1].Case -eq 'CASE I' -and $legacy.Passes[1].Wire -eq 'Bolter') 'Legacy Moose pass not normalized'
	Check ($legacy.Passes[2].Case -eq 'Unknown' -and $legacy.Passes[2].Wire -eq '3') 'Invalid case or explicit wire not preserved'
	$modexPath = $prefix + '-modex.json'
	$modexContext = Context 'modex-mission' 'Day'; $modexContext.Modex = '051'
	Call 'Record' @($modexPath, (Packet 'LSO: GRADE:OK'), $modexContext)
	Call 'Record' @($modexPath, (MoosePacket 'LSO: OK 4.0 PT - 3-wire'), $modexContext)
	Call 'Record' @($modexPath, (@{ event = 'landing_quality_mark'; attribution = 'local_player'; comment = 'LSO: GRADE:OK'; modex = '511' } | ConvertTo-Json -Compress), $modexContext)
	foreach ($invalidModex in @('000', '51', '51A', '5111', 'Unknown')) {
		$modexContext.Modex = $invalidModex
		Call 'Record' @($modexPath, (Packet 'LSO: GRADE:OK'), $modexContext)
	}
	$modexPasses = (Snapshot $modexPath $modexContext).Passes
	Check ($modexPasses[0].Modex -eq '051' -and $modexPasses[1].Modex -eq '051' -and $modexPasses[2].Modex -eq '511') 'DCS or Moose modex capture incorrect'
	Check (@($modexPasses | Select-Object -Skip 3 | Where-Object { $_.Modex -ne 'Unknown' }).Count -eq 0) 'Invalid modex accepted'
	[void](Snapshot $other $day)
	Check ((Snapshot $modexPath $modexContext).Passes[0].Modex -eq '051') 'Modex did not persist'
	Check ($legacy.Passes[0].Modex -eq 'Unknown') 'Legacy pass modex was invented'
	# Exercise the actual bridge context using a single-player runtime snapshot.
	$runtime = New-Object 'VAICOM.Extensions.Kneeboard.OpenKneeboardBridge+OpenKneeboardBridgeRuntimeDataSnapshot'
	$runtime.ModuleConnected = $true; $runtime.HasCurrentState = $true; $runtime.CurrentModuleId = 'FA-18C_hornet'
	$runtime.CurrentStateTheatre = 'Caucasus'; $runtime.CurrentStateMissionTitle = 'Test'; $runtime.CurrentStateSortie = '43200'
	$runtime.CurrentStateMissionYear = 2024; $runtime.CurrentStateMissionMonth = 6; $runtime.CurrentStateMissionDay = 21
	$runtime.CurrentStateAircraft = 'FA-18C_hornet'; $runtime.CurrentStatePlayerModex = '511'; $runtime.HasCurrentStateBpos = $true
	$provider = [Func[VAICOM.Extensions.Kneeboard.OpenKneeboardBridge+OpenKneeboardBridgeRuntimeDataSnapshot]]{ $runtime }
	[VAICOM.Extensions.Kneeboard.OpenKneeboardBridge]::SetRuntimeDataSnapshotProvider($provider)
	$getContext = $bridgeType.GetMethod('GetLsoContext', $flags)
	$context = $getContext.Invoke($null, @())
	Check ($context.MissionDateTime -eq '2024-06-21 12:00:00' -and $context.MissionDay -eq 1 -and $context.DayNight -eq 'Day' -and $context.Modex -eq '511') 'Single-player date, modex or daylight calculation failed'
	$runtime.CurrentStateTimer = 43201
	$context = $getContext.Invoke($null, @())
	Check ($context.MissionDateTime -eq '2024-06-22 00:00:01' -and $context.MissionDay -eq 2) 'Mission day rollover failed'
	$runtime.CurrentStateTimer = 0; $runtime.CurrentStateSortie = '0'
	$context = $getContext.Invoke($null, @())
	Check ($context.DayNight -eq 'Night' -and $context.MissionIdentity -match '\|0$') 'Night or sortie identity calculation failed'
	$runtime.HasCurrentStateBpos = $false
	Check ($getContext.Invoke($null, @()).DayNight -eq 'Unknown') 'Missing position must be Unknown'
	$runtime.ModuleConnected = $false
	Check (-not $getContext.Invoke($null, @()).Connected) 'Disconnected bridge context accepted'
	Write-Output 'LSO execution checks passed.'
}
finally {
	[VAICOM.Extensions.Kneeboard.OpenKneeboardBridge]::UseVoiceAttackRuntimeDataSnapshot()
	Get-ChildItem -LiteralPath $PSScriptRoot -File | Where-Object { $_.FullName.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) } | Remove-Item -Force
}

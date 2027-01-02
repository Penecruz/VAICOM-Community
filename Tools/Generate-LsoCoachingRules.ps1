# Converts the user-maintained LSO CSVs into the embedded OKB asset.
[CmdletBinding()]
param([switch]$Check)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.VisualBasic
$root = Split-Path -Parent $PSScriptRoot
$sourceDir = Join-Path $root 'VAICOM\WIP Temp'
$output = Join-Path $root 'VAICOM\Extensions\Kneeboard\OKB\assets\OKB-LsoCoachingRules.json'
$feedbackColumns = @('ID','Deviation','Position','Combination','Title','PossibleCause','SuggestedFix','Severity','SeverityName','Enabled','ReviewStatus','ReviewerNotes')
$patternColumns = @('ID','Pattern','Start','Middle','InClose','AtRamp','Category','Interpretation','PossibleCause','SuggestedFix','ScriptedFeedback','Severity','SeverityName','Enabled','ReviewStatus','ReviewerNotes')
$positions = [ordered]@{ Start = 'X'; Middle = 'IM'; InClose = 'IC'; AtRamp = 'AR' }
$deviations = @('H','LO','F','SLO','LUL','LUR')
$feedbackDeviations = $deviations + @('WU','OS','US','AA','DL','DR','TMRD','FTP','FTD','PIO')

function Test-SectionRow([string[]]$fields, [string]$kind) {
	$titleIndex = if ($kind -eq 'feedback') { 4 } else { 6 }
	$enabledIndex = if ($kind -eq 'feedback') { 9 } elseif ($fields.Count -eq 15) { 12 } else { 13 }
	$expectedCount = if ($kind -eq 'feedback') { $feedbackColumns.Count } elseif ($fields.Count -eq 15) { 15 } else { $patternColumns.Count }
	if ($fields.Count -ne $expectedCount -or $fields[$titleIndex] -cnotmatch '^=== .+ ===$' -or $fields[$enabledIndex] -cne 'FALSE') { return $false }
	for ($i = 0; $i -lt $fields.Count; $i++) {
		if ($i -ne $titleIndex -and $i -ne $enabledIndex -and -not [string]::IsNullOrWhiteSpace($fields[$i])) { return $false }
	}
	return $true
}

function Read-RulesCsv([string]$path, [string[]]$columns, [string]$kind) {
	$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($path, (New-Object System.Text.UTF8Encoding($false, $true)), $true)
	$parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
	$parser.SetDelimiters(',')
	$parser.HasFieldsEnclosedInQuotes = $true
	$parser.TrimWhiteSpace = $false
	$rows = New-Object System.Collections.Generic.List[object]
	$ids = @{}
	$keys = @{}
	try {
		$header = $null
		while (-not $parser.EndOfData) {
			$header = $parser.ReadFields()
			if (-not (Test-SectionRow $header $kind)) { break }
		}
		if ($null -eq $header -or $header.Count -ne $columns.Count) { throw "${path}: invalid header" }
		for ($i = 0; $i -lt $columns.Count; $i++) {
			if ($header[$i] -cne $columns[$i]) { throw "${path}: expected column '$($columns[$i])' at position $($i + 1)" }
		}
		while (-not $parser.EndOfData) {
			$line = $parser.LineNumber
			$fields = $parser.ReadFields()
			if (Test-SectionRow $fields $kind) { continue }
			if ($fields.Count -ne $columns.Count) { throw "${path}:${line}: expected $($columns.Count) fields, got $($fields.Count)" }
			$row = [ordered]@{}
			for ($i = 0; $i -lt $columns.Count; $i++) { $row[$columns[$i]] = $fields[$i] }
			$optional = if ($kind -eq 'feedback') { @('ReviewerNotes','Position') } else { @('ReviewerNotes','Start','Middle','InClose','AtRamp') }
			foreach ($column in $columns) {
				if ($column -notin $optional -and [string]::IsNullOrWhiteSpace($row[$column])) { throw "${path}:${line}: $column is required" }
			}
			if (($kind -eq 'feedback' -and ($row.ID -cnotmatch '^[0-9]+$' -or $row.ID -notmatch '[1-9]')) -or ($kind -eq 'patterns' -and $row.ID -cnotmatch '^P[0-9]+$')) { throw "${path}:${line}: invalid ID '$($row.ID)'" }
			$idKey = if ($kind -eq 'feedback') { $row.ID.TrimStart('0') } else { $row.ID }
			if ($ids.ContainsKey($idKey)) { throw "${path}:${line}: duplicate ID '$($row.ID)'" }
			$ids[$idKey] = $true
			if ($row.Severity -cnotmatch '^[1-5]$') { throw "${path}:${line}: Severity must be an integer from 1 to 5" }
			$row.Severity = [int]$row.Severity
			if ($row.Enabled -cnotmatch '^(TRUE|FALSE)$') { throw "${path}:${line}: Enabled must be TRUE or FALSE" }
			$row.Enabled = $row.Enabled -ceq 'TRUE'
			if ($kind -eq 'feedback') {
				if ($row.Deviation -cnotin $feedbackDeviations -or ($row.Position -cne '' -and $row.Position -cnotin @($positions.Values)) -or $row.Combination -cne ($row.Deviation + $row.Position)) { throw "${path}:${line}: invalid deviation, position, or combination" }
				$key = $row.Combination
			} else {
				$tokens = @()
				foreach ($stage in $positions.Keys) {
					$value = $row[$stage]
					if ($value -cne '') {
						if ($value -cnotin $feedbackDeviations) { throw "${path}:${line}: invalid $stage deviation '$value'" }
						$tokens += $value + $positions[$stage]
					}
				}
				if ($tokens.Count -eq 0 -or $row.Pattern -cne ($tokens -join ' > ')) { throw "${path}:${line}: Pattern does not match stage columns" }
				$key = $row.Pattern
			}
			if ($keys.ContainsKey($key)) { throw "${path}:${line}: duplicate rule '$key'" }
			$keys[$key] = $true
			$rows.Add([pscustomobject]$row)
		}
		if ($rows.Count -eq 0) { throw "${path}: no rules" }
		return ,$rows.ToArray()
	} finally { $parser.Close() }
}

try {
	$data = [ordered]@{
		feedback = Read-RulesCsv (Join-Path $sourceDir 'VAICOM_LSO_Feedback.csv') $feedbackColumns 'feedback'
		patterns = Read-RulesCsv (Join-Path $sourceDir 'VAICOM_LSO_Patterns.csv') $patternColumns 'patterns'
	}
	$json = (ConvertTo-Json -InputObject $data -Depth 5) + [Environment]::NewLine
	if ($Check) {
		if (-not [System.IO.File]::Exists($output)) { throw "Generated asset is missing: $output" }
		$existing = ConvertFrom-Json -InputObject ([System.IO.File]::ReadAllText($output))
		if ((ConvertTo-Json -InputObject $existing -Depth 5 -Compress) -cne (ConvertTo-Json -InputObject $data -Depth 5 -Compress)) { throw "Generated asset is out of date: $output" }
		Write-Output "Verified $($data.feedback.Count) feedback and $($data.patterns.Count) pattern rules: $output"
	} else {
		[System.IO.File]::WriteAllText($output, $json, (New-Object System.Text.UTF8Encoding($false)))
		Write-Output "Generated $($data.feedback.Count) feedback and $($data.patterns.Count) pattern rules: $output"
	}
} catch {
	Write-Error $_
	exit 1
}

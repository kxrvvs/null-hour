param(
    [ValidateSet('patch', 'minor', 'major')]
    [string]$Part = 'patch'
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'tools\ProjectVersion.ps1')
$current = Get-NullHourVersion -RepositoryRoot $PSScriptRoot
$numbers = $current.Split('.') | ForEach-Object { [int]$_ }
switch ($Part) {
    'major' { $numbers[0]++; $numbers[1] = 0; $numbers[2] = 0 }
    'minor' { $numbers[1]++; $numbers[2] = 0 }
    'patch' { $numbers[2]++ }
}
if ($numbers | Where-Object { $_ -gt 65534 }) { throw 'Version component exceeds 65534.' }
$next = $numbers -join '.'
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'VERSION'), $next + [Environment]::NewLine, [Text.Encoding]::ASCII)
Write-Output "Version updated from $current to $next."

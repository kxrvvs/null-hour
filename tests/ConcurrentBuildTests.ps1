param([int]$Worker = 0, [string]$TestRoot)
$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
if ($Worker) {
    [IO.File]::WriteAllText((Join-Path $TestRoot "ready-$Worker"), 'ready')
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    while (!(Test-Path -LiteralPath (Join-Path $TestRoot 'start'))) {
        if ([DateTime]::UtcNow -gt $deadline) { throw 'Build start timed out.' }
        Start-Sleep -Milliseconds 20
    }
    $output = Join-Path $TestRoot 'shared'
    if ($Worker -eq 2) { $output = Join-Path $output '.' }
    $log = Join-Path $TestRoot "build-$Worker.log"
    try {
        & (Join-Path $repository 'build.ps1') -OutputDirectory $output *> $log
        [IO.File]::WriteAllText((Join-Path $TestRoot "pass-$Worker"), 'pass')
    } catch {
        $_ | Out-String | Add-Content -LiteralPath $log
        throw
    }
    return
}
$temporaryRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([char[]]@('\', '/'))
$testRoot = Join-Path $temporaryRoot ('NullHour-BuildTest-' + [Guid]::NewGuid().ToString('N'))
$processes = @()
try {
    New-Item -ItemType Directory -Path $testRoot | Out-Null
    foreach ($worker in 1, 2) {
        $shell = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
        $arguments = '-NoProfile -ExecutionPolicy Bypass -File "{0}" -Worker {1} -TestRoot "{2}"' -f $PSCommandPath, $worker, $testRoot
        $processes += Start-Process -FilePath $shell -ArgumentList $arguments -WindowStyle Hidden -PassThru
    }
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    while (!(Test-Path -LiteralPath (Join-Path $testRoot 'ready-1')) -or !(Test-Path -LiteralPath (Join-Path $testRoot 'ready-2'))) {
        if ([DateTime]::UtcNow -gt $deadline) { throw 'Build workers did not start.' }
        Start-Sleep -Milliseconds 50
    }
    [IO.File]::WriteAllText((Join-Path $testRoot 'start'), 'start')
    for ($i = 0; $i -lt $processes.Count; $i++) {
        if (!$processes[$i].WaitForExit(60000)) { throw 'Concurrent builds timed out.' }
        if (!(Test-Path -LiteralPath (Join-Path $testRoot ('pass-{0}' -f ($i + 1))))) {
            Get-Content -LiteralPath (Join-Path $testRoot ('build-{0}.log' -f ($i + 1)))
            throw 'A concurrent build failed.'
        }
    }
    $assembly = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $testRoot 'shared\NullHour.exe'))
    if ($assembly.Name -ne 'NullHour') { throw 'The concurrent build produced an invalid executable.' }
    Write-Output 'Passed concurrent builds targeting the same output.'
} finally {
    foreach ($process in $processes) {
        if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
        $process.Dispose()
    }
    if (Test-Path -LiteralPath $testRoot) {
        $resolved = (Resolve-Path -LiteralPath $testRoot).ProviderPath
        if ([IO.Path]::GetDirectoryName($resolved) -ne $temporaryRoot -or [IO.Path]::GetFileName($resolved) -notlike 'NullHour-BuildTest-*') {
            throw 'Unexpected temporary test directory.'
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}

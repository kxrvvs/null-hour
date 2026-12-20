param(
    [Parameter(Mandatory = $true)][string]$SetupPath,
    [Parameter(Mandatory = $true)][string]$PortablePath,
    [Parameter(Mandatory = $true)][string]$Version
)

$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:RUNNER_OS -ne 'Windows') {
    throw 'This test installs and uninstalls the app. Run it only on a disposable GitHub-hosted Windows runner.'
}

$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\NullHour.Desktop_is1'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if ((Test-Path -LiteralPath $uninstallKey) -or
    (Get-ItemPropertyValue -LiteralPath $runKey -Name NullHour -ErrorAction SilentlyContinue)) {
    throw 'An existing null:hour installation or startup entry was found.'
}

$directory = Join-Path $env:RUNNER_TEMP ('null-hour-install-test-' + [Guid]::NewGuid().ToString('N'))
$executable = Join-Path $directory 'NullHour.exe'
$uninstaller = Join-Path $directory 'unins000.exe'
$testStartup = '"' + (Join-Path $directory 'portable\NullHour.exe') + '" --startup'
$installedStartup = '"' + $executable + '" --startup'

function Invoke-TestSetup {
    $arguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/NOICONS', ('/DIR="{0}"' -f $directory))
    $process = Start-Process -FilePath $SetupPath -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "Setup failed with exit code $($process.ExitCode)." }
}

try {
    Invoke-TestSetup
    if (!(Test-Path -LiteralPath $executable) -or !(Test-Path -LiteralPath $uninstaller)) {
        throw 'Setup did not install the application and uninstaller.'
    }
    if ((Get-FileHash -LiteralPath $executable).Hash -ne (Get-FileHash -LiteralPath $PortablePath).Hash) {
        throw 'Installed executable differs from the portable build.'
    }
    if ((Get-ItemPropertyValue -LiteralPath $uninstallKey -Name DisplayVersion) -ne $Version) {
        throw 'Installed version does not match VERSION.'
    }

    New-ItemProperty -LiteralPath $runKey -Name NullHour -Value $testStartup -PropertyType String -Force | Out-Null
    Invoke-TestSetup
    if ((Get-ItemPropertyValue -LiteralPath $runKey -Name NullHour) -ne $installedStartup) {
        throw 'Upgrade did not update the existing startup path.'
    }

    $process = Start-Process -FilePath $uninstaller -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0 -or (Test-Path -LiteralPath $executable) -or (Test-Path -LiteralPath $uninstallKey)) {
        throw 'Uninstall did not remove the application and its registration.'
    }
    if (Get-ItemPropertyValue -LiteralPath $runKey -Name NullHour -ErrorAction SilentlyContinue) {
        throw 'Uninstall did not remove the matching startup entry.'
    }
    Write-Output 'Passed installer, upgrade, startup migration and uninstall checks.'
} finally {
    if (Test-Path -LiteralPath $uninstaller) {
        Start-Process -FilePath $uninstaller -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') -WindowStyle Hidden -Wait
    }
    $currentStartup = Get-ItemPropertyValue -LiteralPath $runKey -Name NullHour -ErrorAction SilentlyContinue
    if ($currentStartup -eq $testStartup -or $currentStartup -eq $installedStartup) {
        Remove-ItemProperty -LiteralPath $runKey -Name NullHour
    }
}

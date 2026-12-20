param(
    [string]$CompilerPath,
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'tools\ProjectVersion.ps1')
$version = Get-NullHourVersion -RepositoryRoot $PSScriptRoot

if (!$CompilerPath) {
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) { $CompilerPath = $command.Source }
    if (!$CompilerPath) {
        foreach ($candidate in @(
            (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
            (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
            (Join-Path $PSScriptRoot '.tools\inno-6.7.1\ISCC.exe')
        )) {
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { $CompilerPath = $candidate; break }
        }
    }
}
if (!$CompilerPath -or !(Test-Path -LiteralPath $CompilerPath -PathType Leaf)) {
    throw 'Inno Setup 6 was not found. Run tools\Get-InnoSetup.ps1 or pass -CompilerPath to ISCC.exe.'
}

$buildDirectory = Join-Path $PSScriptRoot 'bin\package'
if (!$SkipBuild) { & (Join-Path $PSScriptRoot 'build.ps1') -OutputDirectory $buildDirectory }
$executable = Join-Path $buildDirectory 'NullHour.exe'
if (!(Test-Path -LiteralPath $executable -PathType Leaf)) { throw 'Build bin\package\NullHour.exe first.' }
$fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($executable).FileVersion
if ($fileVersion -ne "$version.0") { throw "Executable version $fileVersion does not match VERSION $version." }

$distribution = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $distribution | Out-Null
& $CompilerPath "/DAppVersion=$version" "/O$distribution" (Join-Path $PSScriptRoot 'installer\NullHour.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }

$setupName = "NullHour-Setup-$version-x64.exe"
$portableName = "NullHour-$version-x64.exe"
Copy-Item -LiteralPath $executable -Destination (Join-Path $distribution $portableName) -Force
$checksums = foreach ($name in @($setupName, $portableName)) {
    $hash = (Get-FileHash -LiteralPath (Join-Path $distribution $name) -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name"
}
[IO.File]::WriteAllLines((Join-Path $distribution 'SHA256SUMS.txt'), [string[]]$checksums, [Text.Encoding]::ASCII)
Write-Output "Release files are in $distribution"

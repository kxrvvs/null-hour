param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'bin'))

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'tools\ProjectVersion.ps1')
$version = Get-NullHourVersion -RepositoryRoot $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path $compiler)) { throw '.NET Framework 4.8 is required.' }
$output = [IO.Path]::GetFullPath($OutputDirectory)
# Serialize builds that target the same executable across processes.
$hash = [Security.Cryptography.SHA256]::Create()
try {
    $outputKey = $output.TrimEnd([char[]]@('\', '/')).ToUpperInvariant()
    $mutexKey = [BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes($outputKey))).Replace('-', '')
} finally { $hash.Dispose() }
$buildMutex = [Threading.Mutex]::new($false, "Global\NullHour.Build.$mutexKey")
$ownsBuildMutex = $false
try {
    try { $ownsBuildMutex = $buildMutex.WaitOne([TimeSpan]::FromMinutes(2)) }
    catch [Threading.AbandonedMutexException] { $ownsBuildMutex = $true }
    if (!$ownsBuildMutex) { throw "Timed out waiting for another build of $output." }
    New-Item -ItemType Directory -Force -Path $output | Out-Null
    $references = @('System.dll', 'System.Core.dll', 'System.Runtime.Serialization.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'System.Xaml.dll')
    $arguments = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', ('/out:' + (Join-Path $output 'NullHour.exe')), ('/resource:' + (Join-Path $PSScriptRoot 'MainWindow.xaml') + ',MainWindow.xaml'))
    $arguments += @('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest'))
    $arguments += @('/win32icon:' + (Join-Path $PSScriptRoot 'assets\null-hour.ico'))
    foreach ($reference in $references) { $arguments += '/reference:' + (Join-Path $framework $reference) }
    $arguments += @((Join-Path $PSScriptRoot 'ThemeCatalog.cs'), (Join-Path $PSScriptRoot 'TimerEngine.cs'), (Join-Path $PSScriptRoot 'DesktopIntegration.cs'), (Join-Path $PSScriptRoot 'InstanceCoordinator.cs'), (Join-Path $PSScriptRoot 'Program.cs'))
    $assemblyInfo = Join-Path $output ('AssemblyInfo.' + [Guid]::NewGuid().ToString('N') + '.cs')
    try {
        $metadata = @"
[assembly: System.Reflection.AssemblyTitle("null:hour")]
[assembly: System.Reflection.AssemblyProduct("null:hour")]
[assembly: System.Reflection.AssemblyDescription("Windows timer, stopwatch and alarm")]
[assembly: System.Reflection.AssemblyVersion("$version.0")]
[assembly: System.Reflection.AssemblyFileVersion("$version.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("$version")]
"@
        [IO.File]::WriteAllText($assemblyInfo, $metadata)
        $arguments += $assemblyInfo
        & $compiler $arguments
        if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    } finally {
        if (Test-Path -LiteralPath $assemblyInfo) { Remove-Item -LiteralPath $assemblyInfo -Force }
    }
    Write-Output "Built $output\NullHour.exe (version $version)"
} finally {
    if ($ownsBuildMutex) { $buildMutex.ReleaseMutex() }
    $buildMutex.Dispose()
}

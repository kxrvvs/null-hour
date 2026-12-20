param([string]$RenderDirectory)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$testExe = Join-Path $env:TEMP ('NullHour-TimerTests-' + [Guid]::NewGuid().ToString('N') + '.exe')
try {
    & (Join-Path $framework 'csc.exe') /nologo /target:exe ('/out:' + $testExe) /reference:System.Runtime.Serialization.dll /reference:System.Drawing.dll (Join-Path $PSScriptRoot 'ThemeCatalog.cs') (Join-Path $PSScriptRoot 'TimerEngine.cs') (Join-Path $PSScriptRoot 'DesktopIntegration.cs') (Join-Path $PSScriptRoot 'tests\TimerTests.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw 'Timer checks failed.' }
} finally {
    if (Test-Path -LiteralPath $testExe) { Remove-Item -LiteralPath $testExe -Force }
}
$instanceTestExe = Join-Path $env:TEMP ('NullHour-InstanceTests-' + [Guid]::NewGuid().ToString('N') + '.exe')
try {
    & (Join-Path $framework 'csc.exe') /nologo /target:exe ('/out:' + $instanceTestExe) /reference:System.Drawing.dll (Join-Path $PSScriptRoot 'DesktopIntegration.cs') (Join-Path $PSScriptRoot 'InstanceCoordinator.cs') (Join-Path $PSScriptRoot 'tests\InstanceTests.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Instance test compilation failed.' }
    & $instanceTestExe $PSScriptRoot
    if ($LASTEXITCODE -ne 0) { throw 'Instance checks failed.' }
} finally {
    if (Test-Path -LiteralPath $instanceTestExe) { Remove-Item -LiteralPath $instanceTestExe -Force }
}
& (Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe') -NoProfile -STA -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'tests\ModeSelectorTests.ps1')
if ($LASTEXITCODE -ne 0) { throw 'Mode selector checks failed.' }

$inlineTestExe = Join-Path $env:TEMP ('NullHour-InlineTests-' + [Guid]::NewGuid().ToString('N') + '.exe')
try {
    $references = @('System.dll', 'System.Core.dll', 'System.Runtime.Serialization.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'Accessibility.dll', 'WPF\UIAutomationClient.dll', 'WPF\UIAutomationTypes.dll', 'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'System.Xaml.dll')
    $arguments = @('/nologo', '/target:exe', ('/out:' + $inlineTestExe), '/main:NullHour.Tests.InlineEditorTests')
    foreach ($reference in $references) { $arguments += '/reference:' + (Join-Path $framework $reference) }
    $arguments += @((Join-Path $PSScriptRoot 'TaskbarMenuInput.cs'), (Join-Path $PSScriptRoot 'ThemeCatalog.cs'), (Join-Path $PSScriptRoot 'TimerEngine.cs'), (Join-Path $PSScriptRoot 'DesktopIntegration.cs'), (Join-Path $PSScriptRoot 'InstanceCoordinator.cs'), (Join-Path $PSScriptRoot 'Program.cs'), (Join-Path $PSScriptRoot 'tests\InlineEditorTests.cs'))
    & (Join-Path $framework 'csc.exe') $arguments
    if ($LASTEXITCODE -ne 0) { throw 'Inline editor test compilation failed.' }
    if ($RenderDirectory) { & $inlineTestExe (Join-Path $PSScriptRoot 'MainWindow.xaml') ([IO.Path]::GetFullPath($RenderDirectory)) }
    else { & $inlineTestExe (Join-Path $PSScriptRoot 'MainWindow.xaml') }
    if ($LASTEXITCODE -ne 0) { throw 'Inline editor checks failed.' }
} finally {
    if (Test-Path -LiteralPath $inlineTestExe) { Remove-Item -LiteralPath $inlineTestExe -Force }
}

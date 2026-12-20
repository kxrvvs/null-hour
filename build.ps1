$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path $compiler)) { throw '.NET Framework 4.8 is required.' }
$output = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$references = @('System.dll', 'System.Core.dll', 'System.Runtime.Serialization.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'System.Xaml.dll')
$arguments = @('/nologo', '/target:winexe', '/optimize+', ('/out:' + (Join-Path $output 'NullHour.exe')), ('/resource:' + (Join-Path $PSScriptRoot 'MainWindow.xaml') + ',MainWindow.xaml'))
$arguments += @('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest'))
$arguments += @('/win32icon:' + (Join-Path $PSScriptRoot 'assets\null-hour.ico'))
foreach ($reference in $references) { $arguments += '/reference:' + (Join-Path $framework $reference) }
$arguments += @((Join-Path $PSScriptRoot 'TimerEngine.cs'), (Join-Path $PSScriptRoot 'DesktopIntegration.cs'), (Join-Path $PSScriptRoot 'InstanceCoordinator.cs'), (Join-Path $PSScriptRoot 'Program.cs'))
& $compiler $arguments
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Write-Output "Built $output\NullHour.exe"

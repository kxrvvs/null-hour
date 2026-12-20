$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
$markup = Join-Path (Split-Path -Parent $PSScriptRoot) 'MainWindow.xaml'
$stream = [System.IO.File]::OpenRead($markup)
try { $window = [System.Windows.Markup.XamlReader]::Load($stream) }
finally { $stream.Dispose() }

$selector = $window.FindName('ModeSelector')
$selector.ApplyTemplate() | Out-Null
$toggle = $selector.Template.FindName('DropDownToggle', $selector)
$popup = $selector.Template.FindName('PART_Popup', $selector)
$site = $selector.Template.FindName('ContentSite', $selector)
$arrow = $selector.Template.FindName('ModeArrow', $selector)
if (!$toggle -or !$popup -or !$site -or !$arrow -or !$arrow.Data) { throw 'Selector template parts are missing.' }
if ($toggle.Focusable -or $site.IsHitTestVisible -or ![double]::IsNaN($toggle.Width) -or $toggle.HorizontalAlignment -ne 'Stretch') {
    throw 'The click target must cover the mode title.'
}
$binding = [System.Windows.Data.BindingOperations]::GetBinding($toggle, [System.Windows.Controls.Primitives.ToggleButton]::IsCheckedProperty)
if (!$binding -or $binding.Path.Path -ne 'IsDropDownOpen' -or $binding.Mode -ne 'TwoWay') {
    throw 'The title click target must toggle the dropdown.'
}
if ($selector.FontSize -lt 20 -or $selector.FontWeight -ne [System.Windows.FontWeights]::Bold) {
    throw 'The mode selector should use title styling.'
}
$labels = @('TIMER://NULL', 'STOPWATCH://NULL', 'ALARM://NULL')
for ($i = 0; $i -lt $labels.Count; $i++) {
    $selector.SelectedIndex = $i
    if ($selector.SelectionBoxItem -ne $labels[$i]) { throw "Unexpected mode title at $i." }
    for ($j = 0; $j -lt $labels.Count; $j++) {
        $expectedVisibility = if ($i -eq $j) { 'Collapsed' } else { 'Visible' }
        if ($selector.Items[$j].Visibility -ne $expectedVisibility) {
            throw "Mode $j should be $expectedVisibility when mode $i is selected."
        }
    }
}
Write-Output 'Passed mode title, arrow, click target, and two-choice list checks.'

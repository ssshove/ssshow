$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
$a = [Reflection.Assembly]::LoadFile((Resolve-Path ssshow.exe).Path)
$attach = $a.GetType('TagEditorHint').GetMethod('Attach', [Reflection.BindingFlags]'Static,NonPublic')
foreach ($layout in @('Studio.xaml','Legacy.xaml')) {
    $stream = $a.GetManifestResourceStream($layout)
    try { $w = [Windows.Markup.XamlReader]::Load($stream) } finally { $stream.Dispose() }
    $attach.Invoke($null, @($w))
    $tags = $w.FindName('Tags')
    $counter = $w.FindName('YouTubeTagCount')
    $fit = $w.FindName('FitYouTubeTags')
    $words = @(1..5 | ForEach-Object { ([string][char](96+$_)) * 99 })
    $words[0] += 'z'
    $tags.Text = ($words -join ',')
    if ($counter.Text -notmatch '^500 / 500$' -or $fit.Visibility -ne 'Collapsed') { throw '500 boundary' }
    $before = $tags.Text + ', extra'
    $tags.Text = $before
    if ($counter.Text -notmatch '^506 / 500' -or $fit.Visibility -ne 'Visible') { throw 'overflow' }
    $fit.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    if ($tags.Text -cne ($words -join ', ') -or $counter.Text -notmatch '^500 / 500$') { throw 'fit did not preserve whole tags' }
    if (-not $tags.Undo() -or $tags.Text -cne $before) { throw 'undo failed' }
    $tags.Text = 'lofi, type beat'
    if ($counter.Text -ne '16 / 500') { throw 'spaces and separators' }
    Write-Output "Validated WPF controls: $layout"
    $w.Close()
}

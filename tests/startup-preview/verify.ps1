$ErrorActionPreference = 'Stop'
if (!$env:GITHUB_ACTIONS -or $env:RUNNER_OS -ne 'Windows') { throw 'Use an isolated Windows runner' }
$dir = Join-Path $env:RUNNER_TEMP 'startup-preview'
New-Item $dir -ItemType Directory | Out-Null
$ref = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
nuget install Mono.Cecil -Version 0.11.1 -OutputDirectory $dir -NonInteractive -Source https://api.nuget.org/v3/index.json
if ($LASTEXITCODE) {throw 'NuGet failed'}
$cecil = (Get-ChildItem "$dir\Mono.Cecil*\lib\net40\Mono.Cecil.dll").FullName
Copy-Item $cecil "$dir\Mono.Cecil.dll"
& $csc /nologo "/r:$cecil" "/out:$dir\Fix.exe" .\Fix.cs
if ($LASTEXITCODE) {throw 'compile fix'}
& $csc /nologo /r:System.Drawing.dll "/out:$dir\ffmpeg.exe" .\MediaFixture.cs
if ($LASTEXITCODE) {throw 'compile media fixture'}
Copy-Item "$dir\ffmpeg.exe" "$dir\ffprobe.exe"
gh release download v1.0.5 --repo $env:GITHUB_REPOSITORY --pattern ssshow.exe --dir $dir
if ($LASTEXITCODE -or (Get-FileHash "$dir\ssshow.exe").Hash -ne '8acf3cd4e816c174fc4b95cdad50036cdec55040493afc1d4043929fd7467447') {throw 'unexpected base release'}
& "$dir\Fix.exe" "$dir\ssshow.exe" "$dir\fixed.exe" $ref
if ($LASTEXITCODE) {throw 'patch failed'}
(Get-FileHash "$dir\fixed.exe").Hash
$profile = Join-Path $env:LOCALAPPDATA 'ssshow'
New-Item $profile -ItemType Directory -Force | Out-Null
function Check-Startup($binary, $fixture, $design, $expectCrash) {
    $file = "$dir\startup-$fixture.mp4"
    [IO.File]::WriteAllBytes($file, [byte[]](0,1))
    [IO.File]::WriteAllText("$profile\ui-design-v1.txt", $design)
    [IO.File]::WriteAllText("$profile\upload-draft.json", (@{ FilePath=$file; Title='Regression test'; Privacy=0; Description='Test'; Tags='music' } | ConvertTo-Json -Compress))
    $marker = "$dir\$fixture-called"
    Remove-Item $marker -ErrorAction SilentlyContinue
    $p = Start-Process "$dir\$binary" -WorkingDirectory $dir -PassThru
    try {
        $ended = $p.WaitForExit(14000)
        if ($design -eq 'modern' -and !(Test-Path $marker)) {throw "Preview path never exercised: $binary $fixture"}
        if ($expectCrash) {
            if (!$ended -or ('{0:X8}' -f $p.ExitCode) -ne 'E0434352') {throw 'Original crash not reproduced'}
            Write-Host "Reproduced original startup crash: $($p.ExitCode)"
        } else {
            if ($ended) {throw "Unexpected exit in $fixture, code $($p.ExitCode)"}
            $p.Refresh()
            if (!$p.Responding -or $p.MainWindowTitle -notlike 'ssshow 1.0.5.1 *') {throw "Window not responsive or unexpected title"}
            Write-Host "PASS $design $fixture - window responsive after 14 seconds"
        }
    } finally { if (!$p.HasExited) { $p.Kill(); $p.WaitForExit() }; $p.Dispose() }
}
Check-Startup 'ssshow.exe' 'bad' 'modern' $true
Check-Startup 'fixed.exe' 'bad' 'modern' $false
Check-Startup 'fixed.exe' 'ok' 'modern' $false
Check-Startup 'fixed.exe' 'bad' 'legacy' $false

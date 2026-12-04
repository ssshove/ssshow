$ErrorActionPreference = 'Stop'
$root = (Get-Location).Path
$out = Join-Path $root 'build'
New-Item $out -ItemType Directory -Force | Out-Null
$base = Join-Path $out 'base.exe'
Invoke-WebRequest -UseBasicParsing -Uri 'https://github.com/ssshove/ssshow/releases/download/v1.0.1/ssshow.exe' -OutFile $base
if ((Get-FileHash $base).Hash -ne '8538b2de3e25c00687485ee71e4650ec69afdde4b47eeec7fb55828738f0608a') { throw 'Unexpected base' }
$ref = "${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
function Compile([string[]]$options) {
    & $csc /noconfig /r:System.dll /r:System.Core.dll /nologo /codepage:65001 /optimize+ @options
    if ($LASTEXITCODE) { throw 'Compilation failed' }
}
function Package([string]$name,[string]$version) {
    $id=$name.ToLowerInvariant()
    $folder=Join-Path $out $id
    $zip="$folder.zip"
    Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/$id/$version/$id.$version.nupkg" -UseBasicParsing -OutFile $zip
    Expand-Archive $zip $folder -Force
}
Package 'ILRepack' '2.0.44'
Package 'Mono.Cecil' '0.11.5'
Copy-Item "$out\mono.cecil\lib\net40\Mono.Cecil.dll" $out
$wpf = @("/r:$ref\PresentationFramework.dll","/r:$ref\PresentationCore.dll","/r:$ref\WindowsBase.dll","/r:$ref\System.Xaml.dll")
Compile (@('/target:library',"/out:$out\Publication.dll",'publishing\Publication.cs','publishing\UploadDraft.cs',"/r:$ref\System.Web.Extensions.dll")+$wpf)
& "$out\ilrepack\tools\ILRepack.exe" /noRepackRes /ndebug /target:winexe "/lib:$ref" "/out:$out\combined.exe" $base "$out\Publication.dll"
if ($LASTEXITCODE) { throw 'Merge failed' }
Compile @("/r:$out\Mono.Cecil.dll","/out:$out\Integrate.exe",'publishing\Integrate.cs')
& "$out\Integrate.exe" "$out\combined.exe" $base "$root\publishing" "$out\ssshow.exe"
if ($LASTEXITCODE) { throw 'Integration failed' }
Compile (@("/out:$out\Test.exe","/r:$ref\System.Net.Http.dll","/r:$ref\System.Web.Extensions.dll",'publishing\Test.cs')+$wpf)
Push-Location $out
try { .\Test.exe .\ssshow.exe; if ($LASTEXITCODE) { throw 'Windows test failed' } } finally { Pop-Location }

Compile (@("/out:$out\DraftTest.exe",'publishing\DraftTest.cs')+$wpf)
Push-Location $out
try {
    foreach ($case in 'write','restore','missing','complete','empty') {
        if ($case -eq 'missing') { Remove-Item -LiteralPath 'draft-video.mp4' }
        .\DraftTest.exe .\ssshow.exe $case
        if ($LASTEXITCODE) { throw "Draft test failed: $case" }
    }
} finally { Pop-Location }

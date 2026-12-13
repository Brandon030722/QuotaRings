$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$build = Join-Path $root ".build"
New-Item -ItemType Directory -Force -Path $build | Out-Null
$sdk = & dotnet --version
$compiler = Join-Path (Split-Path (Get-Command dotnet).Source) "sdk\$sdk\Roslyn\bincore\csc.dll"
if (!(Test-Path $compiler)) { throw "Install the .NET SDK" }
$ref = Join-Path ${env:ProgramFiles(x86)} "Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
$assemblies = @("mscorlib", "System", "System.Core", "System.Xml", "System.Xaml", "Microsoft.CSharp",
    "System.Drawing", "System.Windows.Forms", "System.Security", "System.Web.Extensions", "System.Net.Http",
    "WindowsBase", "PresentationCore", "PresentationFramework")
$refs = $assemblies | ForEach-Object { "/reference:$ref\$_.dll" }
$src = (Get-ChildItem "$PSScriptRoot\*.cs").FullName
& dotnet $compiler /nologo /noconfig /nostdlib /langversion:7.3 /deterministic /target:winexe /optimize+ /platform:anycpu /codepage:65001 "/resource:$root\OpenAI-Blossom.svg,OpenAI-Blossom.svg" "/resource:$root\ModelRates.tsv,ModelRates.tsv" "/resource:$PSScriptRoot\UpdateKey.txt,UpdateKey.txt" "/win32icon:$PSScriptRoot\QuotaRings.ico" "/out:$build\QuotaRings-Windows.exe" $refs $src
if ($LASTEXITCODE -ne 0) { throw "C# build failed" }

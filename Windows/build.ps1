$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$build = Join-Path $root ".build"
New-Item -ItemType Directory -Force -Path $build | Out-Null

# 优先使用默认 dotnet，未找到 SDK 时回退用户目录中的 .NET SDK
$dotnetExe = $null
$defaultDotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if ($defaultDotnet) {
    $sdks = & $defaultDotnet.Source --list-sdks 2>$null
    if ($sdks) { $dotnetExe = $defaultDotnet.Source }
}
if (!$dotnetExe) {
    $localDotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
    if (Test-Path $localDotnet) {
        $sdks = & $localDotnet --list-sdks 2>$null
        if ($sdks) { $dotnetExe = $localDotnet }
    }
}
if (!$dotnetExe) { throw "请先安装 .NET SDK" }

$sdk = (& $dotnetExe --version).Trim()
$compiler = Join-Path (Split-Path $dotnetExe) "sdk\$sdk\Roslyn\bincore\csc.dll"
if (!(Test-Path $compiler)) { throw "未找到 Roslyn 编译器: $compiler" }

# 优先使用 .NET Framework 4.8 Developer Pack 引用程序集，不存在时回退系统自带 .NET 4.x 运行时程序集
$ref = Join-Path ${env:ProgramFiles(x86)} "Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
$useRuntimeFallback = !(Test-Path $ref)
if ($useRuntimeFallback) {
    $ref = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
}
if (!(Test-Path (Join-Path $ref "mscorlib.dll"))) { throw "未找到 .NET Framework 4.8 程序集目录: $ref" }

$assemblies = @("mscorlib", "System", "System.Core", "System.Xml", "System.Xaml", "Microsoft.CSharp",
    "System.Drawing", "System.Windows.Forms", "System.Security", "System.Web.Extensions", "System.Net.Http",
    "WindowsBase", "PresentationCore", "PresentationFramework")
$refs = $assemblies | ForEach-Object {
    $dll = Join-Path $ref "$_.dll"
    if ($useRuntimeFallback -and !(Test-Path $dll)) {
        $dll = Join-Path $ref "WPF\$_.dll"
    }
    "/reference:$dll"
}
if (!(Get-Command node -ErrorAction SilentlyContinue)) { throw "构建小票需要 Node.js" }
& node "$root\Tools\build-receipt.mjs" "$build\Receipt.html"
if ($LASTEXITCODE -ne 0 -or !(Test-Path "$build\Receipt.html")) { throw "小票生成失败" }

$src = (Get-ChildItem "$PSScriptRoot\*.cs").FullName
& $dotnetExe $compiler /nologo /noconfig /nostdlib /langversion:7.3 /deterministic /target:winexe /optimize+ /platform:anycpu /codepage:65001 "/resource:$build\Receipt.html,Receipt.html" "/resource:$root\OpenAI-Blossom.svg,OpenAI-Blossom.svg" "/resource:$root\ModelRates.tsv,ModelRates.tsv" "/resource:$PSScriptRoot\UpdateKey.txt,UpdateKey.txt" "/win32icon:$PSScriptRoot\QuotaRings.ico" "/out:$build\QuotaRings-Windows.exe" $refs $src
if ($LASTEXITCODE -ne 0) { throw "C# 编译失败" }

# Run only in the ephemeral Windows job. Build two isolated copies with an ephemeral test key.
# The mock replaces the HTTP boundary, and clicks Install when an offer arrives.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne "true" -or $env:QR_RUNNER_TYPE -ne "github-hosted") { throw "Requires a GitHub-hosted runner" }
$root = Join-Path (Get-Location) ".build\update-smoke"
$target = Join-Path $env:LOCALAPPDATA "Programs\QuotaRingsUpdateTest\QuotaRings.exe"
if ((Test-Path $root) -or (Test-Path $target)) { throw "Expected empty test folders" }
New-Item -ItemType Directory -Path $root,(Split-Path $target) -Force | Out-Null
Copy-Item Windows $root -Recurse
Copy-Item Receipt $root -Recurse
New-Item -ItemType Directory -Path "$root\Tools" -Force | Out-Null
Copy-Item Tools/build-receipt.mjs "$root\Tools"
Copy-Item ModelRates.tsv,OpenAI-Blossom.svg $root
$env:QR_TEST_ASSETS = $root
$key = [System.Security.Cryptography.ECDsaCng]::new(256)
$q = $key.ExportParameters($false).Q
[IO.File]::WriteAllText("$root\Windows\UpdateKey.txt", [Convert]::ToBase64String([byte[]]($q.X + $q.Y)))
$program = Get-Content "$root\Windows\Program.cs" -Raw
$program = $program.Replace('"Programs", "QuotaRings", "QuotaRings.exe"', '"Programs", "QuotaRingsUpdateTest", "QuotaRings.exe"')
if (!$program.Contains('"QuotaRingsUpdateTest"')) { throw "Program target changed" }
$program = $program.Replace('widget.ContentRendered += delegate { UpdateInstaller.Confirm(args[1]); };',
    'widget.ContentRendered += delegate { UpdateInstaller.Confirm(args[1]); File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("QR_TEST_ASSETS"),"confirmed"), DesktopUpdate.Current); };')
$client = Get-Content "$root\Windows\DesktopUpdate.cs" -Raw
$client = $client.Replace('using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))', @'
if (Environment.GetEnvironmentVariable("QR_TEST_ASSETS") != null) {
    await Task.Delay(100);
    var name = url.EndsWith("/latest") ? "metadata.json" : Path.GetFileName(new Uri(url).LocalPath);
    return File.ReadAllBytes(Path.Combine(Environment.GetEnvironmentVariable("QR_TEST_ASSETS"), name));
}
using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
'@)
$client | Set-Content "$root\Windows\DesktopUpdate.cs" -Encoding utf8
$panel = Get-Content "$root\Windows\UpdatePanel.cs" -Raw
$panel = $panel.Replace('if (!window.IsVisible) window.Show();',
    'if (!window.IsVisible) window.Show(); if (prompt) window.Dispatcher.BeginInvoke(new Action(Install));')
$panel = $panel.Replace('void Failure(Exception e) => Draw(', 'void Failure(Exception e) { File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("QR_TEST_ASSETS"),"failure"),e.ToString()); Draw(')
$panel = $panel.Replace('再重试。", "failed");','再重试。", "failed"); }')
$panel = $panel.Replace('if (interactive && !current.IsCancellationRequested) Failure(ex);','if (!current.IsCancellationRequested) Failure(ex);')
if (!$client.Contains('metadata.json') -or !$panel.Contains('new Action(Install)') -or !$program.Contains('"confirmed"')) { throw "Upgrade fixture no longer matches the application" }
$panel | Set-Content "$root\Windows\UpdatePanel.cs" -Encoding utf8
$exe = "$root\QuotaRings-Windows.exe"
foreach ($version in "1.0.0", "2.0.0") {
    ($program -replace 'AssemblyVersion\("[0-9.]+"\)', ('AssemblyVersion("' + $version + '.0")')) |
        Set-Content "$root\Windows\Program.cs" -Encoding utf8
    & "$root\Windows\build.ps1"
    if ($version -eq "1.0.0") { Copy-Item "$root\.build\QuotaRings-Windows.exe" $target }
    else { Copy-Item "$root\.build\QuotaRings-Windows.exe" $exe }
}
$hash = (Get-FileHash $exe).Hash.ToLowerInvariant()
$message = [Text.Encoding]::ASCII.GetBytes("QuotaRings-Windows`n2.0.0`n" + $hash + "`n")
$sig = $key.SignData($message, [Security.Cryptography.HashAlgorithmName]::SHA256)
$key.Dispose()
[IO.File]::WriteAllText("$exe.sig","2.0.0`n"+[Convert]::ToBase64String($sig)+"`n")
@{tag_name="v2.0.0"; draft=$false; prerelease=$false; body="Fixture"; assets=@(
    @{name="QuotaRings-Windows.exe"; size=(Get-Item $exe).Length; digest="sha256:$hash"},
    @{name="QuotaRings-Windows.exe.sig"; size=(Get-Item "$exe.sig").Length}
)} | ConvertTo-Json -Depth 5 | Set-Content "$root\metadata.json" -Encoding utf8
$source = Start-Process $target -PassThru
for ($i=0; $i -lt 50; $i++) {
    if (Test-Path "$root\failure") { throw (Get-Content "$root\failure" -Raw) }
    if (Test-Path "$root\confirmed") { break }
    Start-Sleep -Seconds 1
}
if (!(Test-Path "$root\confirmed") -or (Get-Content "$root\confirmed") -ne "2.0.0" -or !$source.HasExited) { throw "No confirmed upgrade" }
Start-Sleep -Seconds 3
if ((Get-FileHash $target).Hash -ne $hash -or (Get-ChildItem (Split-Path $target) -Filter "*.previous")) { throw "Wrong update or stale backup" }
$running = Get-Process QuotaRings -ErrorAction Stop | Where-Object { $_.Path -eq $target }
if (!$running -or $running.Id -eq $source.Id) { throw "Updated process not running" }
Write-Host "PASS signed Windows update from 1.0.0 to 2.0.0, automatic offer, verified handoff, replacement and restart"

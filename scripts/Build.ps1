# Windows PowerShell 5.1 or PowerShell 7, 64-bit Windows.
[CmdletBinding()]
param([switch]$Test, [switch]$Package)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$win = [Environment]::GetFolderPath('Windows')
if (-not $win -or -not [Environment]::Is64BitProcess) {
    throw 'Use 64-bit Windows PowerShell on Windows 10 or 11 x64.'
}
$framework = Join-Path $win 'Microsoft.NET\Framework64\v4.0.30319'
$metadata = Join-Path $win 'System32\WinMetadata'
$csc = Join-Path $framework 'csc.exe'
$icon = Join-Path $root 'assets\PhotoPad.ico'
$references = @(
    foreach ($name in 'Gaming','Foundation','Media','Graphics','Storage') {
        Join-Path $metadata "Windows.$name.winmd"
    }
    foreach ($name in 'System.Runtime.WindowsRuntime','System.Runtime','System.Runtime.InteropServices.WindowsRuntime','WPF\WindowsBase','WPF\PresentationCore') {
        Join-Path $framework "$name.dll"
    }
)
foreach ($path in @($csc,$icon) + $references) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing dependency $path. Use a desktop edition of Windows with .NET Framework 4.8 and Windows media components."
    }
}
$out = Join-Path $root 'dist'
[void][IO.Directory]::CreateDirectory($out)
$sources = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -File -Filter '*.cs' | Sort-Object Name | Select-Object -ExpandProperty FullName)
$common = @('/nologo','/codepage:65001','/platform:x64','/optimize+','/r:System.Web.Extensions.dll','/r:System.Xaml.dll',"/win32icon:$icon")
$common += "/win32manifest:$root\assets\PhotoPad.manifest"
$settings = Join-Path $root 'assets\PhotoPad.exe.config'
$common += @($references | ForEach-Object { "/r:$_" })
$exe = Join-Path $out 'PhotoPad.exe'
& $csc @common /target:winexe "/out:$exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed. Close any running copy from dist and check the compiler output.' }
Copy-Item -LiteralPath $settings -Destination "$exe.config" -Force
$version = [version](Get-Item -LiteralPath $exe).VersionInfo.FileVersion
$release = 'PhotoPad-' + $version.ToString(3) + '-win-x64'
Write-Host "Built $release"
if ($Test) {
    $testRoot = Join-Path ([IO.Path]::GetTempPath()) ('PhotoPad QA ' + [guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($testRoot)
    $support = Join-Path $root 'tests\Samples.cs'
    Push-Location -LiteralPath $testRoot
    try {
        foreach ($name in 'Storage','Controllers','Interface','Session') {
            $entry = Join-Path $root "tests\$name.cs"
            $app = Join-Path $testRoot "$name.exe"
            & $csc @common /define:PHOTOPAD_TEST /target:exe /main:Verify "/out:$app" $support $entry @sources
            if ($LASTEXITCODE -ne 0) { throw "Cannot build $name" }
            Copy-Item -LiteralPath $settings -Destination "$app.config"
            & $app
            if ($LASTEXITCODE -ne 0) { throw "Test failure in $name" }
        }
        Write-Host "All tests passed. Synthetic test files are isolated in $testRoot"
    } finally { Pop-Location }
}
if ($Package) {
    $manual = Join-Path $root 'docs\Panduan.txt'
    $zip = Join-Path $out "$release.zip"
    Compress-Archive -LiteralPath @($exe,"$exe.config",$manual) -DestinationPath $zip -Force
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $hash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($zip))).Replace('-','').ToLowerInvariant()
    } finally { $sha.Dispose() }
    "$hash  $release.zip" | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
    Write-Host "Packaged $zip"
}

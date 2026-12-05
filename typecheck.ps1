# Type-checks randomizer/, menu/ and bingo/ with the dnSpy fork's own Roslyn, without a build.
#
#   powershell -ExecutionPolicy Bypass -File typecheck.ps1 [-DnSpy <path>]
#
# Errors in typecheck-baseline.txt are expected; -Rebaseline rewrites it, so read them first.
# The built dll is the reference, so modified_classes/ are seen as of the last build.ps1.

param(
    [string]$DnSpy = $(if ($env:DNSPY) { $env:DNSPY } else { "E:\dnspy-fork\dnSpy.exe" }),
    [switch]$Rebaseline
)

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $MyInvocation.MyCommand.Path
$roslyn = Join-Path (Split-Path -Parent $DnSpy) "bin"
$baselineFile = Join-Path $repo "typecheck-baseline.txt"

if (-not (Test-Path (Join-Path $roslyn "Microsoft.CodeAnalysis.CSharp.dll"))) {
    Write-Host "dnSpy's Roslyn not found in $roslyn -- pass -DnSpy <path> or set DNSPY." -ForegroundColor Red
    exit 2
}

# the host needs any SDK from 8 up; it runs on the .NET 10 runtime dnSpy already needs
$hostOut = Join-Path $env:TEMP "ori-typecheck-host"
$said = & dotnet build (Join-Path $repo "typecheck\TypecheckHost.csproj") -c Release --artifacts-path $hostOut -nologo -v q 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) {
    Write-Host "Building typecheck\TypecheckHost failed:" -ForegroundColor Red
    Write-Host $said
    exit 2
}
$hostDll = Join-Path $hostOut "bin\TypecheckHost\release\TypecheckHost.dll"

$managed = Join-Path $repo "Managed"
if (-not (Test-Path (Join-Path $managed "UnityEngine.dll"))) {
    Write-Host "Managed\UnityEngine.dll is missing -- copy Managed\ from the game install." -ForegroundColor Red
    exit 2
}

$built = Join-Path $repo "Assembly-CSharp.dll"
if (-not (Test-Path $built)) {
    Write-Host "Assembly-CSharp.dll is missing -- run build.ps1 once." -ForegroundColor Red
    exit 2
}

# The engine from the install, the game from the last build; the sources' own copies of its
# randomizer types win (CS0436).
$refs = @(Get-ChildItem -Path $managed -Filter *.dll |
    Where-Object { $_.Name -ne "Assembly-CSharp.dll" -and $_.Name -notlike "*.rando.*" } |
    ForEach-Object { "-r:" + $_.FullName }) + @("-r:" + $built)

# extension methods seen in both the source and the built dll make every call ambiguous (CS0121), so
# RandomizerExtensions is checked as built
$sources = @("randomizer", "menu", "bingo" | ForEach-Object {
    Get-ChildItem -Path (Join-Path $repo $_) -Filter *.cs -Recurse |
        Where-Object { $_.Name -ne "RandomizerExtensions.cs" } | ForEach-Object { $_.FullName } })
# internal to the game and named in randomizer/ signatures, so it has to be ours
$sources += Join-Path $repo "modified_classes\BashAttackGame.cs"
# internal polyfills: the built dll's copies are invisible from outside it
$sources += "Index.cs", "NullableAttributes.cs" | ForEach-Object { Join-Path $repo "language_support\$_" }

$rsp = Join-Path $env:TEMP "ori-typecheck.rsp"
Set-Content -Path $rsp -Encoding UTF8 -Value ($refs + $sources)

Write-Host "Type-checking $($sources.Count) sources against $($refs.Count) assemblies..."
$said = & dotnet $hostDll $roslyn $rsp 2>&1 | Out-String
$code = $LASTEXITCODE
$raw = $said -split "`r?`n" | Where-Object { $_ -match "error CS" }
if ($code -ne 0 -and -not $raw) {
    Write-Host "The compiler failed (exit $code) without a compiler error:" -ForegroundColor Red
    Write-Host $said
    exit 2
}

# Baseline key is filename + code + message: directory, line and column shift with edits and
# invocation, and so does the line number of a source location quoted inside a message.
function Key($line) {
    $key = $line -replace "^.*?([^\\/]+\.cs)\(\d+,\d+\):", '$1:'
    return $key -replace "\[[^\]]*[\\/]([^\\/\]]+?)(\(\d+\))?\]", '[$1]'
}

if ($Rebaseline) {
    $keys = @($raw | ForEach-Object { Key $_ } | Sort-Object -Unique)
    $header = @(
        "# Errors typecheck.ps1 expects: artifacts of compiling outside the assembly (types the game keeps",
        "# internal, the built dll's copies of randomizer types colliding with these sources).",
        "# Keyed on filename + error code + message; line, column and directory are stripped."
    )
    Set-Content -Path $baselineFile -Encoding Ascii -Value ($header + $keys)
    Write-Host "Baseline rewritten: $($keys.Count) error(s). Read it." -ForegroundColor Yellow
    exit 0
}

$baseline = @{}
if (Test-Path $baselineFile) {
    Get-Content $baselineFile | Where-Object { $_ -and -not $_.StartsWith("#") } | ForEach-Object { $baseline[$_] = $true }
}

$new = @()
foreach ($line in $raw) {
    if (-not $baseline.ContainsKey((Key $line))) { $new += $line }
}

if ($new.Count -eq 0) {
    Write-Host "No new errors ($($raw.Count) baselined). Safe to run build.bat." -ForegroundColor Green
    exit 0
}

Write-Host "$($new.Count) NEW error(s):" -ForegroundColor Red
$new | ForEach-Object { Write-Host "  $($_ -replace [regex]::Escape($repo + '\'), '')" }
exit 1

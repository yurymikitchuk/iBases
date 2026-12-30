#Requires -Version 5.1
<#
.SYNOPSIS
  Stages under v<version>/:
    github-repo-<version>/      — source tree for GitHub
    github-releases-<version>/  — ZIP + notes + checksums
  Upload to GitHub is manual.
#>
param(
    [string]$Version = "0.3.0",
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$verDir = Join-Path $root "v$Version"
$repoOut = Join-Path $verDir "github-repo-$Version"
$relOut = Join-Path $verDir "github-releases-$Version"
$fddDir = Join-Path $PSScriptRoot "framework-dependent"
$scDir = Join-Path $PSScriptRoot "self-contained"
$utf8NoBom = New-Object System.Text.UTF8Encoding $false

if ($Version -notmatch '^\d+\.\d+\.\d+') {
    throw "Version must look like 0.1.0 (got: $Version)"
}

if (-not $SkipBuild -or -not (Test-Path (Join-Path $fddDir "iBases.exe")) -or -not (Test-Path (Join-Path $scDir "iBases.exe"))) {
    & (Join-Path $PSScriptRoot "build.ps1")
    if ($LASTEXITCODE -ne 0) { throw "build.ps1 failed" }
}

function Invoke-Robocopy([string]$Source, [string]$Dest, [string[]]$ExtraArgs) {
    $allArgs = @($Source, $Dest) + $ExtraArgs + @("/NFL", "/NDL", "/NJH", "/NJS", "/nc", "/ns", "/np")
    & robocopy @allArgs
    $code = $LASTEXITCODE
    if ($code -ge 8) {
        throw "robocopy failed ($code): $Source -> $Dest"
    }
    $global:LASTEXITCODE = 0
}

function New-ZipFromDir([string]$SourceDir, [string]$ZipPath) {
    if (Test-Path -LiteralPath $ZipPath) {
        Remove-Item -LiteralPath $ZipPath -Force
    }
    Compress-Archive -Path (Join-Path $SourceDir "*") -DestinationPath $ZipPath -CompressionLevel Optimal
}

function Get-FileSha256([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Write-Utf8File([string]$Path, [string]$Text) {
    [System.IO.File]::WriteAllText($Path, $Text, $utf8NoBom)
}

# --- version folder ---
New-Item -ItemType Directory -Path $verDir -Force | Out-Null

# --- github-repo ---
Write-Host "==> v$Version/github-repo-$Version -> $repoOut" -ForegroundColor Cyan
if (Test-Path -LiteralPath $repoOut) {
    Remove-Item -LiteralPath $repoOut -Recurse -Force
}
New-Item -ItemType Directory -Path $repoOut | Out-Null

Copy-Item (Join-Path $root "LICENSE") $repoOut
Copy-Item (Join-Path $root "iBases.sln") $repoOut
Copy-Item (Join-Path $PSScriptRoot "README.github.md") (Join-Path $repoOut "README.md")

$gi = @"
**/bin/
**/obj/
**/TestResults/
packages/
.vs/
.cursor/
artifacts/
*.user
*.suo
*.userosscache
*.binlog
*.pdb
v*/
github-repo-*/
github-releases-*/
Backups/
publish/framework-dependent/
publish/self-contained/
"@
Write-Utf8File (Join-Path $repoOut ".gitignore") $gi

$srcDst = Join-Path $repoOut "src\IBases"
New-Item -ItemType Directory -Path $srcDst -Force | Out-Null
Invoke-Robocopy (Join-Path $root "src\IBases") $srcDst @("/E", "/XD", "bin", "obj")

# Tests required: iBases.sln references tests\IBases.Tests
$testsDst = Join-Path $repoOut "tests\IBases.Tests"
New-Item -ItemType Directory -Path $testsDst -Force | Out-Null
Invoke-Robocopy (Join-Path $root "tests\IBases.Tests") $testsDst @("/E", "/XD", "bin", "obj")

$prdDst = Join-Path $repoOut "PRD"
New-Item -ItemType Directory -Path $prdDst | Out-Null
Copy-Item (Join-Path $root "PRD\ibases.md") $prdDst
$mock = Join-Path $root "PRD\ibases-main-window-mockup-light.jpg"
if (Test-Path -LiteralPath $mock) {
    $assets = Join-Path $repoOut "Assets"
    New-Item -ItemType Directory -Path $assets | Out-Null
    Copy-Item $mock (Join-Path $assets "screenshot.jpg")
}

# Publish scripts only (no README.github duplicate; no build outputs)
$pubDst = Join-Path $repoOut "publish"
New-Item -ItemType Directory -Path $pubDst | Out-Null
Copy-Item (Join-Path $PSScriptRoot "build.ps1") $pubDst
Copy-Item (Join-Path $PSScriptRoot "pack-github.ps1") $pubDst
Copy-Item (Join-Path $PSScriptRoot "README.md") $pubDst
Copy-Item (Join-Path $PSScriptRoot "RELEASE_NOTES.template.md") $pubDst
# Needed so pack-github can rebuild public README from a cloned repo
Copy-Item (Join-Path $PSScriptRoot "README.github.md") $pubDst

# Never ship local build leftovers if present under the staged tree
Get-ChildItem -LiteralPath $repoOut -Recurse -Directory -Force -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -in @("bin", "obj") } |
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

$repoFiles = @(Get-ChildItem -LiteralPath $repoOut -Recurse -File).Count
Write-Host "    github-repo-$Version files: $repoFiles"

# --- github-releases ---
Write-Host "==> v$Version/github-releases-$Version -> $relOut" -ForegroundColor Cyan
if (Test-Path -LiteralPath $relOut) {
    Remove-Item -LiteralPath $relOut -Recurse -Force
}
New-Item -ItemType Directory -Path $relOut | Out-Null

$fddZip = Join-Path $relOut "iBases-$Version-win-x86-framework-dependent.zip"
$scZip = Join-Path $relOut "iBases-$Version-win-x86-self-contained.zip"
Write-Host "    Zipping framework-dependent..."
New-ZipFromDir $fddDir $fddZip
Write-Host "    Zipping self-contained..."
New-ZipFromDir $scDir $scZip

$template = Join-Path $PSScriptRoot "RELEASE_NOTES.template.md"
if (-not (Test-Path -LiteralPath $template)) {
    throw "Missing $template"
}
$notes = [System.IO.File]::ReadAllText($template, $utf8NoBom).Replace("{VERSION}", $Version)
Write-Utf8File (Join-Path $relOut "RELEASE_NOTES_v$Version.md") $notes

$sums = @(
    "$(Get-FileSha256 $fddZip)  $(Split-Path $fddZip -Leaf)"
    "$(Get-FileSha256 $scZip)  $(Split-Path $scZip -Leaf)"
) -join "`n"
Write-Utf8File (Join-Path $relOut "SHA256SUMS.txt") ($sums + "`n")

Get-ChildItem -LiteralPath $relOut -File | ForEach-Object {
    Write-Host ("    {0}  ({1:N1} MB)" -f $_.Name, ($_.Length / 1MB))
}

Write-Host "Done. Upload v$Version/github-repo-$Version/ to the Git repository; attach v$Version/github-releases-$Version/* to the GitHub Release." -ForegroundColor Green

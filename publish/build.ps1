#Requires -Version 5.1
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src\IBases\IBases.csproj"

Get-Process iBases -ErrorAction SilentlyContinue | Stop-Process -Force

function Remove-Pdbs([string]$OutDir) {
    Get-ChildItem -LiteralPath $OutDir -Recurse -Filter "*.pdb" -ErrorAction SilentlyContinue |
        Remove-Item -Force -ErrorAction SilentlyContinue
}

# Keep only cultures we need; English lives in main assemblies.
$KeepCultures = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
@("ru", "ru-RU") | ForEach-Object { [void]$KeepCultures.Add($_) }

function Remove-UnusedCultures([string]$OutDir) {
    $removed = 0
    foreach ($dir in Get-ChildItem -LiteralPath $OutDir -Directory -ErrorAction SilentlyContinue) {
        $resources = @(Get-ChildItem -LiteralPath $dir.FullName -Filter "*.resources.dll" -File -ErrorAction SilentlyContinue)
        if ($resources.Count -eq 0) { continue }
        if ($KeepCultures.Contains($dir.Name)) { continue }
        Remove-Item -LiteralPath $dir.FullName -Recurse -Force
        $removed++
    }
    if ($removed -gt 0) {
        Write-Host "    Removed culture folders: $removed (kept: ru)"
    }
}

function Write-PublishStats([string]$OutDir) {
    $files = @(Get-ChildItem -LiteralPath $OutDir -Recurse -File -ErrorAction SilentlyContinue)
    $size = ($files | Measure-Object Length -Sum).Sum
    Write-Host ("    Size: {0:N1} MB, files: {1}" -f ($size / 1MB), $files.Count)
}

function Publish-Variant([string]$Name, [bool]$SelfContained) {
    $outDir = Join-Path $PSScriptRoot $Name
    Write-Host "==> $Name -> $outDir" -ForegroundColor Cyan
    if (Test-Path -LiteralPath $outDir) {
        Remove-Item -LiteralPath $outDir -Recurse -Force
    }

    $sc = if ($SelfContained) { "true" } else { "false" }
    dotnet publish $project `
        -c Release `
        -r win-x86 `
        --self-contained $sc `
        -p:PlatformTarget=x86 `
        -p:PublishDir=$outDir `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "Publish failed: $Name"
    }

    Remove-Pdbs $outDir
    Remove-UnusedCultures $outDir
    $exe = Join-Path $outDir "iBases.exe"
    if (-not (Test-Path -LiteralPath $exe)) {
        throw "Publish incomplete: missing iBases.exe in $outDir"
    }
    Write-PublishStats $outDir
}

Publish-Variant "framework-dependent" $false
Publish-Variant "self-contained" $true

Write-Host "Done." -ForegroundColor Green

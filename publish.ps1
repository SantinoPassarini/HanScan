#Requires -Version 5.1
<#
.SYNOPSIS
    Genera el ZIP portable de HanScan para Windows x64.

.DESCRIPTION
    Publica HanScan.exe como ejecutable único autocontenido, copia Tesseract
    (tesseract.exe, sus DLL y los modelos de idioma) dentro de la carpeta
    tesseract/, agrega licencias y arma el ZIP con su SHA256.

.PARAMETER TesseractPath
    Carpeta que contiene tesseract.exe y tessdata/. Por defecto se busca en el
    PATH y en las ubicaciones típicas de instalación.

.PARAMETER Languages
    Modelos de idioma que se copian. Por defecto kor, eng y osd.

.PARAMETER OutputRoot
    Carpeta donde se generan el ZIP y SHA256SUMS.txt. Por defecto dist/.

.PARAMETER SkipZip
    Genera solo la carpeta publicada, sin comprimir.

.EXAMPLE
    .\publish.ps1

.EXAMPLE
    .\publish.ps1 -TesseractPath 'D:\Tesseract-OCR' -Languages kor,osd
#>
[CmdletBinding()]
param(
    [string]$TesseractPath,
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string[]]$Languages = @('kor', 'eng', 'osd'),
    [string]$OutputRoot = (Join-Path $PSScriptRoot 'dist'),
    [switch]$SkipZip
)

$ErrorActionPreference = 'Stop'

$repoRoot = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($repoRoot)) {
    $repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
}

$project = Join-Path $repoRoot 'HanScan.csproj'
if (-not (Test-Path $project)) {
    throw "No se encontró HanScan.csproj en '$repoRoot'."
}

function Write-Step {
    param([string]$Message)
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Find-TesseractDirectory {
    param([string]$Requested)

    if (-not [string]::IsNullOrWhiteSpace($Requested)) {
        $resolved = $Requested.Trim().Trim('"')
        if (Test-Path $resolved -PathType Leaf) {
            if ([IO.Path]::GetFileName($resolved) -ne 'tesseract.exe') {
                throw "'$resolved' no es tesseract.exe."
            }
            return Split-Path -Parent $resolved
        }
        if (Test-Path $resolved -PathType Container) {
            return $resolved
        }
        throw "No existe la ruta de Tesseract: '$resolved'."
    }

    $fromPath = Get-Command 'tesseract.exe' -ErrorAction SilentlyContinue
    if ($fromPath) {
        return Split-Path -Parent $fromPath.Source
    }

    $candidates = @()
    if ($env:ProgramFiles) {
        $candidates += Join-Path $env:ProgramFiles 'Tesseract-OCR'
    }
    $programFilesX86 = [Environment]::GetFolderPath('ProgramFilesX86')
    if ($programFilesX86) {
        $candidates += Join-Path $programFilesX86 'Tesseract-OCR'
    }

    foreach ($candidate in $candidates) {
        if (Test-Path $candidate -PathType Container) {
            return $candidate
        }
    }

    throw 'No se encontró Tesseract. Instalalo o pasá -TesseractPath <carpeta>.'
}

function Get-ProjectVersion {
    param([string]$ProjectPath)

    [xml]$xml = Get-Content -Path $ProjectPath -Raw
    $versions = @($xml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })
    if ($versions.Count -eq 0) {
        throw "No se encontró <Version> en $ProjectPath."
    }

    return ([string]$versions[0]).Trim()
}

# --- Tesseract de origen -----------------------------------------------------

$tesseractDirectory = Find-TesseractDirectory -Requested $TesseractPath
$tesseractExe = Join-Path $tesseractDirectory 'tesseract.exe'
$tessdataDirectory = Join-Path $tesseractDirectory 'tessdata'

if (-not (Test-Path $tesseractExe -PathType Leaf)) {
    throw "No se encontró tesseract.exe en '$tesseractDirectory'."
}
if (-not (Test-Path $tessdataDirectory -PathType Container)) {
    throw "No se encontró la carpeta tessdata en '$tesseractDirectory'."
}

$languageFiles = @()
foreach ($language in $Languages) {
    $traineddata = Join-Path $tessdataDirectory "$language.traineddata"
    if (-not (Test-Path $traineddata -PathType Leaf)) {
        throw "Falta el modelo '$language.traineddata' en '$tessdataDirectory'."
    }
    $languageFiles += $traineddata
}

$dllFiles = @(Get-ChildItem -Path $tesseractDirectory -Filter '*.dll' -File)
if ($dllFiles.Count -eq 0) {
    throw "No se encontraron DLLs de Tesseract en '$tesseractDirectory'."
}

# --- Preparar salida ---------------------------------------------------------

$version = Get-ProjectVersion -ProjectPath $project
$packageName = "HanScan-$version-$Runtime"
$stagingDirectory = Join-Path $OutputRoot $packageName
$zipPath = Join-Path $OutputRoot "$packageName.zip"
$checksumsPath = Join-Path $OutputRoot 'SHA256SUMS.txt'

if (Test-Path $stagingDirectory) {
    Remove-Item -Path $stagingDirectory -Recurse -Force
}
if ((Test-Path $zipPath) -and -not $SkipZip) {
    Remove-Item -Path $zipPath -Force
}

New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null

# --- Publicar HanScan --------------------------------------------------------

Write-Step "Publicando HanScan $version ($Runtime, self-contained, single-file)"
& dotnet publish $project `
    -c $Configuration `
    -r $Runtime `
    -p:PublishProfile=win-x64 `
    -o $stagingDirectory `
    --nologo

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish falló con código $LASTEXITCODE."
}

$publishedExe = Join-Path $stagingDirectory 'HanScan.exe'
if (-not (Test-Path $publishedExe -PathType Leaf)) {
    throw "dotnet publish no generó HanScan.exe en '$stagingDirectory'."
}

# --- Copiar Tesseract --------------------------------------------------------

Write-Step 'Copiando Tesseract'
$bundleDirectory = Join-Path $stagingDirectory 'tesseract'
$bundleTessdata = Join-Path $bundleDirectory 'tessdata'
New-Item -ItemType Directory -Path $bundleTessdata -Force | Out-Null

Copy-Item -Path $tesseractExe -Destination $bundleDirectory -Force
$dllFiles | Copy-Item -Destination $bundleDirectory -Force
$languageFiles | Copy-Item -Destination $bundleTessdata -Force

$pdfFont = Join-Path $tessdataDirectory 'pdf.ttf'
if (Test-Path $pdfFont -PathType Leaf) {
    Copy-Item -Path $pdfFont -Destination $bundleTessdata -Force
}

$tesseractLicense = Join-Path $tesseractDirectory 'doc\LICENSE'
if (Test-Path $tesseractLicense -PathType Leaf) {
    Copy-Item -Path $tesseractLicense -Destination (Join-Path $bundleDirectory 'LICENSE') -Force
}

# --- Documentos de la distribución ------------------------------------------

Copy-Item -Path (Join-Path $repoRoot 'LICENSE') -Destination (Join-Path $stagingDirectory 'LICENSE.txt') -Force
Copy-Item -Path (Join-Path $repoRoot 'THIRD-PARTY-NOTICES.txt') -Destination $stagingDirectory -Force
Copy-Item -Path (Join-Path $repoRoot 'packaging\LEEME.txt') -Destination (Join-Path $stagingDirectory 'LEEME.txt') -Force

# --- ZIP y checksum ----------------------------------------------------------

$exeSizeMb = [math]::Round((Get-Item $publishedExe).Length / 1MB, 1)
Write-Host "    HanScan.exe: $exeSizeMb MB"

if (-not $SkipZip) {
    Write-Step "Comprimiendo $packageName.zip"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory(
        $stagingDirectory,
        $zipPath,
        [IO.Compression.CompressionLevel]::Optimal,
        $false)

    $hash = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $zipFileName = [IO.Path]::GetFileName($zipPath)
    "$hash  $zipFileName" | Set-Content -Path $checksumsPath -Encoding Ascii

    $zipSizeMb = [math]::Round((Get-Item $zipPath).Length / 1MB, 1)
    Write-Step 'Listo'
    Write-Host "    Carpeta: $stagingDirectory"
    Write-Host "    ZIP:     $zipPath ($zipSizeMb MB)"
    Write-Host "    SHA256:  $hash"
    Write-Host "    Sumas:   $checksumsPath"
}
else {
    Write-Step 'Listo (sin ZIP)'
    Write-Host "    Carpeta: $stagingDirectory"
}

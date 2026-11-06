<#
    Gera o instalador do CapturaTela.

    1. Publica o app (Release, win-x64, já com o .NET embutido,
       então quem instalar não precisa instalar o .NET).
    2. Compila installer\CapturaTela.iss com o Inno Setup.

    Resultado: artifacts\installer\CapturaTela-Setup-<versão>.exe

    Pré-requisitos (uma vez só):
        winget install Microsoft.DotNet.SDK.10
        winget install JRSoftware.InnoSetup

    Uso (na raiz do repositório):
        powershell -ExecutionPolicy Bypass -File .\build-installer.ps1

    A versão vem de <Version> em CapturaTela\CapturaTela.csproj.
    Para lançar uma nova versão, aumente esse número e rode de novo.
#>

$ErrorActionPreference = "Stop"

$root       = $PSScriptRoot
$project    = Join-Path $root "CapturaTela\CapturaTela.csproj"
$issFile    = Join-Path $root "installer\CapturaTela.iss"
$publishDir = Join-Path $root "artifacts\publish"
$outputDir  = Join-Path $root "artifacts\installer"


function Find-Tool {
    param(
        [string]$CommandName,
        [string[]]$Candidates
    )

    $command = Get-Command $CommandName -ErrorAction SilentlyContinue
    if ($command) {
        return $command.Source
    }

    foreach ($candidate in $Candidates) {
        if ($candidate -and (Test-Path $candidate)) {
            return $candidate
        }
    }

    return $null
}


# -------------------------------------------------------------
# Ferramentas
# -------------------------------------------------------------

$dotnet = Find-Tool "dotnet" @(
    "$env:ProgramFiles\dotnet\dotnet.exe"
)

if (-not $dotnet) {
    throw "O .NET SDK não foi encontrado. Instale com: winget install Microsoft.DotNet.SDK.10 (depois abra um novo terminal)."
}

$iscc = Find-Tool "iscc" @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)

if (-not $iscc) {
    throw "O Inno Setup 6 não foi encontrado. Instale com: winget install JRSoftware.InnoSetup"
}


# -------------------------------------------------------------
# Versão
# -------------------------------------------------------------

[xml]$projectXml = Get-Content $project -Raw -Encoding UTF8

$version = $projectXml.Project.PropertyGroup |
    ForEach-Object { $_.Version } |
    Where-Object { $_ } |
    Select-Object -First 1

if (-not $version) {
    $version = "1.0.0"
}

Write-Host ""
Write-Host "CapturaTela $version" -ForegroundColor Cyan
Write-Host ""


# -------------------------------------------------------------
# 1. Publicar
# -------------------------------------------------------------

Write-Host "[1/2] Publicando o app..." -ForegroundColor Yellow

# Pasta limpa: evita levar arquivos de versões antigas
if (Test-Path $publishDir) {
    Remove-Item $publishDir -Recurse -Force
}

& $dotnet publish $project `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:PublishReadyToRun=true `
    -o $publishDir

if ($LASTEXITCODE -ne 0) {
    throw "Falha ao publicar o app (dotnet publish retornou $LASTEXITCODE)."
}


# -------------------------------------------------------------
# 2. Gerar o instalador
# -------------------------------------------------------------

Write-Host ""
Write-Host "[2/2] Gerando o instalador..." -ForegroundColor Yellow

New-Item -ItemType Directory -Force $outputDir | Out-Null

& $iscc `
    "/DAppVersion=$version" `
    "/DPublishDir=$publishDir" `
    "/DOutputDir=$outputDir" `
    $issFile

if ($LASTEXITCODE -ne 0) {
    throw "Falha ao gerar o instalador (ISCC retornou $LASTEXITCODE)."
}


$setup = Join-Path $outputDir "CapturaTela-Setup-$version.exe"
$sizeMb = [math]::Round((Get-Item $setup).Length / 1MB, 1)

Write-Host ""
Write-Host "Instalador pronto ($sizeMb MB):" -ForegroundColor Green
Write-Host "  $setup"
Write-Host ""

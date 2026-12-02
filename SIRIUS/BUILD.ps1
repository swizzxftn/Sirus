<#
    SIRIUS — script de publication officiel (Windows 10/11 x64).

    Étapes réelles :
      1. Vérification du SDK .NET 8
      2. Restauration des dépendances
      3. Compilation Release
      4. Exécution des tests (sauf -NoTests)
      5. Publication self-contained / single-file win-x64
      6. Vérification de Sirius.exe
      7. Création de FINAL et copie du seul exécutable

    Exemples :
      .\BUILD.ps1
      .\BUILD.ps1 -NoTests
      .\BUILD.ps1 -NoPause
#>

[CmdletBinding()]
param(
    [switch]$NoTests,
    [switch]$NoPause
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$solution      = Join-Path $root 'SIRIUS.sln'
$appProject    = Join-Path $root 'src\Sirius.App\Sirius.App.csproj'
$testsProject  = Join-Path $root 'tests\Sirius.Tests\Sirius.Tests.csproj'
$publishDir    = Join-Path $root 'src\Sirius.App\bin\Release\net8.0-windows\win-x64\publish'
$finalDir      = Join-Path $root 'FINAL'
$finalExe      = Join-Path $finalDir 'Sirius.exe'

function Write-Step([string]$text) {
    Write-Host ''
    Write-Host "==> $text" -ForegroundColor Cyan
}

function Fail([string]$text) {
    Write-Host ''
    Write-Host "ECHEC : $text" -ForegroundColor Red
    if (-not $NoPause) { Read-Host 'Appuyez sur Entree pour fermer' }
    exit 1
}

try {
    Write-Host 'SIRIUS - Your downloads. Your universe.' -ForegroundColor White
    Write-Host 'Publication Windows x64 (WPF / .NET 8 / MonoTorrent)' -ForegroundColor DarkGray

    # ------------------------------------------------------------------
    Write-Step 'Verification du SDK .NET'
    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $dotnet) {
        Fail "Le SDK .NET est introuvable. Installez .NET 8 SDK : https://dotnet.microsoft.com/download/dotnet/8.0"
    }

    $sdks = & dotnet --list-sdks
    if ($LASTEXITCODE -ne 0 -or -not $sdks) {
        Fail 'Impossible de lister les SDK .NET installes.'
    }

    $hasNet8 = @($sdks | Where-Object { $_ -match '^8\.' })
    if (-not $hasNet8) {
        Write-Host 'SDK .NET 8 absent :' -ForegroundColor Yellow
        $sdks | ForEach-Object { Write-Host "  $_" -ForegroundColor DarkGray }
        Fail 'Le SDK .NET 8 (ou superieur) est requis pour compiler une application WPF .NET 8.'
    }

    Write-Host "SDK detecte : $($hasNet8[0])" -ForegroundColor Green

    # ------------------------------------------------------------------
    Write-Step 'Restauration des dependances'
    & dotnet restore $solution
    if ($LASTEXITCODE -ne 0) { Fail 'La restauration NuGet a echoue (MonoTorrent, xunit).' }

    # ------------------------------------------------------------------
    Write-Step 'Compilation Release'
    & dotnet build $solution -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { Fail 'La compilation Release a echoue.' }

    # ------------------------------------------------------------------
    if (-not $NoTests) {
        Write-Step 'Tests automatises'
        & dotnet test $testsProject -c Release --no-build --logger "console;verbosity=normal"
        if ($LASTEXITCODE -ne 0) { Fail 'Des tests ont echoue : publication interrompue.' }
    } else {
        Write-Host 'Tests ignores (-NoTests).' -ForegroundColor Yellow
    }

    # ------------------------------------------------------------------
    Write-Step 'Publication self-contained single-file win-x64'
    if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }

    & dotnet publish $appProject `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -p:GenerateDocumentationFile=false `
        -o $publishDir
    if ($LASTEXITCODE -ne 0) { Fail 'La publication a echoue.' }

    # ------------------------------------------------------------------
    Write-Step 'Verification de l executable'
    $exe = Join-Path $publishDir 'Sirius.exe'
    if (-not (Test-Path $exe)) { Fail "Sirius.exe est absent du dossier de publication : $publishDir" }

    $exeInfo = Get-Item $exe
    if ($exeInfo.Length -lt 1MB) {
        Fail "Sirius.exe est suspicieusement petit ($([math]::Round($exeInfo.Length / 1MB, 2)) Mo) : la publication self-contained a probablement echoue."
    }

    $otherFiles = Get-ChildItem $publishDir -File | Where-Object { $_.Name -ne 'Sirius.exe' -and $_.Extension -ne '.pdb' }
    if ($otherFiles) {
        Write-Host 'Fichiers additionnels detectes dans la publication :' -ForegroundColor Yellow
        $otherFiles | ForEach-Object { Write-Host "  $($_.Name)" -ForegroundColor DarkGray }
        Fail 'La publication n est pas strictement mono-fichier : des dependances externes subsistent.'
    }

    Write-Host ("Sirius.exe : {0:N2} Mo" -f ($exeInfo.Length / 1MB)) -ForegroundColor Green

    # ------------------------------------------------------------------
    Write-Step 'Creation de FINAL'
    if (-not (Test-Path $finalDir)) { New-Item -ItemType Directory -Path $finalDir | Out-Null }
    if (Test-Path $finalExe) { Remove-Item $finalExe -Force }

    Copy-Item $exe $finalExe -Force
    if (-not (Test-Path $finalExe)) { Fail 'La copie vers FINAL a echoue.' }

    $finalInfo = Get-Item $finalExe
    Write-Host ''
    Write-Host 'SUCCES' -ForegroundColor Green
    Write-Host "Executable : $finalExe" -ForegroundColor White
    Write-Host ("Taille     : {0:N2} Mo" -f ($finalInfo.Length / 1MB)) -ForegroundColor White
    Write-Host "Version    : $($finalInfo.VersionInfo.FileVersion)" -ForegroundColor White
    Write-Host 'Le dossier FINAL ne contient que Sirius.exe (self-contained, win-x64).' -ForegroundColor Gray
    Write-Host 'Lancez Sirius.exe sur Windows 10/11 x64. Aucun runtime .NET a installer.' -ForegroundColor Gray

    if (-not $NoPause) { Read-Host 'Appuyez sur Entree pour fermer' }
    exit 0
}
catch {
    Write-Host ''
    Write-Host "ECHEC INATTENDU : $($_.Exception.Message)" -ForegroundColor Red
    Write-Host $_.ScriptStackTrace -ForegroundColor DarkGray
    if (-not $NoPause) { Read-Host 'Appuyez sur Entree pour fermer' }
    exit 1
}
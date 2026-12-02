<#
.SYNOPSIS
  Genera el instalador de CorrectorTexto: publica la app autocontenida y compila el instalador con Inno Setup.

.DESCRIPTION
  Resultado en .\artifacts\:
    CorrectorTexto-Setup-X.Y.Z.exe          instalador (no necesita .NET en el PC destino)
    CorrectorTexto-Setup-X.Y.Z.exe.sha256   huella que la app comprueba antes de actualizarse

  Para publicar una versión nueva:
    1. Sube <Version> en CorrectorTexto.csproj.
    2. .\build-release.ps1
    3. gh release create vX.Y.Z artifacts\CorrectorTexto-Setup-X.Y.Z.exe artifacts\CorrectorTexto-Setup-X.Y.Z.exe.sha256 --title "vX.Y.Z" --notes "..."
#>
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
Set-Location $root

[xml]$proj = Get-Content (Join-Path $root 'CorrectorTexto.csproj') -Encoding UTF8
$version = ($proj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if (-not $version) { throw 'No se encontró <Version> en CorrectorTexto.csproj' }
Write-Host "Versión $version"

$artifacts = Join-Path $root 'artifacts'
$appDir = Join-Path $artifacts 'app'
if (Test-Path $appDir) { Remove-Item $appDir -Recurse -Force }

# 1) Publicación autocontenida en un solo .exe SIN comprimir: Windows lo carga directamente desde el
#    disco y la app usa ~12 MB de RAM en vez de ~37 MB. El instalador sí va comprimido (LZMA).
dotnet publish (Join-Path $root 'CorrectorTexto.csproj') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=false -p:DebugType=none -o $appDir -nologo
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish falló' }

# 2) Instalador con Inno Setup.
$isccCmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
$iscc = @(
    $(if ($isccCmd) { $isccCmd.Source }),
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) { throw 'No se encontró Inno Setup 6 (ISCC.exe). Instálalo con: winget install JRSoftware.InnoSetup' }

& $iscc "/DAppVersion=$version" "/DSourceDir=$appDir" (Join-Path $root 'installer\CorrectorTexto.iss')
if ($LASTEXITCODE -ne 0) { throw 'La compilación del instalador falló' }

# 3) Huella SHA-256 (formato "hash  nombre").
$setup = Join-Path $artifacts "CorrectorTexto-Setup-$version.exe"
$hash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  CorrectorTexto-Setup-$version.exe" | Set-Content "$setup.sha256" -Encoding ascii -NoNewline

$mb = [math]::Round((Get-Item $setup).Length / 1MB, 1)
Write-Host "Listo: $setup ($mb MB)"
Write-Host "SHA-256: $hash"

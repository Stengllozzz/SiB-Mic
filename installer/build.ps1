#Requires -Version 5.1
<#
.SYNOPSIS
    Сборка установщика SiB-Mic (Inno Setup).

.DESCRIPTION
    1. Публикует SiBMic.exe одним self-contained файлом в publish\.
    2. Скачивает официальные VB-CABLE Driver Pack и Android platform-tools (ADB)
       в installer\cache и распаковывает нужные файлы в installer\deps.
    3. Компилирует installer\SiBMic.iss через ISCC.exe.
    Готовый установщик: build\installer\SiBMic-Setup-<версия>.exe

.PARAMETER SkipPublish
    Не пересобирать publish\SiBMic.exe (использовать уже готовый).

.PARAMETER SkipDeps
    Не скачивать зависимости (использовать уже распакованные installer\deps).
#>
[CmdletBinding()]
param(
    [switch]$SkipPublish,
    [switch]$SkipDeps
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $scriptDir
$publishDir = Join-Path $root 'publish'
$cacheDir = Join-Path $scriptDir 'cache'
$depsDir = Join-Path $scriptDir 'deps'
$issFile = Join-Path $scriptDir 'SiBMic.iss'

$vbCableUrl = 'https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack43.zip'
$platformToolsUrl = 'https://dl.google.com/android/repository/platform-tools-latest-windows.zip'

function Write-Step([string]$Text) {
    Write-Host ''
    Write-Host "== $Text" -ForegroundColor Cyan
}

function Find-Iscc {
    $programFilesX86 = [Environment]::GetFolderPath('ProgramFilesX86')
    $programFiles = [Environment]::GetFolderPath('ProgramFiles')
    $localPrograms = Join-Path $env:LOCALAPPDATA 'Programs'
    $candidates = @(
        (Join-Path $programFilesX86 'Inno Setup 6\ISCC.exe'),
        (Join-Path $programFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path $localPrograms 'Inno Setup 6\ISCC.exe')
    )
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) {
            return $candidate
        }
    }

    throw 'ISCC.exe не найден. Установите Inno Setup 6: winget install JRSoftware.InnoSetup'
}

function Get-ProjectVersion {
    $props = [xml](Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw -Encoding UTF8)
    $version = $props.Project.PropertyGroup.Version
    if (-not $version) {
        $version = $props.Project.PropertyGroup[0].Version
    }

    if (-not $version) {
        throw 'Не удалось определить версию из Directory.Build.props.'
    }

    return $version.ToString().Trim()
}

function Invoke-Download([string]$Url, [string]$TargetFile) {
    if (Test-Path -LiteralPath $TargetFile) {
        Write-Host "Уже скачано: $TargetFile"
        return
    }

    Write-Host "Скачивание: $Url"
    $tempFile = "$TargetFile.part"
    if (Test-Path -LiteralPath $tempFile) {
        Remove-Item -LiteralPath $tempFile -Force
    }

    $oldProgress = $ProgressPreference
    $ProgressPreference = 'SilentlyContinue'
    try {
        Invoke-WebRequest -Uri $Url -OutFile $tempFile -UseBasicParsing
    }
    finally {
        $ProgressPreference = $oldProgress
    }

    Move-Item -LiteralPath $tempFile -Destination $TargetFile -Force
    $size = (Get-Item -LiteralPath $TargetFile).Length
    Write-Host ("Скачано: {0:N0} байт" -f $size)
}

# --- Проверка ISCC -----------------------------------------------------------
$iscc = Find-Iscc
$version = Get-ProjectVersion
Write-Host "ISCC: $iscc"
Write-Host "Версия: $version"

# --- 1. Публикация приложения -----------------------------------------------
if (-not $SkipPublish) {
    Write-Step 'Публикация SiBMic.exe (Release, win-x64, self-contained)'
    if (Test-Path -LiteralPath $publishDir) {
        Remove-Item -LiteralPath $publishDir -Recurse -Force
    }

    & dotnet publish (Join-Path $root 'src\SiBMic.App\SiBMic.App.csproj') `
        -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None `
        -o $publishDir
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish завершился с ошибкой (код $LASTEXITCODE)."
    }
}

$exePath = Join-Path $publishDir 'SiBMic.exe'
if (-not (Test-Path -LiteralPath $exePath)) {
    throw "Не найден $exePath. Запустите скрипт без -SkipPublish."
}

# --- 2. Зависимости ----------------------------------------------------------
if (-not $SkipDeps) {
    Write-Step 'Подготовка зависимостей (VB-CABLE и ADB)'
    New-Item -ItemType Directory -Force -Path $cacheDir, $depsDir | Out-Null

    # VB-CABLE: официальный пакет VB-Audio.
    $vbDir = Join-Path $depsDir 'vbcable'
    if (-not (Test-Path -LiteralPath (Join-Path $vbDir 'VBCABLE_Setup_x64.exe'))) {
        $vbZip = Join-Path $cacheDir 'VBCABLE_Driver_Pack43.zip'
        Invoke-Download -Url $vbCableUrl -TargetFile $vbZip
        if (Test-Path -LiteralPath $vbDir) {
            Remove-Item -LiteralPath $vbDir -Recurse -Force
        }

        Expand-Archive -LiteralPath $vbZip -DestinationPath $vbDir -Force
        if (-not (Test-Path -LiteralPath (Join-Path $vbDir 'VBCABLE_Setup_x64.exe'))) {
            throw 'В архиве VB-CABLE нет VBCABLE_Setup_x64.exe.'
        }
    }
    else {
        Write-Host "VB-CABLE уже распакован: $vbDir"
    }

    # ADB: только adb.exe и две библиотеки — их ищет AdbManager.
    $adbDir = Join-Path $depsDir 'platform-tools'
    $adbFiles = @('adb.exe', 'AdbWinApi.dll', 'AdbWinUsbApi.dll')
    $adbReady = $true
    foreach ($name in $adbFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $adbDir $name))) {
            $adbReady = $false
        }
    }

    if (-not $adbReady) {
        $ptZip = Join-Path $cacheDir 'platform-tools-latest-windows.zip'
        Invoke-Download -Url $platformToolsUrl -TargetFile $ptZip

        $extractDir = Join-Path $cacheDir 'platform-tools-extract'
        if (Test-Path -LiteralPath $extractDir) {
            Remove-Item -LiteralPath $extractDir -Recurse -Force
        }

        Expand-Archive -LiteralPath $ptZip -DestinationPath $extractDir -Force
        $sourceDir = Join-Path $extractDir 'platform-tools'
        if (-not (Test-Path -LiteralPath $sourceDir)) {
            throw 'В архиве platform-tools нет папки platform-tools.'
        }

        New-Item -ItemType Directory -Force -Path $adbDir | Out-Null
        foreach ($name in ($adbFiles + 'NOTICE.txt')) {
            $sourceFile = Join-Path $sourceDir $name
            if (Test-Path -LiteralPath $sourceFile) {
                Copy-Item -LiteralPath $sourceFile -Destination (Join-Path $adbDir $name) -Force
            }
            elseif ($name -ne 'NOTICE.txt') {
                throw "В архиве platform-tools нет файла $name."
            }
        }

        Remove-Item -LiteralPath $extractDir -Recurse -Force
    }
    else {
        Write-Host "ADB уже подготовлен: $adbDir"
    }
}

# --- 3. Компиляция установщика ----------------------------------------------
Write-Step 'Компиляция установщика (ISCC)'
& $iscc "/DAppVersion=$version" $issFile
if ($LASTEXITCODE -ne 0) {
    throw "ISCC завершился с ошибкой (код $LASTEXITCODE)."
}

$setupPath = Join-Path $root "build\installer\SiBMic-Setup-$version.exe"
if (-not (Test-Path -LiteralPath $setupPath)) {
    throw "Установщик не найден: $setupPath"
}

$size = (Get-Item -LiteralPath $setupPath).Length
Write-Host ''
Write-Host ("Готово: {0} ({1:N1} МБ)" -f $setupPath, ($size / 1MB)) -ForegroundColor Green

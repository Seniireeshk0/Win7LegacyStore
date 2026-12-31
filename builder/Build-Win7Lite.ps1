<#
.SYNOPSIS
    Автоматический сборщик лёгкого образа Windows 7 SP1 Lite (x86 / x64)
    для старых ПК (ASUS Eee PC, ASUS X55A и аналогов).

.DESCRIPTION
    1. Распаковывает оригинальный ISO Windows 7 SP1.
    2. Монтирует install.wim (и при необходимости boot.wim) через DISM.
    3. Интегрирует обновления из builder\updates\ (UpdatePack7R2.exe или .msu/.cab).
    4. Интегрирует драйверы из builder\drivers\x86 или x64 (USB 3.0, AHCI, NVMe, Wi-Fi).
    5. Отключает лишние компоненты (Media Center, Tablet PC, Игры, Гаджеты, XPS).
    6. Копирует $OEM$ набор: Win7LegacyStore.exe, catalog.json, Win7LiteLauncher.exe, твики, SetupComplete.cmd.
    7. Опционально встраивает Win7LiteLauncher.exe (flblauncher-style) прямо в WinPE (boot.wim).
    8. Собирает загрузочный ISO через oscdimg.exe.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$IsoPath,

    [string]$OutputIso = ".\Win7_Legacy_Lite.iso",

    [int]$EditionIndex = 1,

    [ValidateSet("auto", "x86", "x64")]
    [string]$Arch = "auto",

    [switch]$IntegrateWinPELauncher,

    [switch]$RemoveBloat = $true,

    [switch]$CompressEsd
)

$ErrorActionPreference = "Stop"

function Write-Step([string]$Message) {
    Write-Host ""
    Write-Host "=== $Message ===" -ForegroundColor Cyan
}

function Find-Oscdimg {
    $cmd = Get-Command oscdimg.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $candidates = @(
        "${env:ProgramFiles(x86)}\Windows Kits\10\Assessment and Deployment Kit\Deployment Tools\amd64\Oscdimg\oscdimg.exe",
        "${env:ProgramFiles(x86)}\Windows Kits\10\Assessment and Deployment Kit\Deployment Tools\x86\Oscdimg\oscdimg.exe",
        "${env:ProgramFiles(x86)}\Windows Kits\8.1\Assessment and Deployment Kit\Deployment Tools\amd64\Oscdimg\oscdimg.exe",
        "${env:ProgramFiles}\Windows AIK\Tools\amd64\oscdimg.exe",
        "${env:ProgramFiles}\Windows AIK\Tools\x86\oscdimg.exe"
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) { return $c }
    }
    return $null
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$rootDir = Split-Path -Parent $scriptDir
$workDir = Join-Path $scriptDir "_work"
$isoExtract = Join-Path $workDir "iso"
$mountInstall = Join-Path $workDir "mount_install"
$mountBoot = Join-Path $workDir "mount_boot"

if (-not (Test-Path $IsoPath)) {
    throw "ISO-файл не найден: $IsoPath"
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    throw "Запустите PowerShell от имени администратора для работы с DISM и монтированием образов."
}

$oscdimg = Find-Oscdimg
if (-not $oscdimg) {
    Write-Warning "oscdimg.exe не найден. Установите Windows ADK (Deployment Tools), например:"
    Write-Warning "  winget install Microsoft.WindowsADK"
    Write-Warning "Продолжаем подготовку папки ISO (финальную сборку ISO можно выполнить после установки ADK)."
}

Write-Step "1. Подготовка рабочих каталогов"
if (Test-Path $workDir) {
    Remove-Item -Path $workDir -Recurse -Force
}
New-Item -ItemType Directory -Path $isoExtract, $mountInstall, $mountBoot -Force | Out-Null

Write-Step "2. Монтирование и распаковка исходного ISO"
$mounted = Mount-DiskImage -ImagePath (Resolve-Path $IsoPath).Path -PassThru
try {
    $vol = $mounted | Get-Volume
    $driveLetter = "$($vol.DriveLetter):\"
    Write-Host "Смонтирован как $driveLetter"
    robocopy $driveLetter $isoExtract /E /NFL /NDL /NJH /NJS /NC /NS | Out-Null
}
finally {
    Dismount-DiskImage -ImagePath (Resolve-Path $IsoPath).Path | Out-Null
}

# Снять атрибут ReadOnly со скопированных файлов
Get-ChildItem -Path $isoExtract -Recurse -Force | ForEach-Object {
    try { $_.Attributes = $_.Attributes -band (-bnot [IO.FileAttributes]::ReadOnly) } catch {}
}

$installWim = Join-Path $isoExtract "sources\install.wim"
$bootWim = Join-Path $isoExtract "sources\boot.wim"
if (-not (Test-Path $installWim)) {
    throw "В образе не найден sources\install.wim"
}

if ($Arch -eq "auto") {
    $wimInfo = dism.exe /Get-WimInfo /WimFile:"$installWim" /Index:$EditionIndex | Out-String
    if ($wimInfo -match "x64|amd64") {
        $Arch = "x64"
    } else {
        $Arch = "x86"
    }
}
Write-Host "Целевая архитектура образа: $Arch (Index: $EditionIndex)" -ForegroundColor Green

Write-Step "3. Интеграция обновлений из builder\updates"
$updatesDir = Join-Path $scriptDir "updates"
if (Test-Path $updatesDir) {
    $updatePack = Get-ChildItem -Path $updatesDir -Filter "UpdatePack7R2*.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($updatePack) {
        Write-Host "Найден UpdatePack7R2: $($updatePack.Name). Запуск интеграции..."
        & $updatePack.FullName /WimFile="$installWim" /Index=$EditionIndex /NoUSB /Optimize
    }
}

Write-Step "4. Монтирование install.wim (Index $EditionIndex)"
dism.exe /Mount-Wim /WimFile:"$installWim" /Index:$EditionIndex /MountDir:"$mountInstall"
if ($LASTEXITCODE -ne 0) { throw "Ошибка монтирования install.wim" }

try {
    if (Test-Path $updatesDir) {
        $archUpdatesDir = Join-Path $updatesDir $Arch
        $msuFiles = @()
        if (Test-Path $archUpdatesDir) {
            $msuFiles += Get-ChildItem -Path $archUpdatesDir -Include "*.msu", "*.cab" -File -Recurse -ErrorAction SilentlyContinue
        }
        $msuFiles += Get-ChildItem -Path $updatesDir -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in ".msu", ".cab" }
        foreach ($pkg in $msuFiles) {
            Write-Host "Интеграция пакета [$Arch]: $($pkg.Name)"
            dism.exe /Image:"$mountInstall" /Add-Package /PackagePath:"$($pkg.FullName)"
        }
    }

    $driversDir = Join-Path $scriptDir "drivers\$Arch"
    if (Test-Path $driversDir) {
        $infs = Get-ChildItem -Path $driversDir -Filter "*.inf" -Recurse -ErrorAction SilentlyContinue
        if ($infs.Count -gt 0) {
            Write-Step "5. Интеграция драйверов ($Arch) в install.wim"
            dism.exe /Image:"$mountInstall" /Add-Driver /Driver:"$driversDir" /Recurse /ForceUnsigned
        }
    }

    if ($RemoveBloat) {
        Write-Step "6. Облегчение образа (отключение лишних компонентов Win7)"
        $featuresToDisable = @(
            "MediaCenter",
            "MediaPlayback",
            "TabletPCOC",
            "InboxGames",
            "More Games",
            "Solitaire",
            "SpiderSolitaire",
            "Hearts",
            "FreeCell",
            "Minesweeper",
            "PurblePlace",
            "Chess",
            "Shanghai",
            "Internet Games",
            "Xps-Foundation-Xps-Viewer",
            "Printing-XPSServices-Features",
            "WindowsGadgetPlatform",
            "Microsoft-Windows-MobilePC-Client-Premium-Package-net"
        )
        foreach ($feat in $featuresToDisable) {
            dism.exe /Image:"$mountInstall" /Disable-Feature /FeatureName:"$feat" /NoRestart | Out-Null
        }
    }

    Write-Step "7. Встраивание твиков, Win7 Legacy Store, Win7LiteLauncher и OEM-пакета"
    $oemSrc = Join-Path $scriptDir "oem"
    $oemDst = Join-Path $isoExtract "sources\`$OEM`$"
    if (Test-Path $oemSrc) {
        New-Item -ItemType Directory -Path $oemDst -Force | Out-Null
        robocopy $oemSrc $oemDst /E /NFL /NDL /NJH /NJS /NC /NS | Out-Null
    }

    $oemScriptsDst = Join-Path $oemDst "`$`$\Setup\Scripts"
    New-Item -ItemType Directory -Path $oemScriptsDst -Force | Out-Null

    $distDir = Join-Path $rootDir "dist"
    foreach ($f in @("Win7LegacyStore.exe", "Win7LiteLauncher.exe")) {
        $srcFile = Join-Path $distDir $f
        if (Test-Path $srcFile) {
            Copy-Item -Path $srcFile -Destination (Join-Path $oemScriptsDst $f) -Force
        }
    }
    $catalogSrc = Join-Path $rootDir "store\catalog.json"
    if (Test-Path $catalogSrc) {
        Copy-Item -Path $catalogSrc -Destination (Join-Path $oemScriptsDst "catalog.json") -Force
    }

    $appsSrc = Join-Path $scriptDir "apps"
    if (Test-Path $appsSrc) {
        $appsDst = Join-Path $oemDst "`$`$\Setup\Apps"
        New-Item -ItemType Directory -Path $appsDst -Force | Out-Null
        robocopy $appsSrc $appsDst /E /NFL /NDL /NJH /NJS /NC /NS | Out-Null
    }

    Write-Step "8. Сохранение изменений install.wim"
    dism.exe /Unmount-Wim /MountDir:"$mountInstall" /Commit
    if ($LASTEXITCODE -ne 0) { throw "Ошибка сохранения install.wim" }
}
catch {
    Write-Warning "Откат изменений install.wim..."
    dism.exe /Unmount-Wim /MountDir:"$mountInstall" /Discard | Out-Null
    throw
}

if (Test-Path $bootWim) {
    $driversDir = Join-Path $scriptDir "drivers\$Arch"
    $hasBootDrivers = (Test-Path $driversDir) -and ((Get-ChildItem -Path $driversDir -Filter "*.inf" -Recurse -ErrorAction SilentlyContinue).Count -gt 0)
    if ($IntegrateWinPELauncher -or $hasBootDrivers) {
        Write-Step "9. Обновление boot.wim (Index 2)"
        dism.exe /Mount-Wim /WimFile:"$bootWim" /Index:2 /MountDir:"$mountBoot"
        try {
            if ($hasBootDrivers) {
                dism.exe /Image:"$mountBoot" /Add-Driver /Driver:"$driversDir" /Recurse /ForceUnsigned
            }
            if ($IntegrateWinPELauncher) {
                $launcherSrc = Join-Path $rootDir "dist\Win7LiteLauncher.exe"
                $storeSrc = Join-Path $rootDir "dist\Win7LegacyStore.exe"
                $peTools = Join-Path $mountBoot "Windows\System32\Win7Lite"
                New-Item -ItemType Directory -Path $peTools -Force | Out-Null
                if (Test-Path $launcherSrc) { Copy-Item $launcherSrc $peTools -Force }
                if (Test-Path $storeSrc) { Copy-Item $storeSrc $peTools -Force }
                if (Test-Path $catalogSrc) { Copy-Item $catalogSrc $peTools -Force }

                $winpeshl = @"
[LaunchApps]
%SYSTEMROOT%\System32\Win7Lite\Win7LiteLauncher.exe
"@
                Set-Content -Path (Join-Path $mountBoot "Windows\System32\winpeshl.ini") -Value $winpeshl -Encoding Ascii
                Write-Host "Win7LiteLauncher.exe встроен в WinPE (winpeshl.ini)." -ForegroundColor Green
            }
            dism.exe /Unmount-Wim /MountDir:"$mountBoot" /Commit
        }
        catch {
            dism.exe /Unmount-Wim /MountDir:"$mountBoot" /Discard | Out-Null
            throw
        }
    }
}

if ($CompressEsd) {
    Write-Step "10. Сжатие install.wim -> install.esd (recovery)"
    $installEsd = Join-Path $isoExtract "sources\install.esd"
    dism.exe /Export-Image /SourceImageFile:"$installWim" /SourceIndex:$EditionIndex /DestinationImageFile:"$installEsd" /Compress:recovery /CheckIntegrity
    if ($LASTEXITCODE -eq 0 -and (Test-Path $installEsd)) {
        Remove-Item $installWim -Force
    }
}

if ($oscdimg) {
    Write-Step "11. Сборка загрузочного ISO"
    $etfsboot = Join-Path $isoExtract "boot\etfsboot.com"
    $efisys = Join-Path $isoExtract "efi\microsoft\boot\efisys.bin"
    $outFull = [System.IO.Path]::GetFullPath($OutputIso)

    if ((Test-Path $etfsboot) -and (Test-Path $efisys)) {
        & $oscdimg -m -o -u2 -udfver102 -bootdata:"2#p0,e,b$etfsboot#pEF,e,b$efisys" "$isoExtract" "$outFull"
    } else {
        & $oscdimg -m -o -u2 -udfver102 -b"$etfsboot" "$isoExtract" "$outFull"
    }
    if ($LASTEXITCODE -ne 0) { throw "Ошибка сборки ISO через oscdimg.exe" }
    Write-Host ""
    Write-Host "ГОТОВО! Собран образ: $outFull" -ForegroundColor Green
} else {
    Write-Host ""
    Write-Host "Подготовленная папка ISO: $isoExtract" -ForegroundColor Yellow
    Write-Host "Установите Windows ADK и повторите сборку ISO командой oscdimg." -ForegroundColor Yellow
}

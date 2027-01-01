<#
.SYNOPSIS
    Сборщик единого загрузочного образа Windows 7 SP1 Legacy Lite AIO (x86 + x64)
    в одном ISO и одном install.wim (Index 1 = x86, Index 2 = x64).

.DESCRIPTION
    1. Берёт x86 ISO как загрузочную базу (32-битный WinPE грузится на старых 32-битных и 64-битных ПК,
       а Win7LiteLauncher.exe AnyCPU + DISM могут разворачивать и x86, и x64 образы).
    2. Извлекает install.wim из x86 ISO и x64 ISO.
    3. Отдельно обрабатывает оба образа: обновления (updates\), драйверы (drivers\x86 и drivers\x64),
       отключение лишних компонентов Win7, встраивание твиков, Win7LegacyStore.exe и Win7LiteLauncher.exe.
    4. Объединяет оба образа в единый sources\install.wim (Index 1 = x86, Index 2 = x64).
    5. Удаляет sources\ei.cfg и (опционально) встраивает Win7LiteLauncher.exe в boot.wim (WinPE).
    6. Собирает загрузочный ISO через oscdimg.exe.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$IsoX86,

    [Parameter(Mandatory = $true)]
    [string]$IsoX64,

    [string]$OutputIso = ".\Win7_Legacy_Lite_AIO_x86_x64.iso",

    [int]$IndexX86 = 1,

    [int]$IndexX64 = 1,

    [switch]$IntegrateWinPELauncher = $true,

    [switch]$RemoveBloat = $true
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

function Process-WimImage {
    param(
        [string]$WimPath,
        [int]$Index,
        [string]$ArchLabel,
        [string]$MountDir,
        [string]$ScriptDir,
        [string]$RootDir,
        [bool]$DoRemoveBloat
    )

    Write-Step "Обработка образа $ArchLabel ($WimPath, Index $Index)"
    $updatesDir = Join-Path $ScriptDir "updates"
    if (Test-Path $updatesDir) {
        $updatePack = Get-ChildItem -Path $updatesDir -Filter "UpdatePack7R2*.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($updatePack) {
            Write-Host "Интеграция UpdatePack7R2 в $ArchLabel..."
            & $updatePack.FullName /WimFile="$WimPath" /Index=$Index /NoUSB /Optimize
        }
    }

    dism.exe /Mount-Wim /WimFile:"$WimPath" /Index:$Index /MountDir:"$MountDir"
    if ($LASTEXITCODE -ne 0) { throw "Ошибка монтирования $ArchLabel WIM" }

    try {
        if (Test-Path $updatesDir) {
            $archUpdatesDir = Join-Path $updatesDir $ArchLabel
            $pkgs = @()
            if (Test-Path $archUpdatesDir) {
                $pkgs += Get-ChildItem -Path $archUpdatesDir -Include "*.msu", "*.cab" -File -Recurse -ErrorAction SilentlyContinue
            }
            $pkgs += Get-ChildItem -Path $updatesDir -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in ".msu", ".cab" }
            foreach ($pkg in $pkgs) {
                Write-Host "[$ArchLabel] Пакет: $($pkg.Name)"
                dism.exe /Image:"$MountDir" /Add-Package /PackagePath:"$($pkg.FullName)"
            }
        }

        $driversDir = Join-Path $ScriptDir "drivers\$ArchLabel"
        if (Test-Path $driversDir) {
            $infs = Get-ChildItem -Path $driversDir -Filter "*.inf" -Recurse -ErrorAction SilentlyContinue
            if ($infs.Count -gt 0) {
                Write-Host "[$ArchLabel] Интеграция драйверов ($($infs.Count) .inf)..."
                dism.exe /Image:"$MountDir" /Add-Driver /Driver:"$driversDir" /Recurse /ForceUnsigned
            }
        }

        if ($DoRemoveBloat) {
            Write-Host "[$ArchLabel] Отключение лишних компонентов Win7..."
            $features = @(
                "MediaCenter", "MediaPlayback", "TabletPCOC", "InboxGames", "More Games",
                "Solitaire", "SpiderSolitaire", "Hearts", "FreeCell", "Minesweeper",
                "PurblePlace", "Chess", "Shanghai", "Internet Games",
                "Xps-Foundation-Xps-Viewer", "Printing-XPSServices-Features",
                "WindowsGadgetPlatform", "Microsoft-Windows-MobilePC-Client-Premium-Package-net"
            )
            foreach ($f in $features) {
                dism.exe /Image:"$MountDir" /Disable-Feature /FeatureName:"$f" /NoRestart | Out-Null
            }
        }

        Write-Host "[$ArchLabel] Проверка и удаление остатков Yandex и сторонних SetupComplete..."
        $yandexDirs = @(
            "Program Files",
            "Program Files (x86)",
            "ProgramData",
            "Users\Default\AppData",
            "Windows\Setup\Scripts"
        )
        foreach ($rel in $yandexDirs) {
            $full = Join-Path $MountDir $rel
            if (Test-Path $full) {
                Get-ChildItem -Path $full -Filter "*Yandex*" -Force -Recurse -ErrorAction SilentlyContinue | ForEach-Object {
                    Write-Host "  Удалено: $($_.FullName)" -ForegroundColor Yellow
                    Remove-Item -Path $_.FullName -Recurse -Force -ErrorAction SilentlyContinue
                }
            }
        }
        $oldSetupComplete = Join-Path $MountDir "Windows\Setup\Scripts\SetupComplete.cmd"
        if (Test-Path $oldSetupComplete) {
            Write-Host "  Удалён сторонний SetupComplete.cmd из образа" -ForegroundColor Yellow
            Remove-Item -Path $oldSetupComplete -Force -ErrorAction SilentlyContinue
        }

        if ($ArchLabel -eq "x64") {
            # Extract bootmgfw.efi from x64 image so UEFI & Ventoy UEFI can boot properly
            $bootmgfw = Join-Path $MountDir "Windows\Boot\EFI\bootmgfw.efi"
            if (Test-Path $bootmgfw) {
                $efiBootDir = Join-Path (Split-Path -Parent $MountDir) "iso\efi\boot"
                New-Item -ItemType Directory -Path $efiBootDir -Force | Out-Null
                Copy-Item -Path $bootmgfw -Destination (Join-Path $efiBootDir "bootx64.efi") -Force
                Write-Host "  [x64] Извлечён efi\boot\bootx64.efi из install_x64.wim" -ForegroundColor Green
            }
        }

        dism.exe /Unmount-Wim /MountDir:"$MountDir" /Commit
        if ($LASTEXITCODE -ne 0) { throw "Ошибка сохранения $ArchLabel WIM" }
    }
    catch {
        dism.exe /Unmount-Wim /MountDir:"$MountDir" /Discard | Out-Null
        throw
    }
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    throw "Запустите PowerShell от имени администратора."
}
if (-not (Test-Path $IsoX86)) { throw "x86 ISO не найден: $IsoX86" }
if (-not (Test-Path $IsoX64)) { throw "x64 ISO не найден: $IsoX64" }

$oscdimg = Find-Oscdimg
if (-not $oscdimg) {
    Write-Warning "oscdimg.exe не найден! Установите Windows ADK: winget install Microsoft.WindowsADK"
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$rootDir = Split-Path -Parent $scriptDir
$logPath = Join-Path $scriptDir "build_aio.log"
try { Start-Transcript -Path $logPath -Force | Out-Null } catch {}

try {
$workDir = Join-Path $scriptDir "_work_aio"
$isoExtract = Join-Path $workDir "iso"
$wimX86Work = Join-Path $workDir "install_x86.wim"
$wimX64Work = Join-Path $workDir "install_x64.wim"
$mountDir = Join-Path $workDir "mount"
$mountBoot = Join-Path $workDir "mount_boot"

Write-Step "1. Подготовка рабочих папок AIO"
if (Test-Path $workDir) { Remove-Item -Path $workDir -Recurse -Force }
New-Item -ItemType Directory -Path $isoExtract, $mountDir, $mountBoot -Force | Out-Null

Write-Step "2. Распаковка базового x86 ISO (совместим с x86 и x64 ПК)"
$m86 = Mount-DiskImage -ImagePath (Resolve-Path $IsoX86).Path -PassThru
try {
    $d86 = "$((($m86 | Get-Volume).DriveLetter)):\"
    robocopy $d86 $isoExtract /E /NFL /NDL /NJH /NJS /NC /NS | Out-Null
}
finally {
    Dismount-DiskImage -ImagePath (Resolve-Path $IsoX86).Path | Out-Null
}
Get-ChildItem -Path $isoExtract -Recurse -Force | ForEach-Object {
    try { $_.Attributes = $_.Attributes -band (-bnot [IO.FileAttributes]::ReadOnly) } catch {}
}

$baseInstallWim = Join-Path $isoExtract "sources\install.wim"
$baseInstallEsd = Join-Path $isoExtract "sources\install.esd"
if (Test-Path $baseInstallWim) {
    Move-Item -Path $baseInstallWim -Destination $wimX86Work -Force
} elseif (Test-Path $baseInstallEsd) {
    Write-Host "В x86 ISO найден install.esd — конвертация в install.wim..."
    dism.exe /Export-Image /SourceImageFile:"$baseInstallEsd" /SourceIndex:$IndexX86 /DestinationImageFile:"$wimX86Work" /Compress:max /CheckIntegrity
    if ($LASTEXITCODE -ne 0) { throw "Ошибка конвертации x86 install.esd -> install.wim" }
    Remove-Item -Path $baseInstallEsd -Force
    $IndexX86 = 1
} else {
    throw "В x86 ISO отсутствует sources\install.wim или install.esd"
}

Write-Step "3. Извлечение образа и UEFI-загрузчика из x64 ISO"
$m64 = Mount-DiskImage -ImagePath (Resolve-Path $IsoX64).Path -PassThru
try {
    $d64 = "$((($m64 | Get-Volume).DriveLetter)):\"
    $src64Wim = Join-Path $d64 "sources\install.wim"
    $src64Esd = Join-Path $d64 "sources\install.esd"
    if (Test-Path $src64Wim) {
        Copy-Item -Path $src64Wim -Destination $wimX64Work -Force
        try { (Get-Item $wimX64Work).Attributes = (Get-Item $wimX64Work).Attributes -band (-bnot [IO.FileAttributes]::ReadOnly) } catch {}
    } elseif (Test-Path $src64Esd) {
        Write-Host "В x64 ISO найден install.esd — конвертация в install.wim..."
        $tmpEsd64 = Join-Path $workDir "install_x64.esd"
        Copy-Item -Path $src64Esd -Destination $tmpEsd64 -Force
        try { (Get-Item $tmpEsd64).Attributes = (Get-Item $tmpEsd64).Attributes -band (-bnot [IO.FileAttributes]::ReadOnly) } catch {}
        dism.exe /Export-Image /SourceImageFile:"$tmpEsd64" /SourceIndex:$IndexX64 /DestinationImageFile:"$wimX64Work" /Compress:max /CheckIntegrity
        if ($LASTEXITCODE -ne 0) { throw "Ошибка конвертации x64 install.esd -> install.wim" }
        Remove-Item -Path $tmpEsd64 -Force
        $IndexX64 = 1
    } else {
        throw "В x64 ISO отсутствует sources\install.wim или install.esd"
    }

    # Copy UEFI x64 boot files & 64-bit boot.wim as boot64.wim for dual-boot BIOS + UEFI ISO
    $src64BootWim = Join-Path $d64 "sources\boot.wim"
    if (Test-Path $src64BootWim) {
        $dstBoot64 = Join-Path $isoExtract "sources\boot64.wim"
        Copy-Item -Path $src64BootWim -Destination $dstBoot64 -Force
        try { (Get-Item $dstBoot64).Attributes = (Get-Item $dstBoot64).Attributes -band (-bnot [IO.FileAttributes]::ReadOnly) } catch {}
        Write-Host "Скопирован 64-битный WinPE: sources\boot64.wim" -ForegroundColor Green
    }
    $src64BootmgrEfi = Join-Path $d64 "bootmgr.efi"
    if (Test-Path $src64BootmgrEfi) {
        Copy-Item -Path $src64BootmgrEfi -Destination (Join-Path $isoExtract "bootmgr.efi") -Force
        try { (Get-Item (Join-Path $isoExtract "bootmgr.efi")).Attributes = (Get-Item (Join-Path $isoExtract "bootmgr.efi")).Attributes -band (-bnot [IO.FileAttributes]::ReadOnly) } catch {}
    }
    $src64EfiDir = Join-Path $d64 "efi"
    if (Test-Path $src64EfiDir) {
        $dstEfiDir = Join-Path $isoExtract "efi"
        robocopy $src64EfiDir $dstEfiDir /E /NFL /NDL /NJH /NJS /NC /NS | Out-Null
        Get-ChildItem -Path $dstEfiDir -Recurse -Force | ForEach-Object {
            try { $_.Attributes = $_.Attributes -band (-bnot [IO.FileAttributes]::ReadOnly) } catch {}
        }
        Write-Host "Скопирована папка efi\ из x64 ISO" -ForegroundColor Green
    }
}
finally {
    Dismount-DiskImage -ImagePath (Resolve-Path $IsoX64).Path | Out-Null
}

# Point UEFI BCD store to sources\boot64.wim so UEFI x64 boots cleanly
$efiBcd = Join-Path $isoExtract "efi\microsoft\boot\bcd"
if ((Test-Path $efiBcd) -and (Test-Path (Join-Path $isoExtract "sources\boot64.wim"))) {
    bcdedit.exe /store "$efiBcd" /set '{default}' device 'ramdisk=[boot]\sources\boot64.wim,{7619dcc8-fafe-11d9-b411-000476eba25f}' | Out-Null
    bcdedit.exe /store "$efiBcd" /set '{default}' osdevice 'ramdisk=[boot]\sources\boot64.wim,{7619dcc8-fafe-11d9-b411-000476eba25f}' | Out-Null
    Write-Host "Обновлён efi\microsoft\boot\bcd -> sources\boot64.wim" -ForegroundColor Green
}

# Обработка x86 и x64 отдельно
Process-WimImage -WimPath $wimX86Work -Index $IndexX86 -ArchLabel "x86" -MountDir $mountDir -ScriptDir $scriptDir -RootDir $rootDir -DoRemoveBloat ([bool]$RemoveBloat)
Process-WimImage -WimPath $wimX64Work -Index $IndexX64 -ArchLabel "x64" -MountDir $mountDir -ScriptDir $scriptDir -RootDir $rootDir -DoRemoveBloat ([bool]$RemoveBloat)

Write-Step "4. Объединение в единый sources\install.wim (Index 1 = x86, Index 2 = x64)"
dism.exe /Export-Image /SourceImageFile:"$wimX86Work" /SourceIndex:$IndexX86 /DestinationImageFile:"$baseInstallWim" /DestinationName:"Windows 7 Legacy Lite x86" /Compress:max /CheckIntegrity
if ($LASTEXITCODE -ne 0) { throw "Ошибка экспорта x86 в AIO WIM" }

dism.exe /Export-Image /SourceImageFile:"$wimX64Work" /SourceIndex:$IndexX64 /DestinationImageFile:"$baseInstallWim" /DestinationName:"Windows 7 Legacy Lite x64" /Compress:max /CheckIntegrity
if ($LASTEXITCODE -ne 0) { throw "Ошибка экспорта x64 в AIO WIM" }

# Удаляем ei.cfg чтобы всегда показывать выбор редакций
$eiCfg = Join-Path $isoExtract "sources\ei.cfg"
if (Test-Path $eiCfg) { Remove-Item $eiCfg -Force }

Write-Step "5. Встраивание OEM-пакета, твиков, Win7 Legacy Store и приложений"
$oemSrc = Join-Path $scriptDir "oem"
$oemDst = Join-Path $isoExtract "sources\`$OEM`$"
if (Test-Path $oemDst) {
    Write-Host "Удаление старой папки sources\`$OEM`$ из исходного ISO..." -ForegroundColor Yellow
    Remove-Item -Path $oemDst -Recurse -Force
}
New-Item -ItemType Directory -Path $oemDst -Force | Out-Null
if (Test-Path $oemSrc) {
    robocopy $oemSrc $oemDst /E /NFL /NDL /NJH /NJS /NC /NS | Out-Null
}
$oemScripts = Join-Path $oemDst "`$`$\Setup\Scripts"
New-Item -ItemType Directory -Path $oemScripts -Force | Out-Null
$distDir = Join-Path $rootDir "dist"
foreach ($f in @("Win7LegacyStore.exe", "Win7LiteLauncher.exe")) {
    $src = Join-Path $distDir $f
    if (Test-Path $src) { Copy-Item $src (Join-Path $oemScripts $f) -Force }
}
$catSrc = Join-Path $rootDir "store\catalog.json"
if (Test-Path $catSrc) { Copy-Item $catSrc (Join-Path $oemScripts "catalog.json") -Force }

$appsSrc = Join-Path $scriptDir "apps"
if (Test-Path $appsSrc) {
    $appsDst = Join-Path $oemDst "`$`$\Setup\Apps"
    New-Item -ItemType Directory -Path $appsDst -Force | Out-Null
    robocopy $appsSrc $appsDst /E /NFL /NDL /NJH /NJS /NC /NS | Out-Null
}

$bootWim = Join-Path $isoExtract "sources\boot.wim"
$drv86 = Join-Path $scriptDir "drivers\x86"
$hasDrv86 = (Test-Path $drv86) -and ((Get-ChildItem $drv86 -Filter "*.inf" -Recurse -ErrorAction SilentlyContinue).Count -gt 0)
if ($hasDrv86 -and (Test-Path $bootWim)) {
    Write-Step "6. Интеграция драйверов x86 в boot.wim (Index 2)"
    dism.exe /Mount-Wim /WimFile:"$bootWim" /Index:2 /MountDir:"$mountBoot"
    try {
        dism.exe /Image:"$mountBoot" /Add-Driver /Driver:"$drv86" /Recurse /ForceUnsigned
        dism.exe /Unmount-Wim /MountDir:"$mountBoot" /Commit
    }
    catch {
        dism.exe /Unmount-Wim /MountDir:"$mountBoot" /Discard | Out-Null
        throw
    }
}

$boot64Wim = Join-Path $isoExtract "sources\boot64.wim"
$drv64 = Join-Path $scriptDir "drivers\x64"
$hasDrv64 = (Test-Path $drv64) -and ((Get-ChildItem $drv64 -Filter "*.inf" -Recurse -ErrorAction SilentlyContinue).Count -gt 0)
if ($hasDrv64 -and (Test-Path $boot64Wim)) {
    Write-Step "6b. Интеграция драйверов x64 в boot64.wim (Index 2)"
    dism.exe /Mount-Wim /WimFile:"$boot64Wim" /Index:2 /MountDir:"$mountBoot"
    try {
        dism.exe /Image:"$mountBoot" /Add-Driver /Driver:"$drv64" /Recurse /ForceUnsigned
        dism.exe /Unmount-Wim /MountDir:"$mountBoot" /Commit
    }
    catch {
        dism.exe /Unmount-Wim /MountDir:"$mountBoot" /Discard | Out-Null
        throw
    }
}

if ($IntegrateWinPELauncher) {
    Write-Warning "Замена winpeshl.ini на Win7LiteLauncher.exe отключена: WinPE 3.1 (Windows 7) не содержит .NET Framework, поэтому запускать .NET-лаунчер в WinPE нельзя (вызывает падение и перезагрузку). Используется штатный setup.exe; Win7LiteLauncher.exe запустится автоматически после установки .NET 4.8."
}

if ($oscdimg) {
    Write-Step "7. Сборка финального загрузочного AIO ISO (BIOS + UEFI)"
    $etfsboot = Join-Path $isoExtract "boot\etfsboot.com"
    $efisys = Join-Path $isoExtract "efi\microsoft\boot\efisys.bin"
    $outFull = [System.IO.Path]::GetFullPath($OutputIso)
    if ((Test-Path $etfsboot) -and (Test-Path $efisys)) {
        Write-Host "Режим загрузки: Dual-Boot BIOS + UEFI x64" -ForegroundColor Green
        & $oscdimg -m -o -u2 -udfver102 -bootdata:"2#p0,e,b$etfsboot#pEF,e,b$efisys" "$isoExtract" "$outFull"
    } else {
        Write-Warning "efisys.bin не найден — сборка только в режиме BIOS."
        & $oscdimg -m -o -u2 -udfver102 -b"$etfsboot" "$isoExtract" "$outFull"
    }
    if ($LASTEXITCODE -ne 0) { throw "Ошибка oscdimg.exe" }
    Write-Host ""
    Write-Host "ГОТОВО! Единый образ x86 + x64 собран: $outFull" -ForegroundColor Green
    Write-Host "  Index 1: Windows 7 Legacy Lite x86" -ForegroundColor Green
    Write-Host "  Index 2: Windows 7 Legacy Lite x64" -ForegroundColor Green
} else {
    Write-Host ""
    Write-Host "Папка AIO готова: $isoExtract (осталось установить Windows ADK и запустить oscdimg)." -ForegroundColor Yellow
}
}
finally {
    try { Stop-Transcript | Out-Null } catch {}
}

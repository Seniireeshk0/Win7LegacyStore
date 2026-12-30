<#
.SYNOPSIS
    Скачивает актуальные утилиты и бэкпорт-программы для встраивания в Windows 7 Lite ISO.

.DESCRIPTION
    Помещает файлы в builder\apps\, откуда Build-Win7Lite.ps1 автоматически копирует их в $OEM$\$$\Setup\Apps\.
    Также выводит ссылки для ручной загрузки UpdatePack7R2 и оффлайн-паков драйверов ASUS Eee PC / X55A.
#>
[CmdletBinding()]
param(
    [ValidateSet("x86", "x64", "both")]
    [string]$Arch = "both",

    [switch]$OpenManualLinks
)

$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$appsDir = Join-Path $scriptDir "apps"
$updatesDir = Join-Path $scriptDir "updates"
$driversX86 = Join-Path $scriptDir "drivers\x86"
$driversX64 = Join-Path $scriptDir "drivers\x64"

New-Item -ItemType Directory -Path $appsDir, $updatesDir, $driversX86, $driversX64 -Force | Out-Null

function Get-GitHubLatestAsset {
    param(
        [string]$Repo,
        [string]$RegexPattern,
        [string]$OutDir,
        [string]$Label
    )
    Write-Host "Проверка релиза $Label ($Repo)..." -ForegroundColor Cyan
    try {
        $headers = @{ "User-Agent" = "Win7LegacyLite-PrereqDownloader/1.0" }
        $release = Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases/latest" -Headers $headers -TimeoutSec 20
        $asset = $release.assets | Where-Object { $_.name -match $RegexPattern } | Select-Object -First 1
        if (-not $asset) {
            Write-Warning "Подходящий файл ($RegexPattern) не найден в $Repo. Страница: $($release.html_url)"
            return
        }
        $dest = Join-Path $OutDir $asset.name
        if (Test-Path $dest) {
            Write-Host "Уже скачан: $($asset.name)" -ForegroundColor Green
            return
        }
        Write-Host "Скачивание $($asset.name) ($([math]::Round($asset.size / 1MB, 1)) МБ)..."
        Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $dest -Headers $headers -UseBasicParsing
        Write-Host "OK: $dest" -ForegroundColor Green
    }
    catch {
        Write-Warning "Не удалось скачать $Label : $($_.Exception.Message)"
    }
}

# Supermium
if ($Arch -eq "x86" -or $Arch -eq "both") {
    Get-GitHubLatestAsset -Repo "win32ss/supermium" -RegexPattern "32.*setup.*\.exe$" -OutDir $appsDir -Label "Supermium x86"
}
if ($Arch -eq "x64" -or $Arch -eq "both") {
    Get-GitHubLatestAsset -Repo "win32ss/supermium" -RegexPattern "64.*setup.*\.exe$" -OutDir $appsDir -Label "Supermium x64"
}

# VxKex-NEXT
Get-GitHubLatestAsset -Repo "YuZhouRen86/VxKex-NEXT" -RegexPattern "\.(exe|msi|zip)$" -OutDir $appsDir -Label "VxKex-NEXT"

# Reit Launcher (Reit Lite)
Get-GitHubLatestAsset -Repo "Seniireeshk0/reit-launcher" -RegexPattern "ReitLite.*\.exe$" -OutDir $appsDir -Label "Reit Lite Launcher"

# 7-Zip
if ($Arch -eq "x86" -or $Arch -eq "both") {
    Get-GitHubLatestAsset -Repo "ip7z/7zip" -RegexPattern "^7z\d+\.exe$" -OutDir $appsDir -Label "7-Zip x86"
}
if ($Arch -eq "x64" -or $Arch -eq "both") {
    Get-GitHubLatestAsset -Repo "ip7z/7zip" -RegexPattern "x64\.exe$" -OutDir $appsDir -Label "7-Zip x64"
}

# Скрипт обновления корневых сертификатов Windows 7
$rootsScript = @"
@echo off
title Update Root Certificates (Win7)
echo Синхронизация корневых сертификатов Microsoft...
certutil -generateSSTFromWU "%TEMP%\roots.sst"
if exist "%TEMP%\roots.sst" (
    certutil -addstore -f root "%TEMP%\roots.sst"
    del /q "%TEMP%\roots.sst"
)
echo Готово!
pause
"@
Set-Content -Path (Join-Path $appsDir "update_roots.cmd") -Value $rootsScript -Encoding Default

Write-Host ""
Write-Host "=== Что нужно докачать вручную ===" -ForegroundColor Yellow
Write-Host "1. Reit Launcher (Reit Lite для Windows 7): https://reitbyree.pages.dev/uk"
Write-Host "   Положите установщик в: $appsDir"
Write-Host "2. Snappy Driver Installer Origin (SDIO): https://www.glenn.delahoy.com/snappy-driver-installer-origin/"
Write-Host "   Распакуйте в: $(Join-Path $appsDir 'SDIO')"
Write-Host "3. UpdatePack7R2 (все обновления Win7 SP1): https://blog.simplix.info/update7/"
Write-Host "   Положите UpdatePack7R2*.exe в: $updatesDir"
Write-Host "4. Драйверы USB 3.0 / AHCI / Wi-Fi для ASUS Eee PC (x86) и ASUS X55A (x64):"
Write-Host "   x86 -> $driversX86"
Write-Host "   x64 -> $driversX64"

if ($OpenManualLinks) {
    Start-Process "https://reitbyree.pages.dev/uk"
    Start-Process "https://www.glenn.delahoy.com/snappy-driver-installer-origin/"
    Start-Process "https://blog.simplix.info/update7/"
}

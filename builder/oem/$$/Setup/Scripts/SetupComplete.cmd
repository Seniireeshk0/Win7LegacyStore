@echo off
chcp 65001 >nul
set "SCRIPTS=%WINDIR%\Setup\Scripts"
set "TWEAKS=%WINDIR%\Setup\Tweaks"
set "APPS=%WINDIR%\Setup\Apps"
set "STORE_DIR=%ProgramFiles%\Win7LegacyLite"

echo [Win7 Lite] Применение базовых твиков реестра...
if exist "%TWEAKS%\tls12.reg" reg import "%TWEAKS%\tls12.reg" >nul 2>&1
if exist "%TWEAKS%\performance_lite.reg" reg import "%TWEAKS%\performance_lite.reg" >nul 2>&1
if exist "%TWEAKS%\ui_tweaks.reg" reg import "%TWEAKS%\ui_tweaks.reg" >nul 2>&1

echo [Win7 Lite] Оптимизация служб и энергосбережения...
sc config WSearch start= disabled >nul 2>&1
sc config SysMain start= disabled >nul 2>&1
sc config DiagTrack start= disabled >nul 2>&1
powercfg -h off >nul 2>&1
powercfg /setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c >nul 2>&1
fsutil behavior set disablelastaccess 1 >nul 2>&1

echo [Win7 Lite] Установка Win7 Legacy Store и Win7LiteLauncher...
if not exist "%STORE_DIR%" mkdir "%STORE_DIR%"
if exist "%SCRIPTS%\Win7LegacyStore.exe" copy /y "%SCRIPTS%\Win7LegacyStore.exe" "%STORE_DIR%\Win7LegacyStore.exe" >nul
if exist "%SCRIPTS%\Win7LiteLauncher.exe" copy /y "%SCRIPTS%\Win7LiteLauncher.exe" "%STORE_DIR%\Win7LiteLauncher.exe" >nul
if exist "%SCRIPTS%\catalog.json" copy /y "%SCRIPTS%\catalog.json" "%STORE_DIR%\catalog.json" >nul
if exist "%APPS%" xcopy /e /i /y "%APPS%" "%STORE_DIR%\Apps" >nul

echo [Win7 Lite] Тихая установка предустановленных приложений (по разрядности ОС)...
set "IS_X64=0"
if defined ProgramFiles(x86) set "IS_X64=1"

if exist "%STORE_DIR%\Apps\ndp48-x86-x64-allos-enu.exe" (
    echo [Win7 Lite] Установка .NET Framework 4.8...
    start /wait "" "%STORE_DIR%\Apps\ndp48-x86-x64-allos-enu.exe" /q /norestart
)

if "%IS_X64%"=="1" (
    echo [Win7 Lite] Установка Supermium x64 и 7-Zip x64...
    for %%F in ("%STORE_DIR%\Apps\*supermium*64*setup*.exe") do start /wait "" "%%~fF" /S
    for %%F in ("%STORE_DIR%\Apps\*7z*x64*.exe") do start /wait "" "%%~fF" /S
) else (
    echo [Win7 Lite] Установка Supermium x86 и 7-Zip x86...
    for %%F in ("%STORE_DIR%\Apps\*supermium*32*setup*.exe") do start /wait "" "%%~fF" /S
    for %%F in ("%STORE_DIR%\Apps\*7z*.exe") do (
        echo "%%~nxF" | findstr /i "x64" >nul
        if errorlevel 1 start /wait "" "%%~fF" /S
    )
)

for %%F in ("%STORE_DIR%\Apps\*ReitLite*.exe") do (
    echo [Win7 Lite] Установка Reit Launcher Lite...
    start /wait "" "%%~fF" /S
)

echo [Win7 Lite] Создание ярлыков на рабочем столе (Public Desktop)...
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$w = New-Object -ComObject WScript.Shell; " ^
  "$d = [Environment]::GetFolderPath('CommonDesktopDirectory'); " ^
  "function MakeLnk($name,$target,$desc){ $s=$w.CreateShortcut((Join-Path $d ($name+'.lnk'))); $s.TargetPath=$target; $s.Description=$desc; $s.Save() }; " ^
  "if(Test-Path '%STORE_DIR%\Win7LegacyStore.exe'){ MakeLnk 'Win7 Legacy Store' '%STORE_DIR%\Win7LegacyStore.exe' 'Магазин бэкпорт-приложений для Windows 7' }; " ^
  "if(Test-Path '%STORE_DIR%\Win7LiteLauncher.exe'){ MakeLnk 'Win7 Lite Tweaker' '%STORE_DIR%\Win7LiteLauncher.exe' 'Установщик и твикер Win7 Lite' }; " ^
  "$sdio = Get-ChildItem '%STORE_DIR%\Apps' -Filter 'SDIO*.exe' -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1; " ^
  "if($sdio){ MakeLnk 'SDIO Драйверы' $sdio.FullName 'Snappy Driver Installer Origin' } else { [IO.File]::WriteAllText((Join-Path $d 'Скачать SDIO (Драйверы).url'), '[InternetShortcut]'+[Environment]::NewLine+'URL=https://www.glenn.delahoy.com/snappy-driver-installer-origin/') }; " ^
  "$reit = Get-ChildItem '%STORE_DIR%\Apps' -Filter '*Reit*.exe' -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1; " ^
  "if($reit){ MakeLnk 'Reit Launcher (Lite)' $reit.FullName 'Reit Launcher Lite' } else { [IO.File]::WriteAllText((Join-Path $d 'Reit Launcher (Reit Lite).url'), '[InternetShortcut]'+[Environment]::NewLine+'URL=https://reitbyree.pages.dev/uk') }; " ^
  "if(Test-Path '%STORE_DIR%\Apps\AntigravityWin7.exe'){ MakeLnk 'Antigravity Win7' '%STORE_DIR%\Apps\AntigravityWin7.exe' 'Antigravity ИИ-агент для Windows 7' }; " ^
  "if(Test-Path '%STORE_DIR%\Apps\CodexWin7.exe'){ MakeLnk 'Codex Win7' '%STORE_DIR%\Apps\CodexWin7.exe' 'Codex терминальный агент для Windows 7' }"

echo [Win7 Lite] Назначение запуска Win7LiteLauncher при первом входе...
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce" /v "Win7LiteLauncher" /t REG_SZ /d "\"%STORE_DIR%\Win7LiteLauncher.exe\"" /f >nul 2>&1

exit /b 0

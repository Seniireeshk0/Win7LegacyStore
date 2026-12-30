# Win7 Legacy Store & Lite Builder

Полный набор для сборки сверхлёгкой **Windows 7 SP1 Lite (x86 / x64)** для старых ПК (например, **ASUS Eee PC** и **ASUS X55A**), а также **Legacy App Store** и лаунчер-твикер в стиле **flblauncher**.

## Что входит в проект

1. **`Win7LegacyStore.exe`** — лёгкий магазин бэкпорт-приложений для Windows 7 (.NET Framework 4.0, работает и на x86, и на x64, автоматически включает TLS 1.2).
   - Подтягивает актуальный каталог [`store/catalog.json`](https://raw.githubusercontent.com/Seniireeshk0/Win7LegacyStore/main/store/catalog.json) прямо с GitHub (с локальным резервом).
   - В каталоге уже собраны:
     - **Blox7** (`Zephkek/Blox7`) — Roblox на Windows 7
     - **Legcord Legacy** (`Legcord/Legacy`) — клиент Discord для Windows 7
     - **Windows 7 Steam Fix** (`Wyltre/Windows7Steam`) — запуск Steam на Windows 7
     - **Reit Launcher (Reit Lite)** (`https://reitbyree.pages.dev/uk`) — лёгкий лаунчер для старых ПК
     - **Supermium** (`win32ss/supermium`) — современный Chromium для Win7
     - **r3dfox** (`Eclipse-Community/r3dfox`) — современный Firefox для Win7
     - **Thorium Legacy** (`Alex313031/thorium-legacy`) — быстрый Chromium для старых CPU (SSE2/SSE3)
     - **Telegram Desktop (Win7 Legacy)** (`telegramdesktop/tdesktop` / `win32ss/Telegram_Old_Win`)
     - **VxKex-NEXT** (`YuZhouRen86/VxKex-NEXT`) — расширение API Windows 7 для программ от Win10/11
     - **VS Code for Windows 7** (`Alex313031/vscode-win7`)
     - **Spotify Rollback (Win7)** (`amd64fox/Rollback-Spotify`)
     - **Snappy Driver Installer Origin (SDIO)** — установщик драйверов из коробки
     - **7-Zip**, **Notepad++**, **Everything Search**, **SumatraPDF**, **VLC**
     - **Antigravity для Windows 7** (`AntigravityWin7.exe`, 40 КБ) — лёгкое ИИ-рабочее место на базе Gemini API
     - **Codex для Windows 7** (`CodexWin7.exe`, 37 КБ) — компактный терминальный агент OpenAI / OpenRouter / Ollama

2. **`AntigravityWin7.exe` и `CodexWin7.exe`** — однофайловые нативные `.NET 4.0 AnyCPU` приложения со встроенным веб-интерфейсом (без Electron/Node.js, работают на x86 и x64 Windows 7 SP1 с TLS 1.2).
   - `AntigravityWin7.exe`: светлая инженерная тема, дерево файлов, редактор, `cmd.exe` раннер и чат Gemini (`gemini-2.5-flash` / `pro` / `2.0-flash`).
   - `CodexWin7.exe`: графитовая терминальная тема, пресеты `OpenAI` / `OpenRouter` / `Ollama` / свой URL, журнал задач, ручной запуск команд и редактор файлов.

3. **`Win7LiteLauncher.exe`** — графический установщик и твикер в стиле **flblauncher**:
   - Два режима: **Живая система (Твикер + Софт)** и **WinPE Установка** (`install.wim` / `install.esd` + DISM + `bcdboot`).
   - Включает твики TLS 1.2, отключение WSearch / Superfetch / ReadyBoot / гибернации / телеметрии / Aero / фиксов Meltdown & Spectre (опционально для Atom/Celeron), перенос `Temp` в корень диска, быструю установку/запуск **Supermium**, **Win7 Legacy Store**, **Reit Lite**, **SDIO** и **VxKex-NEXT**.

3. **`builder/`** — автоматический сборщик ISO Windows 7 SP1 Lite:
   - `Download-Prerequisites.ps1` — скачивает свежие установщики с GitHub и готовит папки для Reit Lite, SDIO, UpdatePack7R2 и драйверов.
   - `Build-Win7Lite.ps1` — монтирует ваш оригинальный ISO Win7 SP1 (x86 для Eee PC или x64 для X55A), интегрирует обновления и драйверы, вырезает лишний балласт, добавляет `$OEM$` пакет и (опционально) встраивает `Win7LiteLauncher.exe` в `boot.wim` (WinPE).
   - `oem/$$/Setup/Scripts/SetupComplete.cmd` — применяет твики, ставит предустановленные программы и создаёт ярлыки на рабочем столе после установки Windows.
   - `oem/$$/Setup/Tweaks/*.reg` — `tls12.reg`, `performance_lite.reg`, `meltdown_spectre_off.reg`, `ui_tweaks.reg`.

---

## Быстрый старт: как собрать ISO

### 1. Скачайте готовые `.exe` или соберите из исходников
Готовые бинарники лежат во вкладке **[Releases](https://github.com/Seniireeshk0/Win7LegacyStore/releases/latest)**:
- `Win7LegacyStore.exe`
- `Win7LiteLauncher.exe`
- `catalog.json`

Поместите их в папку `dist\` (а `catalog.json` — в `store\`).

### 2. Скачайте компоненты и драйверы
Запустите PowerShell:
```powershell
.\builder\Download-Prerequisites.ps1 -Arch both
```
Дополнительно вручную положите:
- **Reit Launcher (Reit Lite)** с https://reitbyree.pages.dev/uk → `builder\apps\`
- **SDIO** с https://www.glenn.delahoy.com/snappy-driver-installer-origin/ → `builder\apps\SDIO\`
- **UpdatePack7R2** (simplix, все обновления Win7 SP1) с https://blog.simplix.info/update7/ → `builder\updates\`
- **Драйверы** (USB 3.0, AHCI, Wi-Fi для Eee PC / X55A) → `builder\drivers\x86\` или `builder\drivers\x64\`

### 3. Соберите облегчённый ISO (от имени администратора)
Для **ASUS Eee PC (x86)** с заменой интерфейса установки на `Win7LiteLauncher`:
```powershell
.\builder\Build-Win7Lite.ps1 -IsoPath "C:\ISO\Win7_SP1_x86.iso" -OutputIso "C:\ISO\Win7_Lite_EeePC_x86.iso" -EditionIndex 1 -IntegrateWinPELauncher
```

Для **ASUS X55A (x64)**:
```powershell
.\builder\Build-Win7Lite.ps1 -IsoPath "C:\ISO\Win7_SP1_x64.iso" -OutputIso "C:\ISO\Win7_Lite_X55A_x64.iso" -EditionIndex 1 -IntegrateWinPELauncher
```

> **Примечание:** для создания финального загрузочного `.iso` нужен `oscdimg.exe` из Windows ADK (`winget install Microsoft.WindowsADK`).

---

## Компиляция из исходников (C# / .NET Framework 4.0)

```powershell
& 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe' /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /utf8output /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /out:dist\Win7LegacyStore.exe store\Win7LegacyStore.cs

& 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe' /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /utf8output /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:dist\Win7LiteLauncher.exe launcher\Win7LiteLauncher.cs
```

---

## Предупреждение о неофициальных портах
Проекты из каталога (Blox7, Legcord Legacy, Windows7Steam, VxKex-NEXT, неофициальные бэкпорты и т. д.) не поддерживаются оригинальными разработчиками. Используйте их на свой страх и риск и скачивайте только с проверенных страниц авторов.

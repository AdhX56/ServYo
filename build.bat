@echo off
setlocal EnableExtensions EnableDelayedExpansion
cd /d "%~dp0"

set "LOG=%~dp0build.log"
set "ERRLOG=%~dp0build_errors.log"
if exist "%LOG%" del "%LOG%"
if exist "%ERRLOG%" del "%ERRLOG%"

call :log "==== ServYo build started ===="
call :log "Folder: %CD%"
call :log "MVVM, .NET 10 / C# 14: FTP + SFTP + SCP server, anonymous login, activity LEDs, settings, themes, copy buttons, firewall button, coloured log"

REM ---------- 1. SDK check ----------
call :log "[1/5] Checking .NET SDK"
where dotnet >nul 2>nul
if errorlevel 1 (
    call :log "ERROR: dotnet not found. Install the .NET 10 SDK: https://dotnet.microsoft.com/download/dotnet/10.0"
    goto :fail
)
set "SDKV="
for /f "delims=" %%v in ('dotnet --version 2^>nul') do set "SDKV=%%v"
if not defined SDKV (
    call :log "ERROR: dotnet is installed but no SDK was found (runtime only). Install the .NET 10 SDK."
    goto :fail
)
for /f "tokens=1 delims=." %%a in ("!SDKV!") do set "MAJ=%%a"
call :log "      SDK version: !SDKV!"
dotnet --info >> "%LOG%" 2>&1
if !MAJ! LSS 10 (
    call :log "ERROR: SDK !SDKV! is too old. .NET 10 SDK or newer is required (project targets net10.0, C# 14)."
    goto :fail
)

REM ---------- 2. project files ----------
call :log "[2/5] Checking project files"
for %%f in (SimpleFtp.csproj Program.cs Views\MainForm.cs Views\Controls.cs Views\WinFormsServices.cs ViewModels\MainViewModel.cs ViewModels\ViewModelBase.cs ViewModels\RelayCommand.cs ViewModels\Models.cs Services\ActivityHub.cs Services\Abstractions.cs Services\ServerFactory.cs Services\NetworkInfo.cs Services\FtpServer.cs Services\SftpServer.cs Services\Sandbox.cs Services\ScpSession.cs Services\AppSettings.cs Services\SettingsStore.cs Services\WindowsFirewall.cs Services\AppSettingsService.cs ViewModels\LogTokenizer.cs ViewModels\LogViewModel.cs ViewModels\ActivityViewModel.cs ViewModels\ServerViewModel.cs ViewModels\FirewallViewModel.cs ViewModels\SettingsViewModel.cs Views\Bindings.cs Views\SettingsForm.cs Views\Theme.cs) do (
    if not exist "%%f" (
        call :log "ERROR: missing file %%f"
        goto :fail
    )
    call :log "      found %%f"
)

REM ---------- 3. clean ----------
call :log "[3/5] Cleaning previous output"
if exist dist rmdir /s /q dist
if exist obj rmdir /s /q obj
if exist bin rmdir /s /q bin

REM ---------- 4. restore ----------
call :log "[4/5] Restoring packages (first run downloads the .NET runtime pack, needs internet)"
dotnet restore SimpleFtp.csproj >> "%LOG%" 2>&1
set "RC=!errorlevel!"
if not "!RC!"=="0" (
    call :log "ERROR: restore failed with exit code !RC!"
    findstr /i /c:"NU1301" /c:"NU1101" /c:"NU1102" /c:"service index" "%LOG%" >nul && call :log "HINT: NuGet could not be reached. Check your internet connection or proxy."
    goto :fail
)
call :log "      restore OK"

REM ---------- 5. publish ----------
call :log "[5/5] Building and publishing (can take a minute)"
dotnet publish SimpleFtp.csproj -c Release -o dist --no-restore -nologo >> "%LOG%" 2>&1
set "RC=!errorlevel!"
if not "!RC!"=="0" (
    call :log "ERROR: publish failed with exit code !RC!"
    goto :fail
)
if not exist "dist\ServYo.exe" (
    call :log "ERROR: build reported success but dist\ServYo.exe is missing"
    goto :fail
)

set "WARN=0"
for /f %%c in ('findstr /i /c:": warning " "%LOG%" ^| find /c /v ""') do set "WARN=%%c"
for %%F in ("dist\ServYo.exe") do set "SIZE=%%~zF"
call :log "      warnings: !WARN!"
call :log "      output:   %~dp0dist\ServYo.exe (!SIZE! bytes)"
call :log "      FTP, SFTP and SCP servers are all compiled into this exe (ports 2121 / 2222 by default; SCP shares the SFTP port)"
call :log "==== BUILD SUCCEEDED ===="
echo.
echo Full log: %LOG%
if /i not "%~1"=="nopause" pause
exit /b 0

:fail
call :log "==== BUILD FAILED ===="
echo.
echo ----- ERRORS -----
powershell -NoProfile -Command "if (Test-Path -LiteralPath '%LOG%') { Select-String -LiteralPath '%LOG%' -Pattern ': error ','Build FAILED' | ForEach-Object { $_.Line.Trim() } | Select-Object -Unique }" > "%ERRLOG%" 2>nul
for %%A in ("%ERRLOG%") do set "ESIZE=%%~zA"
if "!ESIZE!"=="0" (
    echo No compiler errors captured. Last lines of the log:
    powershell -NoProfile -Command "if (Test-Path -LiteralPath '%LOG%') { Get-Content -LiteralPath '%LOG%' -Tail 30 }"
) else (
    type "%ERRLOG%"
)
echo.
echo Full log:    %LOG%
echo Errors only: %ERRLOG%
if /i not "%~1"=="nopause" pause
exit /b 1

:log
set "MSG=%~1"
echo [%time:~0,8%] !MSG!
>>"%LOG%" echo [%time:~0,8%] !MSG!
exit /b 0

@echo off
cd /d "%~dp0"
set "SDK=%~dp0dotnet"
if not exist "%SDK%\dotnet.exe" set "SDK=%~dp0..\dotnet"
if not exist "%SDK%\dotnet.exe" set "SDK=%USERPROFILE%\Desktop\dotnet"
set "DOTNET_ROOT=%SDK%"
set "DOTNET_CLI_HOME=%SDK%\home"
set "NUGET_PACKAGES=%~dp0packages"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
if not exist "%SDK%\dotnet.exe" (echo dotnet klasoru bulunamadi, once kur.bat calistir. & pause & exit /b 1)
echo Derleniyor... ilk sefer birkac dakika surebilir.
"%SDK%\dotnet.exe" publish MyEngine.csproj -c Release -o . --nologo > derleme.txt 2>&1
if errorlevel 1 (type derleme.txt & echo. & echo HATA: derleme.txt dosyasini Claude'a gonder. & pause & exit /b 1)
start "" game.exe -rulet

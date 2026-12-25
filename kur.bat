@echo off
cd /d "%~dp0"
echo .NET indiriliyor, internet gerekiyor. Birkac dakika surebilir...
powershell -NoProfile -ExecutionPolicy Bypass -Command "[Net.ServicePointManager]::SecurityProtocol='Tls12'; Invoke-WebRequest https://dot.net/v1/dotnet-install.ps1 -OutFile $env:TEMP\dotnet-install.ps1; & $env:TEMP\dotnet-install.ps1 -Channel 10.0 -InstallDir (Join-Path (Get-Location) 'dotnet')"
if exist "dotnet\dotnet.exe" (echo. & echo Tamam. Simdi rulet.bat calistir.) else (echo. & echo Kurulamadi, ekran goruntusunu Claude'a gonder.)
pause

@echo off
cd /d "%~dp0"
if not exist game.exe (echo game.exe yok. Once rulet.bat calistir. & pause & exit /b 1)
start "" game.exe -rulet

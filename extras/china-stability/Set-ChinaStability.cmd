@echo off
setlocal
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Set-ChinaStability.ps1" %*
set "status=%errorlevel%"
if "%~1"=="" pause
exit /b %status%

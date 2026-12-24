@echo off
setlocal
pwsh -NoLogo -NoProfile -File "%~dp0Open-Actual8080-WholeCpuSdk.ps1" %*
exit /b %ERRORLEVEL%

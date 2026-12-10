@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Open-Actual8080-Candidate.ps1" %*
exit /b %ERRORLEVEL%

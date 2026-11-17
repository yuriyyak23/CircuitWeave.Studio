@echo off
rem Double-click from Explorer or execute from cmd.exe. No PowerShell script policy change.
call "%~dp0eng\run-winui.cmd" %*
exit /b %ERRORLEVEL%

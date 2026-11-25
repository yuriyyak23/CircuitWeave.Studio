@echo off
setlocal
for %%I in ("%~dp0..\..") do set "CW_SAMPLE_REPO_ROOT=%%~fI"
set "CW_SAMPLE_PUBLICATION=%~dp0studio.project.json"
set "CW_SAMPLE_PROFILE=%~dp0external-tools.local.json"
call "%CW_SAMPLE_REPO_ROOT%\Run-CircuitWeave-Studio.cmd" --project "%CW_SAMPLE_PUBLICATION%" --external-tools-profile "%CW_SAMPLE_PROFILE%"
exit /b %ERRORLEVEL%

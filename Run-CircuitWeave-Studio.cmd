@echo off
setlocal
rem Forward UIv2 arguments unchanged; quote absolute paths containing spaces.
pushd "%~dp0" || exit /b 1
set "CW_DOTNET=dotnet"
%CW_DOTNET% --version >nul 2>&1
if errorlevel 1 if exist "%ProgramFiles%\dotnet\dotnet.exe" set "CW_DOTNET=%ProgramFiles%\dotnet\dotnet.exe"
"%CW_DOTNET%" --version >nul 2>&1
if errorlevel 1 (
    >&2 echo .NET SDK not found. Check dotnet --list-sdks and global.json.
    popd
    exit /b 9009
)
"%CW_DOTNET%" run --no-restore --project "src\CircuitWeave.Studio.UIv2\CircuitWeave.Studio.UIv2.csproj" --configuration Debug --runtime win-x64 -p:Platform=x64 -- %*
set "EXIT_CODE=%ERRORLEVEL%"
popd
exit /b %EXIT_CODE%

@echo off
setlocal EnableExtensions DisableDelayedExpansion
rem Keep the standard SDK discoverable even when the inherited PATH is very long.
if exist "%ProgramFiles%\dotnet\dotnet.exe" set "PATH=%ProgramFiles%\dotnet;%PATH%"
rem Captured working-tree bytes; Git HEAD is base context, not a clean-tree claim.
rem Usage: Run-HybridCpu-Working-MultiplyWord.cmd [CircuitWeave] [HybridCPU ISE] [Workspace] [--publish-only]
set "STUDIO_ROOT=%~dp0"
if "%~1"=="" (for %%I in ("%STUDIO_ROOT%..\CircuitWeave-main") do set "CW_ROOT=%%~fI") else (for %%I in ("%~1") do set "CW_ROOT=%%~fI")
if "%~2"=="" (for %%I in ("%STUDIO_ROOT%..\HybridCPU ISE") do set "ISE_ROOT=%%~fI") else (for %%I in ("%~2") do set "ISE_ROOT=%%~fI")
if "%~3"=="" (set "WORKSPACE=%TEMP%\CircuitWeaveStudio\HybridCpuWorkingMultiplyWord") else (for %%I in ("%~3") do set "WORKSPACE=%%~fI")
if not "%~4"=="" if /i not "%~4"=="--publish-only" (
  >&2 echo [FAIL] Unknown fourth argument.
  exit /b 2
)
if not exist "%CW_ROOT%\src\CircuitWeave.Cli\CircuitWeave.Cli.csproj" (
  >&2 echo [FAIL] CircuitWeave CLI not found: "%CW_ROOT%".
  exit /b 2
)
if not exist "%ISE_ROOT%\HybridCPU_ISE\HybridCPU_ISE.csproj" (
  >&2 echo [FAIL] HybridCPU ISE project not found: "%ISE_ROOT%".
  exit /b 2
)
if not exist "%WORKSPACE%" mkdir "%WORKSPACE%"
if errorlevel 1 exit /b 4
pushd "%CW_ROOT%"
if errorlevel 1 exit /b 2
dotnet run --project "src\CircuitWeave.Cli\CircuitWeave.Cli.csproj" -- studio publish-working-multiplyword --working-source "%ISE_ROOT%\HybridCPU_ISE\CloseToHSL\Core\Execution\Scalar\ALU\ScalarAluOps.cs" --git-root "%ISE_ROOT%" --manifest "%CW_ROOT%\samples\HybridCPU\bindings.multiplyword.v0.2.json" --output "%WORKSPACE%" --source-inventory "%STUDIO_ROOT%eng\hybridcpu-debug-source-coverage-index-v4.json" --inventory-report "%STUDIO_ROOT%eng\hybridcpu-debug-member-dependencies-v3.json" --source-capture "%STUDIO_ROOT%eng\hybridcpu-debug-source-bytes-v3.json" --project-graph "%STUDIO_ROOT%eng\hybridcpu-debug-project-graph-v3.json" --dependency-index "%STUDIO_ROOT%eng\hybridcpu-debug-dependency-index-v2.json" --msbuild-imports "%STUDIO_ROOT%eng\hybridcpu-debug-msbuild-import-graph-v1.json"
set "PRODUCER_EXIT=%ERRORLEVEL%"
popd
if not "%PRODUCER_EXIT%"=="0" (
  >&2 echo [FAIL] Publication refused; existing snapshot was not opened.
  exit /b %PRODUCER_EXIT%
)
if not exist "%WORKSPACE%\studio.project.json" (
  >&2 echo [FAIL] No published project manifest.
  exit /b 5
)
if /i "%~4"=="--publish-only" exit /b 0
echo [INFO] Opening captured working-source MultiplyWord candidate. RTL and independent verification are NOT RUN.
call "%STUDIO_ROOT%Run-CircuitWeave-Studio.cmd" "%WORKSPACE%\studio.project.json"
exit /b %ERRORLEVEL%

@echo off
setlocal EnableExtensions DisableDelayedExpansion
rem Keep the standard SDK discoverable even when the inherited PATH is very long.
if exist "%ProgramFiles%\dotnet\dotnet.exe" set "PATH=%ProgramFiles%\dotnet;%PATH%"
rem Captured working-tree bytes; Git HEAD is base context, not a clean-tree claim.
rem Usage: Run-HybridCpu-Working-WordDispatch.cmd [CircuitWeave] [HybridCPU ISE] [Workspace] [--publish-only] [--include-immediate or --include-logic or --include-address or --include-narrow or --include-extensions or --include-shifts or --include-direct or --word-only] [candidate-run-directory]
set "STUDIO_ROOT=%~dp0"
if "%~1"=="" (for %%I in ("%STUDIO_ROOT%..\CircuitWeave-main") do set "CW_ROOT=%%~fI") else (for %%I in ("%~1") do set "CW_ROOT=%%~fI")
if "%~2"=="" (for %%I in ("%STUDIO_ROOT%..\HybridCPU ISE") do set "ISE_ROOT=%%~fI") else (for %%I in ("%~2") do set "ISE_ROOT=%%~fI")
if "%~3"=="" (set "WORKSPACE=%TEMP%\CircuitWeaveStudio\HybridCpuWorkingWordDispatch") else (for %%I in ("%~3") do set "WORKSPACE=%%~fI")
if not "%~4"=="" if /i not "%~4"=="--publish-only" (
  >&2 echo [FAIL] Unknown fourth argument.
  exit /b 2
)
set "DIRECT_OPTION="
if /i "%~5"=="--include-immediate" set "DIRECT_OPTION=--include-direct true --include-shifts true --include-extensions true --include-narrow true --include-address true --include-logic true --include-immediate true"
if /i "%~5"=="--include-logic" set "DIRECT_OPTION=--include-direct true --include-shifts true --include-extensions true --include-narrow true --include-address true --include-logic true"
if /i "%~5"=="--include-address" set "DIRECT_OPTION=--include-direct true --include-shifts true --include-extensions true --include-narrow true --include-address true"
if /i "%~5"=="--include-narrow" set "DIRECT_OPTION=--include-direct true --include-shifts true --include-extensions true --include-narrow true"
if /i "%~5"=="--include-extensions" set "DIRECT_OPTION=--include-direct true --include-shifts true --include-extensions true"
if /i "%~5"=="--include-direct" set "DIRECT_OPTION=--include-direct true"
if /i "%~5"=="--include-shifts" set "DIRECT_OPTION=--include-direct true --include-shifts true"
if not "%~5"=="" if /i not "%~5"=="--include-immediate" if /i not "%~5"=="--include-logic" if /i not "%~5"=="--include-address" if /i not "%~5"=="--include-narrow" if /i not "%~5"=="--include-extensions" if /i not "%~5"=="--include-direct" if /i not "%~5"=="--include-shifts" if /i not "%~5"=="--word-only" (
  >&2 echo [FAIL] Unknown fifth argument.
  exit /b 2
)
if not "%~7"=="" (
  >&2 echo [FAIL] Too many arguments.
  exit /b 2
)
set "RUN_OPTION="
if not "%~6"=="" set "RUN_OPTION=--candidate-run "%~f6""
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
dotnet run --project "src\CircuitWeave.Cli\CircuitWeave.Cli.csproj" -- studio publish-working-word-dispatch --working-source "%ISE_ROOT%\HybridCPU_ISE\CloseToHSL\Core\Execution\Scalar\ALU\ScalarAluOps.cs" --enum-source "%ISE_ROOT%\HybridCPU_ISE\NonRTL\Arch\Generated\GeneratedIsaOpcodeValues.g.cs" --git-root "%ISE_ROOT%" --manifest "%CW_ROOT%\samples\HybridCPU\bindings.v0.2.json" --output "%WORKSPACE%" --source-inventory "%STUDIO_ROOT%eng\hybridcpu-debug-source-coverage-index-v25.json" --inventory-report "%STUDIO_ROOT%eng\hybridcpu-debug-member-dependencies-v3.json" --source-capture "%STUDIO_ROOT%eng\hybridcpu-debug-source-bytes-v3.json" --project-graph "%STUDIO_ROOT%eng\hybridcpu-debug-project-graph-v3.json" --dependency-index "%STUDIO_ROOT%eng\hybridcpu-debug-dependency-index-v2.json" --msbuild-imports "%STUDIO_ROOT%eng\hybridcpu-debug-msbuild-import-graph-v1.json" %DIRECT_OPTION% %RUN_OPTION%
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
echo [INFO] Opening captured partial word-dispatch candidate. RTL and independent verification are NOT RUN.
call "%STUDIO_ROOT%Run-CircuitWeave-Studio.cmd" "%WORKSPACE%\studio.project.json"
exit /b %ERRORLEVEL%

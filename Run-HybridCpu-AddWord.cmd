@echo off
setlocal EnableExtensions DisableDelayedExpansion
rem Explicit local Golden source -> existing CircuitWeave CLI -> immutable Studio project -> WinUI.
rem No download, no automatic source search, no assembly execution, no EDA/simulation.
rem Defaults to sibling CircuitWeave and HybridCPU-v2 Git checkouts; override with arguments.
rem Usage: Run-HybridCpu-AddWord.cmd [CircuitWeaveCheckout] [HybridCPU-v2Checkout] [Workspace]

set "STUDIO_ROOT=%~dp0"
if "%~1"=="" (
  for %%I in ("%STUDIO_ROOT%..\CircuitWeave") do set "CW_ROOT=%%~fI"
) else (
  for %%I in ("%~1") do set "CW_ROOT=%%~fI"
)
if "%~2"=="" (
  for %%I in ("%STUDIO_ROOT%..\HybridCPU-v2") do set "GOLDEN_ROOT=%%~fI"
) else (
  for %%I in ("%~2") do set "GOLDEN_ROOT=%%~fI"
)
if "%~3"=="" (
  if "%LOCALAPPDATA%"=="" (
    set "WORKSPACE=%TEMP%\CircuitWeaveStudio\HybridCpuAddWord"
  ) else (
    set "WORKSPACE=%LOCALAPPDATA%\CircuitWeaveStudio\HybridCpuAddWord"
  )
) else (
  for %%I in ("%~3") do set "WORKSPACE=%%~fI"
)

if not exist "%CW_ROOT%\src\CircuitWeave.Cli\CircuitWeave.Cli.csproj" (
  >&2 echo [FAIL] CircuitWeave CLI not found at "%CW_ROOT%".
  >&2 echo        Pass the explicit CircuitWeave checkout as argument 1.
  exit /b 2
)
if not exist "%CW_ROOT%\samples\HybridCPU\bindings.v0.2.json" (
  >&2 echo [FAIL] CircuitWeave proposed Golden AddWord manifest is absent.
  exit /b 2
)
if not exist "%GOLDEN_ROOT%" (
  >&2 echo [FAIL] Golden HybridCPU-v2 Git checkout not found at "%GOLDEN_ROOT%".
  >&2 echo        Pass the explicit HybridCPU-v2 checkout as argument 2.
  exit /b 2
)
where dotnet >nul 2>&1
if errorlevel 1 (
  >&2 echo [FAIL] .NET 11 SDK is required.
  exit /b 9009
)
where git >nul 2>&1
if errorlevel 1 (
  >&2 echo [FAIL] Git is required to read the exact pinned Golden blob offline.
  exit /b 9009
)

rem Read the exact immutable Golden AST source from the explicitly selected local repo.
rem The producer independently verifies its original Git blob and SHA-256; it fails closed.
set "PINNED_REV=6946ccab9d888f7dae0a4d8e18480f436138acd9"
set "PINNED_SOURCE=HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs"
git -C "%GOLDEN_ROOT%" cat-file -e "%PINNED_REV%:%PINNED_SOURCE%" >nul 2>&1
if errorlevel 1 (
  >&2 echo [FAIL] Pinned Golden Git blob is missing. Fetch the exact commit locally.
  >&2 echo        No synthetic demo or newer unpinned source will be substituted.
  exit /b 3
)

if not exist "%WORKSPACE%" mkdir "%WORKSPACE%"
if errorlevel 1 (
  >&2 echo [FAIL] Cannot create the explicit Studio output workspace.
  exit /b 4
)
set "PINNED_TEMP=%TEMP%\cwstudio-golden-%RANDOM%-%RANDOM%.cs"
git -C "%GOLDEN_ROOT%" show "%PINNED_REV%:%PINNED_SOURCE%" > "%PINNED_TEMP%"
if errorlevel 1 goto :source_failed
for %%I in ("%PINNED_TEMP%") do if %%~zI EQU 0 goto :source_failed

echo [INFO] Compiling the pinned Golden AddWord source subset into candidate HWIR.
echo [INFO] Publishing source-derived read-only Studio artifacts into "%WORKSPACE%".
rem SDK selection follows the process working directory. Use the producer checkout's
rem global.json rather than silently using the Studio checkout SDK.
pushd "%CW_ROOT%"
if errorlevel 1 goto :source_failed
dotnet run --project "src\CircuitWeave.Cli\CircuitWeave.Cli.csproj" --configuration Release -- studio publish-addword --golden-source "%PINNED_TEMP%" --manifest "%CW_ROOT%\samples\HybridCPU\bindings.v0.2.json" --output "%WORKSPACE%"
set "PRODUCER_EXIT=%ERRORLEVEL%"
popd
del /q "%PINNED_TEMP%" >nul 2>&1
if not "%PRODUCER_EXIT%"=="0" (
  >&2 echo [FAIL] Producer refused. Studio will not open an old or mock snapshot.
  exit /b %PRODUCER_EXIT%
)
if not exist "%WORKSPACE%\studio.project.json" (
  >&2 echo [FAIL] Producer reported success without a real Studio manifest.
  exit /b 5
)
echo [INFO] Opening actual published AddWord HWIR; RTL/verification remain NOT RUN.
call "%STUDIO_ROOT%Run-CircuitWeave-Studio.cmd" "%WORKSPACE%\studio.project.json"
exit /b %ERRORLEVEL%

:source_failed
del /q "%PINNED_TEMP%" >nul 2>&1
>&2 echo [FAIL] Unable to read exact Golden source from the pinned commit.
exit /b 3

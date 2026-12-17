@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0.." || (echo Cannot open the application folder. & pause & exit /b 1)
set "report=%TEMP%\Deno-Startup-%RANDOM%-%RANDOM%.txt"
set "version=0"
> "%report%" echo Deno startup check - Windows x64 / .NET Framework 4.8
if errorlevel 1 (echo Cannot write the report. & popd & pause & exit /b 1)
(
  ver
  echo Architecture: %PROCESSOR_ARCHITECTURE% %PROCESSOR_ARCHITEW6432%
  echo.
  echo .NET Framework release: 528040 or later required
  reg query "HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" /v Release /reg:64
  for /f "tokens=3" %%R in ('reg query "HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" /v Release /reg:64 2^>nul ^| findstr /i "REG_DWORD"') do set /a "version=%%R" >nul
  echo.
  echo Package files - expected in one folder
  for %%F in (DenoBattery.exe DenoBattery.exe.config SkiaSharp.dll libSkiaSharp.dll System.Memory.dll System.Buffers.dll System.Numerics.Vectors.dll System.Runtime.CompilerServices.Unsafe.dll) do (
    if exist "%%F" (echo %%F  %%~zF bytes) else echo MISSING: %%F
  )
  echo.
  echo Running instances
  tasklist /fi "IMAGENAME eq DenoBattery.exe" /fo list
  echo.
  echo Recent Windows application errors mentioning DenoBattery
  wevtutil qe Application /q:"*[System[EventID=1000 and TimeCreated[timediff(@SystemTime) <= 86400000]] and EventData[Data='DenoBattery.exe']]" /rd:true /c:3 /f:text
) >> "%report%" 2>&1
if %version% EQU 0 (echo .NET Framework release not detected.>> "%report%") else if %version% LSS 528040 (echo .NET Framework 4.8 required.>> "%report%") else echo .NET Framework version OK.>> "%report%"
popd
start "" notepad.exe "%report%"

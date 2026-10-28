@echo off
echo ========================================================
echo   Running Project Chimera Full Test Suite (dotnet test)
echo ========================================================

set "PATH=C:\Users\para-\chimera_tools\dotnet;%PATH%"
cd /d "%~dp0"

echo Executing dotnet test Chimera.sln...
dotnet test Chimera.sln
echo.
echo ========================================================
if %ERRORLEVEL% EQU 0 (
    echo [SUCCESS] All unit, concurrency, and architecture tests passed!
) else (
    echo [FAIL] Test failures detected! Review test output above.
)
echo ========================================================
pause

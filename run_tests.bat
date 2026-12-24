@echo off
setlocal
echo ========================================================
echo   Running Project Chimera Full Test Suite (dotnet test)
echo ========================================================

set "PATH=C:\Users\para-\chimera_tools\dotnet;%PATH%"
cd /d "%~dp0"
if %ERRORLEVEL% NEQ 0 exit /b %ERRORLEVEL%

echo Building full solution (Core + Presentation + Tests)...
dotnet build Chimera.sln
if %ERRORLEVEL% NEQ 0 (
    echo [FAIL] Solution build failed! Check compiler errors above.
    pause
    exit /b %ERRORLEVEL%
)

echo Executing dotnet test Chimera.sln...
dotnet test Chimera.sln --no-build %*
set "TEST_EXIT=%ERRORLEVEL%"
echo.
echo ========================================================
if %TEST_EXIT% EQU 0 (
    echo [SUCCESS] All unit, concurrency, and architecture tests passed!
) else (
    echo [FAIL] Test failures detected! Review test output above.
)
echo ========================================================
pause
exit /b %TEST_EXIT%

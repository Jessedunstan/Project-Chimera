@echo off
title Register Project Chimera Web Protocol Handler
echo ========================================================
echo   REGISTERING CHIMERA:// PROTOCOL HANDLER FOR BROWSER
echo ========================================================
echo.

powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$h = '%~dp0scripts\chimera_protocol_handler.bat'; " ^
  "New-Item -Path 'HKCU:\Software\Classes\chimera' -Force | Out-Null; " ^
  "Set-ItemProperty -Path 'HKCU:\Software\Classes\chimera' -Name '(Default)' -Value 'URL:Project Chimera Protocol'; " ^
  "Set-ItemProperty -Path 'HKCU:\Software\Classes\chimera' -Name 'URL Protocol' -Value ''; " ^
  "New-Item -Path 'HKCU:\Software\Classes\chimera\shell\open\command' -Force | Out-Null; " ^
  "Set-ItemProperty -Path 'HKCU:\Software\Classes\chimera\shell\open\command' -Name '(Default)' -Value ('\"' + $h + '\" \"%1\"'); " ^
  "Write-Host '[SUCCESS] chimera:// protocol registered in HKCU registry!' -ForegroundColor Green"

echo.
echo You can now click 'Click to Drop into Scenario' buttons directly
echo inside the Design Lab Web Dashboard in Chrome/Edge!
echo.
pause

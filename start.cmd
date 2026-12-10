@echo off
setlocal
title Clash Mode Switch

set "SCRIPT=%~dp0clash_switch.ps1"
if not exist "%SCRIPT%" goto NOFILE

rem Check admin rights
net session >nul 2>&1
if %errorLevel% neq 0 (
  echo.
  echo  ================================================================
  echo   Administrator rights NOT detected.
  echo.
  echo   Timezone and network adapter changes will be SKIPPED.
  echo   To enable them, right-click this file and choose
  echo   "Run as administrator".
  echo  ================================================================
  echo.
  ping -n 4 127.0.0.1 >nul 2>&1
)

:MENU
cls
call :RUN -Status
call :MENU_TEXT
echo.
set "CHOICE="
set /p "CHOICE=  Select number: "

if "%CHOICE%"=="1" goto PROXY
if "%CHOICE%"=="2" goto LOCAL
if "%CHOICE%"=="3" goto MENU
if "%CHOICE%"=="4" goto PROXY_HTTP
if "%CHOICE%"=="0" goto END
goto MENU

:MENU_TEXT
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0menu_text.ps1" -Mode menu
exit /b 0

:PROXY
cls
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0menu_text.ps1" -Mode proxy
echo  ================================================================
echo.
call :RUN -Mode proxy
echo.
echo  ================================================================
pause
goto MENU

:PROXY_HTTP
cls
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0menu_text.ps1" -Mode proxyhttp
echo  ================================================================
echo.
call :RUN -Mode proxy -LangHttpOnly
echo.
echo  ================================================================
pause
goto MENU

:LOCAL
cls
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0menu_text.ps1" -Mode local
echo  ================================================================
echo.
call :RUN -Mode local
echo.
echo  ================================================================
pause
goto MENU

:RUN
powershell -NoProfile -ExecutionPolicy Bypass -Command "[Console]::OutputEncoding=[Text.Encoding]::UTF8; & '%SCRIPT%' %*"
exit /b 0

:NOFILE
echo.
echo  [ERROR] clash_switch.ps1 not found in the same folder.
echo.
echo  Expected: %SCRIPT%
echo.
pause
exit /b 1

:END
endlocal
exit /b 0

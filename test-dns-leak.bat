@echo off
chcp 65001 >nul
title DNS Leak Test
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0test-dns-leak.ps1" %*
echo.
pause

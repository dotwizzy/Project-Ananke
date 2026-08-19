@echo off
:: Double-click to install Project Ananke. One UAC prompt, once.
:: Elevation is needed for the scheduled task: without high privileges the HP
:: BIOS WMI interface is invisible and the app can read nothing.
net session >nul 2>&1
if %errorlevel% neq 0 (
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
title Project Ananke - install
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1"

@echo off
rem Ananke Linux: opens the Nahimic measurement as administrator (UAC prompt).
powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process powershell -Verb RunAs -ArgumentList '-NoProfile -ExecutionPolicy Bypass -NoExit -File \"%~dp0nahimic-measure.ps1\"'"

@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\setup.ps1" -Mode uninstall %*

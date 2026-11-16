@echo off
rem Story Editor JSON panel - standalone window launcher (same as start-panel-app.vbs).
rem Use this if double-clicking the .vbs is blocked. The launcher itself runs hidden.
cd /d "%~dp0"
start "" /b powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0start-panel-app.ps1"

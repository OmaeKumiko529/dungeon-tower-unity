@echo off
rem 启动 JSON 面板的本地服务：Ctrl+S 才能直接写回项目里的 JSON 文件
cd /d "%~dp0"
node server.js --open
if errorlevel 1 pause

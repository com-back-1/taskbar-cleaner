@echo off
chcp 65001 >nul
title 任务栏一键清场 - 一键编译与创建桌面快捷方式
echo ========================================================
echo   ⚡ 任务栏一键清场 (Taskbar Cleaner) 安装向导
echo ========================================================
echo.

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
if %ERRORLEVEL% NEQ 0 (
    echo.
    echo [错误] 编译或创建快捷方式失败，请检查系统 .NET Framework 4.x 环境。
    pause
    exit /b 1
)

echo.
echo [成功] 已完成编译并在桌面生成「一键清理任务栏」快捷方式！
echo 正在为您启动悬浮面板...
start "" "%~dp0TaskbarCleaner.exe"
timeout /t 2 >nul

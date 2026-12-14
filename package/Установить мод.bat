@echo off
chcp 65001 >nul
title Yandex Music Mod - install
cd /d "%~dp0"
"%~dp0YandexMusicMod.exe" install --source "%~dp0"
echo.
pause

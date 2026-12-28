@echo off
chcp 65001 >nul
title DuoArsenal Dev
py -3 -I -X utf8 "%~dp0dev.py"
if errorlevel 1 pause

@echo off
rem Dwuklik = start na komputerze. Z telefonem: start.cmd -Telefon
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0start.ps1" %*
if errorlevel 1 pause

@echo off
rem Spustí aplikaci Vystřihovánky přes PowerShell (viz Vystrihovanky.ps1).
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0Vystrihovanky.ps1" %*

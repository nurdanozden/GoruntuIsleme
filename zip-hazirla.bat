@echo off
rem Odev teslimi: Debug derler, DLL'leri kontrol eder, kaynak kod + exe'yi zipler.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0zip-hazirla.ps1"
if errorlevel 1 echo. & echo HATA olustu.
pause

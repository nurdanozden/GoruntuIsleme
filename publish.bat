@echo off
rem USB'ye kopyalanacak, kurulum gerektirmeyen tek dosyalik exe uretir.
rem Cikti: publish\GoruntuIsleme.exe
dotnet publish "%~dp0GoruntuIsleme.csproj" -c Release -o "%~dp0publish"
if errorlevel 1 (
    echo.
    echo Yayinlama BASARISIZ.
    pause
    exit /b 1
)
echo.
echo Tamamlandi: %~dp0publish\GoruntuIsleme.exe
pause

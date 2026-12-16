@echo off
rem Spantwerk bouwen: testen, Spantwerk.exe maken en de installer (Spantwerk_Setup_4.2.0.exe).
rem Nodig: .NET 8 SDK.
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 goto geen_dotnet
dotnet --list-sdks | findstr /b "8. 9. 10." >nul
if errorlevel 1 goto geen_dotnet

echo === 1/3 Testen (rekenkern tegen de uitkomsten van de Python-versie) ===
dotnet test tests\VakwerkFBD.Core.Tests\VakwerkFBD.Core.Tests.csproj -c Release || goto fout
echo.
echo === 2/3 Programma maken (een bestand, .NET zit erin) ===
dotnet publish src\VakwerkFBD.App\VakwerkFBD.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish\Spantwerk_4.2.0 || goto fout
copy /y installer\README.txt publish\Spantwerk_4.2.0\README.txt >nul
echo.
echo === 3/3 Installer maken ===
rem De installer zit in Spantwerk.exe zelf: een kopie met "Setup" in de naam opent het installatievenster.
copy /y publish\Spantwerk_4.2.0\Spantwerk.exe publish\Spantwerk_Setup_4.2.0.exe >nul || goto fout
echo.
echo Klaar:  publish\Spantwerk_Setup_4.2.0.exe  (installer)  en  publish\Spantwerk_4.2.0\Spantwerk.exe  (los programma)
start "" "%~dp0publish"
pause
exit /b 0
:geen_dotnet
echo De .NET 8 SDK (de C#-compiler) is nog niet geinstalleerd.
echo.
where winget >nul 2>nul
if errorlevel 1 goto handmatig
choice /m "Nu automatisch installeren met winget"
if errorlevel 2 goto handmatig
winget install --id Microsoft.DotNet.SDK.8 -e --accept-package-agreements --accept-source-agreements
echo.
echo Installatie klaar. Sluit dit venster en dubbelklik bouwen.bat opnieuw.
pause
exit /b 0

:handmatig
echo Download en installeer: https://dotnet.microsoft.com/download/dotnet/8.0
echo Kies onder "SDK 8.0" de Windows-installer x64. Daarna bouwen.bat opnieuw starten.
start "" "https://dotnet.microsoft.com/download/dotnet/8.0"
pause
exit /b 1

:fout
echo.
echo Er ging iets mis. Kopieer de foutmelding hierboven en stuur hem door.
pause
exit /b 1

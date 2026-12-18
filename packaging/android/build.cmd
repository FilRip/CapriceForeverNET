@echo off
rem Builds the Android version: dist\CapriceForever-<version>-android.apk (arm64 and x64 phones in one file),
rem signed with the key packaging\android\capriceforever.keystore (made at the first build).
rem   packaging\android\build.cmd              .apk (to install directly, to put on a web site...)
rem   packaging\android\build.cmd aab          .apk and .aab (Google Play)
rem Prerequisites: .NET 11 SDK (or newer: CoreCLR, the emulation at full speed) and the android workload (Visual Studio: ".NET Multi-platform App UI development",
rem or: dotnet workload install android). The password of the key: variable CAPRICE_KEYSTORE_PASS, or asked.
setlocal enabledelayedexpansion
set ROOT=%~dp0..\..
for %%i in ("%ROOT%") do set ROOT=%%~fi
set AVALONIA_TELEMETRY_OPTOUT=1
set DOTNET_CLI_TELEMETRY_OPTOUT=1
set PROJECT=%ROOT%\src\CapriceForever.Android\CapriceForever.Android.csproj
set KEYSTORE=%ROOT%\packaging\android\capriceforever.keystore
set ALIAS=capriceforever
set OUT=%ROOT%\dist\publish\android

rem the android workload is needed
dotnet workload list | findstr /b /i "android maui" >nul
if errorlevel 1 (
    echo La charge de travail android de .NET n'est pas installee. Dans une invite de commandes administrateur :
    echo     dotnet workload install android
    echo ou, dans Visual Studio Installer : "Developpement .NET Multi-platform App UI".
    exit /b 1
)

rem version: that of the application (ApplicationDisplayVersion); the version code of Android (which must grow
rem from one publication to the next) is made from it: 1.3 -> 10300, 1.3.2 -> 10302
for /f "delims=" %%v in ('dotnet msbuild "%PROJECT%" -getProperty:ApplicationDisplayVersion') do set VERSION=%%v
for /f "tokens=1-3 delims=." %%a in ("%VERSION%") do (
    set /a CODE=%%a*10000
    if not "%%b"=="" set /a CODE+=%%b*100
    if not "%%c"=="" set /a CODE+=%%c
)

if "%CAPRICE_KEYSTORE_PASS%"=="" (
    set /p CAPRICE_KEYSTORE_PASS=Mot de passe de la cle de signature ^(6 caracteres ou plus^) : 
)
if "%CAPRICE_KEYSTORE_PASS%"=="" ( echo Mot de passe vide. & exit /b 1 )

rem the key: made once, then always the same (Android refuses an update signed with another key)
if not exist "%KEYSTORE%" (
    call :findkeytool
    if "!KEYTOOL!"=="" (
        echo keytool ^(Java^) introuvable : installez la charge Android de Visual Studio ^(OpenJDK^), ou definissez JAVA_HOME.
        exit /b 1
    )
    echo == Creation de la cle de signature : %KEYSTORE%
    "!KEYTOOL!" -genkeypair -v -keystore "%KEYSTORE%" -alias %ALIAS% -keyalg RSA -keysize 2048 -validity 10000 ^
        -dname "CN=Caprice Forever .NET" -storepass "%CAPRICE_KEYSTORE_PASS%" -keypass "%CAPRICE_KEYSTORE_PASS%" || exit /b 1
    echo.
    echo IMPORTANT : sauvegardez cette cle et son mot de passe ^(hors du depot git^). Sans elle, les versions
    echo suivantes ne pourront pas mettre a jour celle-ci sur les telephones.
    echo.
)

set FORMATS=-p:AndroidPackageFormat=apk -p:AndroidPackageFormats=apk
if /i "%1"=="aab" set FORMATS=-p:AndroidPackageFormat=aab -p:AndroidPackageFormats=aab%%3Bapk

if exist "%OUT%" rmdir /s /q "%OUT%"
echo == android %VERSION% (code %CODE%) : publication
dotnet publish "%PROJECT%" -c Release -o "%OUT%" -p:DebugType=None ^
    -p:ApplicationVersion=%CODE% %FORMATS% ^
    -p:AndroidKeyStore=true -p:AndroidSigningKeyStore="%KEYSTORE%" -p:AndroidSigningKeyAlias=%ALIAS% ^
    -p:AndroidSigningStorePass=env:CAPRICE_KEYSTORE_PASS -p:AndroidSigningKeyPass=env:CAPRICE_KEYSTORE_PASS || exit /b 1

set DIST=%ROOT%\dist
if not exist "%DIST%" mkdir "%DIST%"
set FOUND=
for %%f in ("%OUT%\*-Signed.apk") do (
    copy /y "%%f" "%DIST%\CapriceForever-%VERSION%-android.apk" >nul
    set FOUND=1
)
if "%FOUND%"=="" ( echo Aucun .apk signe dans %OUT% & exit /b 1 )
for %%f in ("%OUT%\*-Signed.aab") do copy /y "%%f" "%DIST%\CapriceForever-%VERSION%-android.aab" >nul
copy /y "%ROOT%\packaging\android\LISEZMOI.txt" "%DIST%\CapriceForever-%VERSION%-android-LISEZMOI.txt" >nul
echo == %DIST%\CapriceForever-%VERSION%-android.apk
endlocal
exit /b 0

:findkeytool
set KEYTOOL=
for /f "delims=" %%k in ('where keytool 2^>nul') do if "!KEYTOOL!"=="" set KEYTOOL=%%k
if "!KEYTOOL!"=="" if defined JAVA_HOME if exist "%JAVA_HOME%\bin\keytool.exe" set KEYTOOL=%JAVA_HOME%\bin\keytool.exe
if "!KEYTOOL!"=="" for /d %%d in ("%ProgramFiles%\Microsoft\jdk-*") do if exist "%%d\bin\keytool.exe" set KEYTOOL=%%d\bin\keytool.exe
if "!KEYTOOL!"=="" for /d %%d in ("%ProgramFiles%\Android\openjdk\jdk-*") do if exist "%%d\bin\keytool.exe" set KEYTOOL=%%d\bin\keytool.exe
if "!KEYTOOL!"=="" for /d %%d in ("%ProgramFiles%\Eclipse Adoptium\jdk-*") do if exist "%%d\bin\keytool.exe" set KEYTOOL=%%d\bin\keytool.exe
exit /b 0

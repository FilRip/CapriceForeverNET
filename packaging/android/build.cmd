@echo off
rem Builds the Android version: dist\CapriceForever-<version>-android.apk (arm64 and x64 phones in one file).
rem   packaging\android\build.cmd          .apk signed with the debug key of .NET, without password (as the builds
rem                                        of Visual Studio): to try it, or for oneself
rem   packaging\android\build.cmd signe    .apk signed with the key of the publications (password asked)
rem   packaging\android\build.cmd aab      .apk and .aab (Google Play), signed with that key
rem The key of the publications: packaging\android\capriceforever.keystore, made at its first use (password asked
rem twice), then checked at each build (a wrong password stops the build). Variable CAPRICE_KEYSTORE_PASS: the
rem password without asking it. Android refuses to update an application with an .apk signed by another key: the
rem debug key and the key of the publications can not replace each other on a phone (uninstall first).
rem Prerequisites: .NET 11 SDK (or newer: CoreCLR, the emulation at full speed) and the android workload (Visual
rem Studio: ".NET Multi-platform App UI development", or: dotnet workload install android).
setlocal enabledelayedexpansion
set ROOT=%~dp0..\..
for %%i in ("%ROOT%") do set ROOT=%%~fi
set AVALONIA_TELEMETRY_OPTOUT=1
set DOTNET_CLI_TELEMETRY_OPTOUT=1
set PROJECT=%ROOT%\src\CapriceForever.Android\CapriceForever.Android.csproj
set KEYSTORE=%ROOT%\packaging\android\capriceforever.keystore
set ALIAS=capriceforever
set OUT=%ROOT%\dist\publish\android

set MODE=debug
if /i "%~1"=="signe" set MODE=release
if /i "%~1"=="aab" set MODE=aab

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

set SIGNING=
if "%MODE%"=="debug" goto publish

rem ------------------------------------------------------------ key of the publications
call :findkeytool
if exist "%KEYSTORE%" (
    if "!CAPRICE_KEYSTORE_PASS!"=="" set /p CAPRICE_KEYSTORE_PASS=Mot de passe de la cle de signature : 
    if "!CAPRICE_KEYSTORE_PASS!"=="" ( echo Mot de passe vide. & exit /b 1 )
    rem a wrong password stops here, before the build
    if not "!KEYTOOL!"=="" (
        "!KEYTOOL!" -list -keystore "%KEYSTORE%" -storepass "!CAPRICE_KEYSTORE_PASS!" >nul 2>&1
        if errorlevel 1 ( echo Mot de passe incorrect pour la cle %KEYSTORE%. & exit /b 1 )
    )
) else (
    if "!KEYTOOL!"=="" (
        echo keytool ^(Java^) introuvable : installez la charge Android de Visual Studio ^(OpenJDK^), ou definissez JAVA_HOME.
        exit /b 1
    )
    echo Premiere publication signee : creation de la cle %KEYSTORE%
    if "!CAPRICE_KEYSTORE_PASS!"=="" (
        set /p CAPRICE_KEYSTORE_PASS=Choisissez son mot de passe ^(6 caracteres ou plus^) : 
        set /p CONFIRM=Retapez-le : 
        if not "!CAPRICE_KEYSTORE_PASS!"=="!CONFIRM!" ( echo Les deux mots de passe sont differents. & exit /b 1 )
    )
    if "!CAPRICE_KEYSTORE_PASS!"=="" ( echo Mot de passe vide. & exit /b 1 )
    "!KEYTOOL!" -genkeypair -v -keystore "%KEYSTORE%" -alias %ALIAS% -keyalg RSA -keysize 2048 -validity 10000 ^
        -dname "CN=Caprice Forever .NET" -storepass "!CAPRICE_KEYSTORE_PASS!" -keypass "!CAPRICE_KEYSTORE_PASS!" || exit /b 1
    echo.
    echo IMPORTANT : sauvegardez cette cle et son mot de passe ^(hors du depot git^). Sans elle, les versions
    echo suivantes ne pourront pas mettre a jour celle-ci sur les telephones.
    echo.
)
set SIGNING=-p:AndroidKeyStore=true -p:AndroidSigningKeyStore="%KEYSTORE%" -p:AndroidSigningKeyAlias=%ALIAS% -p:AndroidSigningStorePass=env:CAPRICE_KEYSTORE_PASS -p:AndroidSigningKeyPass=env:CAPRICE_KEYSTORE_PASS

:publish
set FORMATS=-p:AndroidPackageFormat=apk -p:AndroidPackageFormats=apk
if "%MODE%"=="aab" set FORMATS=-p:AndroidPackageFormat=aab -p:AndroidPackageFormats=aab%%3Bapk

if exist "%OUT%" rmdir /s /q "%OUT%"
if "%MODE%"=="debug" ( echo == android %VERSION% ^(code %CODE%^), cle de debogage : publication ) else ( echo == android %VERSION% ^(code %CODE%^), cle des publications : publication )
dotnet publish "%PROJECT%" -c Release -o "%OUT%" -p:DebugType=None -p:ApplicationVersion=%CODE% %FORMATS% %SIGNING% || exit /b 1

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

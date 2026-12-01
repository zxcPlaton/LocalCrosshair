@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo .NET Framework 4.x x64 C# compiler not found. 1>&2
    goto :fail
)
if not exist bin mkdir bin
if errorlevel 1 goto :fail
set "OUT=bin\LocalCrosshair.exe"
set "EXTRA="
if /i "%~1"=="test" (
    set "OUT=bin\LocalCrosshair.Tests.exe"
    set "EXTRA=/define:TEST_BUILD Tests.cs"
) else if not "%~1"=="" (
    echo Usage: build.cmd [test] 1>&2
    goto :fail
)
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /debug- /warn:4 /warnaserror+ /codepage:65001 /out:"%OUT%" /win32manifest:app.manifest /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll Program.cs Settings.cs Rendering.cs SettingsWindow.cs %EXTRA%
if errorlevel 1 goto :fail
copy /y LocalCrosshair.exe.config "%OUT%.config" >nul
if errorlevel 1 goto :fail
echo Built %OUT%
popd
exit /b 0
:fail
echo Build failed. Close the matching application before rebuilding. 1>&2
popd
exit /b 1

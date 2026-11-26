@echo off
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

"%CSC%" /nologo /codepage:65001 /target:winexe /out:ZapretToggle.exe /win32icon:app.ico /win32manifest:app.manifest /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll ZapretToggle.cs
if errorlevel 1 goto fail

"%CSC%" /nologo /codepage:65001 /target:winexe /out:ZapretToggleSetup.exe /win32icon:app.ico /win32manifest:app.manifest /resource:ZapretToggle.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll installer\Setup.cs
if errorlevel 1 goto fail

echo Build OK: ZapretToggle.exe, ZapretToggleSetup.exe
exit /b 0

:fail
echo Build failed.
pause
exit /b 1

@echo off
setlocal
rem Build RobloxMulti.exe with the .NET Framework 4.x compiler (no SDK needed)
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [ERROR] csc.exe not found. Need .NET Framework 4.x
    exit /b 1
)

if not exist dist mkdir dist

"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /platform:anycpu ^
  /out:dist\RobloxMulti.exe ^
  /reference:System.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.dll ^
  /reference:System.Net.Http.dll /reference:System.Security.dll /reference:System.Web.Extensions.dll ^
  src\RobloxMulti.cs src\ModernUi.cs src\AntiAfk.cs src\ResourceSaver.cs src\RobloxAccounts.cs src\RobloxLauncher.cs ^
  src\AppSettings.cs src\GamePresets.cs src\WindowArranger.cs src\AppUpdater.cs src\CloudVault.cs ^
  src\InstanceMonitor.cs src\WebhookNotifier.cs src\AccountManagerUi.cs
if errorlevel 1 (
    echo [ERROR] Build failed
    exit /b 1
)

echo [OK] Built dist\RobloxMulti.exe
exit /b 0

@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo [ERROR] Could not find .NET Framework 4.x csc.exe at %CSC%
    exit /b 1
)

if not exist "%~dp0build" mkdir "%~dp0build"

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /utf8output ^
    /win32manifest:"%~dp0app.manifest" ^
    /win32icon:"%~dp0assets\rubbish_t.ico" ^
    /out:"%~dp0build\rubbish T.exe" ^
    /reference:System.dll ^
    /reference:System.Core.dll ^
    /reference:System.Drawing.dll ^
    /reference:System.Windows.Forms.dll ^
    /reference:System.Xml.dll ^
    /reference:System.Web.Extensions.dll ^
    /reference:Microsoft.VisualBasic.dll ^
    "%~dp0src\Models.cs" ^
    "%~dp0src\NativeMethods.cs" ^
    "%~dp0src\Utils\PathHelper.cs" ^
    "%~dp0src\Scanners\RegistryScanner.cs" ^
    "%~dp0src\Scanners\AppxScanner.cs" ^
    "%~dp0src\Scanners\PackageAndPortableScanner.cs" ^
    "%~dp0src\Scanners\MasterScanner.cs" ^
    "%~dp0src\Services\UninstallService.cs" ^
    "%~dp0src\Services\LeftoverScanner.cs" ^
    "%~dp0src\Services\JunkScanner.cs" ^
    "%~dp0src\Services\JunkCleaner.cs" ^
    "%~dp0src\UI\DesignTokens.cs" ^
    "%~dp0src\UI\VectorIcons.cs" ^
    "%~dp0src\UI\MacControls.cs" ^
    "%~dp0src\UI\MacListAndDetail.cs" ^
    "%~dp0src\UI\MacJunkViews.cs" ^
    "%~dp0src\UI\FluentViews.cs" ^
    "%~dp0src\UI\SafetyNoticeForm.cs" ^
    "%~dp0src\UI\CustomFoldersForm.cs" ^
    "%~dp0src\UI\LeftoverCleanupForm.cs" ^
    "%~dp0src\UI\MainForm.cs" ^
    "%~dp0src\Program.cs"

if errorlevel 1 (
    echo [ERROR] Build failed!
    exit /b 1
)

if exist "%~dp0build\OmniUninstaller.exe" del /f /q "%~dp0build\OmniUninstaller.exe" >nul 2>nul

echo [OK] Built: %~dp0build\rubbish T.exe
exit /b 0

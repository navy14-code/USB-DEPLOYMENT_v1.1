@echo off
setlocal
set "SRC=%~dp0"
if "%SRC:~-1%"=="\" set "SRC=%SRC:~0,-1%"
set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "OUT=%SRC%\..\usb.exe"

if not exist "%CSC%" (
    echo [ERROR] Khong tim thay csc.exe tai %CSC%
    pause
    exit /b 1
)

if not exist "%SRC%\Services\LicenseSecret.cs" (
    if exist "%SRC%\Services\LicenseSecret.cs.template" (
        copy /y "%SRC%\Services\LicenseSecret.cs.template" "%SRC%\Services\LicenseSecret.cs" >nul
    )
)

echo [BUILD] Dang bien dich usb.exe...
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ ^
    "/out:%OUT%" ^
    "/win32icon:%SRC%\Resources\usb.ico" ^
    "/win32manifest:%SRC%\Resources\app.manifest" ^
    "/resource:%SRC%\Resources\apps.json,USBDeploy.apps.json" ^
    "/resource:%SRC%\Resources\unattend.xml,USBDeploy.unattend.xml" ^
    "/reference:System.Windows.Forms.dll" ^
    "/reference:System.Drawing.dll" ^
    "/reference:System.Web.Extensions.dll" ^
    "/reference:System.Management.dll" ^
    "/reference:System.IO.Compression.FileSystem.dll" ^
    "%SRC%\Program.cs" ^
    "%SRC%\Models\AppModels.cs" ^
    "%SRC%\Services\NativeMethods.cs" ^
    "%SRC%\Services\Localization.cs" ^
    "%SRC%\Services\LicenseSecret.cs" ^
    "%SRC%\Services\LicenseService.cs" ^
    "%SRC%\Services\ConfigService.cs" ^
    "%SRC%\Services\UsbScanner.cs" ^
    "%SRC%\Services\CopyService.cs" ^
    "%SRC%\Services\SysprepService.cs" ^
    "%SRC%\Services\FontInstaller.cs" ^
    "%SRC%\Services\AppInstaller.cs" ^
    "%SRC%\Services\PrinterService.cs" ^
    "%SRC%\UI\UiHelpers.cs" ^
    "%SRC%\UI\LicenseForm.cs" ^
    "%SRC%\UI\SelectionForm.cs" ^
    "%SRC%\UI\ProgressForm.cs" ^
    "%SRC%\UI\DeployResultForm.cs" ^
    "%SRC%\UI\PrinterForm.cs"

if %errorlevel% neq 0 (
    echo [ERROR] Bien dich that bai!
    pause
    exit /b 1
)

echo [OK] Da tao thanh cong: %OUT%
pause

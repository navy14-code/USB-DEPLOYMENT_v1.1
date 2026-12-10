**English** | [Tiếng Việt](README.vi.md)

# USBDeploy — Download, Build & Usage Guide

**USBDeploy** is a standalone Windows deployment tool for automating software installation, font installation, and system configuration directly from a USB drive. The entire source code compiles into a **single executable (`usb.exe`)** with no external runtime dependencies.

---

## 1. System Requirements

- **OS:** Windows 10 / Windows 11 (64-bit).
- **Compiler:** `.NET Framework 4.x` (built into Windows at `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`).
- **No** Visual Studio or .NET SDK installation required.

---

## 2. Source Code & Project Structure

Download or copy the `USBDeploy_Src` folder to your machine:

```text
USBDeploy_Src/
├── Program.cs                  # Application entry point
├── build.bat                   # One-click build script (outputs ..\usb.exe)
├── Models/
│   └── AppModels.cs            # Data models (AppItem, Manifest, SetupConfig...)
├── Services/
│   ├── NativeMethods.cs        # Win32 P/Invoke declarations
│   ├── ConfigService.cs        # Embedded resource & configuration loader
│   ├── UsbScanner.cs           # Auto-discovery for installers & fonts on USB
│   ├── CopyService.cs          # Stage 1: Copy installers to C:\SetupTemp
│   ├── SysprepService.cs       # OOBE preparation & Sysprep execution
│   ├── FontInstaller.cs        # Batch font installer
│   └── AppInstaller.cs         # Stage 2: App installation & cleanup
├── UI/
│   ├── UiHelpers.cs            # Icon rendering & search helpers
│   ├── SelectionForm.cs        # Main app & system option selection UI
│   ├── ProgressForm.cs         # Stage 1 progress & 15s USB unplug prompt
│   └── DeployResultForm.cs     # Stage 2 live progress & summary dialog
└── Resources/
    ├── apps.json               # Default app manifest (embedded into exe)
    ├── unattend.xml            # Sysprep OOBE answer file (embedded into exe)
    ├── usb.ico                 # Application icon
    └── app.manifest            # Administrator elevation manifest
```

---

## 3. Building from Source

### Option 1: Run `build.bat` (Recommended)
1. Open the `USBDeploy_Src` folder.
2. Double-click **`build.bat`** (or run it from Command Prompt / PowerShell).
3. The compiled **`usb.exe`** will be generated in the parent directory (`..\usb.exe`).

### Option 2: Manual Build via PowerShell
Open PowerShell in `USBDeploy_Src` and run:

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe `
  /nologo /target:winexe /out:..\usb.exe `
  /win32icon:Resources\usb.ico `
  /win32manifest:Resources\app.manifest `
  /resource:Resources\apps.json,USBDeploy.apps.json `
  /resource:Resources\unattend.xml,USBDeploy.unattend.xml `
  /r:System.Windows.Forms.dll,System.Drawing.dll,System.Web.Extensions.dll `
  Program.cs Models\*.cs Services\*.cs UI\*.cs
```

> **Note:** If `usb.exe` is currently running, close it before building to avoid file-in-use errors (`CS0016`).

---

## 4. Deployment & Usage on USB

1. **Copy to USB:** Place the compiled `usb.exe` in the root of your USB drive alongside your installer folders (`.exe`, `.msi`, `.ttf`/`.otf` fonts, etc.).
2. **Launch:** Plug the USB into the target PC and run **`usb.exe`** (automatically requests Administrator privileges).
3. **Select Items:** Check the applications, fonts, or system options (e.g., `Bypass Windows (OOBE)`) you want to deploy, then start.
4. **Safe USB Removal:** Once Stage 1 finishes copying files to `C:\SetupTemp`, a prompt will notify you that it is safe to unplug the USB (with a 15-second countdown or instant close when unplugged).
5. **Finish & Cleanup:** Stage 2 runs automatically from the local drive, installs all selected items, and removes `C:\SetupTemp` upon completion.

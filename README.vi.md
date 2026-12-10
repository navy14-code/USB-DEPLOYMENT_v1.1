[English](README.md) | **Tiếng Việt**

# USBDeploy — Hướng dẫn tải, biên dịch và sử dụng

**USBDeploy** là công cụ triển khai cài đặt phần mềm, font chữ và cấu hình hệ thống Windows tự động từ USB. Toàn bộ mã nguồn được biên dịch thành **1 file thực thi duy nhất (`usb.exe`)**, không cần cài đặt thêm runtime bên ngoài.

---

## 1. Yêu cầu hệ thống

- **Hệ điều hành:** Windows 10 / Windows 11 (64-bit).
- **Trình biên dịch:** `.NET Framework 4.x` (tích hợp sẵn trên Windows tại `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`).
- **Không cần** cài đặt Visual Studio hay .NET SDK.

---

## 2. Tải mã nguồn & Cấu trúc thư mục

Tải hoặc sao chép toàn bộ thư mục `USBDeploy_Src` về máy:

```text
USBDeploy_Src/
├── Program.cs                  # Điểm khởi chạy ứng dụng
├── build.bat                   # Script biên dịch ra ..\usb.exe
├── Models/
│   └── AppModels.cs            # Các lớp dữ liệu (AppItem, Manifest, SetupConfig...)
├── Services/
│   ├── NativeMethods.cs        # Win32 P/Invoke
│   ├── ConfigService.cs        # Đọc tài nguyên nhúng & cấu hình
│   ├── UsbScanner.cs           # Tự động quét bộ cài & font trên USB
│   ├── CopyService.cs          # Stage 1: Copy bộ cài sang C:\SetupTemp
│   ├── SysprepService.cs       # Chuẩn bị OOBE & chạy Sysprep
│   ├── FontInstaller.cs        # Cài đặt hàng loạt font chữ
│   └── AppInstaller.cs         # Stage 2: Cài đặt phần mềm & dọn dẹp
├── UI/
│   ├── UiHelpers.cs            # Hỗ trợ vẽ icon & tìm kiếm
│   ├── SelectionForm.cs        # Màn hình chọn phần mềm & tùy chọn
│   ├── ProgressForm.cs         # Màn hình tiến trình Stage 1 & thông báo rút USB
│   └── DeployResultForm.cs     # Màn hình kết quả Stage 2
└── Resources/
    ├── apps.json               # Danh sách phần mềm mặc định (nhúng vào exe)
    ├── unattend.xml            # File cấu hình Sysprep OOBE (nhúng vào exe)
    ├── usb.ico                 # Icon ứng dụng
    └── app.manifest            # Yêu cầu quyền Administrator
```

---

## 3. Cách biên dịch từ mã nguồn

### Cách 1: Chạy trực tiếp `build.bat` (Khuyên dùng)
1. Mở thư mục `USBDeploy_Src`.
2. Nhấp đúp vào file **`build.bat`** (hoặc chạy từ Command Prompt / PowerShell).
3. File **`usb.exe`** sẽ được tạo ra ở thư mục cha (`..\usb.exe`).

### Cách 2: Biên dịch thủ công bằng PowerShell / CMD
Mở PowerShell tại thư mục `USBDeploy_Src` và chạy lệnh:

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

> **Lưu ý:** Nếu `usb.exe` đang mở, hãy đóng ứng dụng trước khi biên dịch để tránh lỗi ghi đè file (`CS0016`).

---

## 4. Cài đặt & Sử dụng trên USB

1. **Chép lên USB:** Copy file `usb.exe` vừa biên dịch vào thư mục gốc của USB cùng với các thư mục chứa bộ cài (`.exe`, `.msi`, font `.ttf`/`.otf`...).
2. **Chạy công cụ:** Cắm USB vào máy cần cài đặt và mở **`usb.exe`** (ứng dụng sẽ tự động yêu cầu quyền Administrator).
3. **Chọn mục cài đặt:** Tích chọn các phần mềm, font chữ hoặc tùy chọn hệ thống (như `Bypass Windows (OOBE)`), sau đó nhấn bắt đầu.
4. **Rút USB an toàn:** Sau khi Stage 1 copy xong bộ cài sang `C:\SetupTemp`, màn hình sẽ thông báo có thể rút USB (kèm đếm ngược 15 giây hoặc tự đóng ngay khi rút USB).
5. **Hoàn tất & Dọn dẹp:** Stage 2 tự động chạy từ ổ cứng, cài đặt toàn bộ các mục đã chọn và tự động xóa `C:\SetupTemp` sau khi hoàn tất.

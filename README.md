# CleanTaskbar

Ứng dụng gọn nhẹ cho Windows 11 giúp làm trong suốt / mờ kính thanh Taskbar (tương tự TranslucentTB), chạy ở System Tray và **không hook bàn phím/chuột**.

## Thành phần
- `CleanTaskbar.exe`: App quản lý UI System Tray, cài đặt, theo dõi cửa sổ Maximize và áp dụng Win32 `SetWindowCompositionAttribute`.
- `CleanTaskbarTap.dll`: Native COM XAML TAP DLL gắn qua `InitializeXamlDiagnosticsEx` vào `explorer.exe` để làm trong suốt lớp nền XAML `Taskbar.TaskbarFrame` (`BackgroundFill`, `BackgroundStroke`, `ScreenEdgeStroke`) trên Windows 11, tự động hoàn trả giao diện mặc định khi thoát hoặc tắt app.

## Icon

<p align="center"><img src="assets/preview_128.png" width="128" alt="Icon CleanTaskbar 128px"></p>

> **appicon.png** 256px · **appicon.ico** multi-size (16/24/32/48/64/128/256)
> Nhúng vào exe bằng `ApplicationIcon`; tray icon đọc từ file cùng thư mục, fallback về icon vẽ tay nếu thiếu.

| | |
|---|---|
| **Nguồn** | [`assets/appicon.png`](assets/appicon.png) 256×256, PNG 32-bit có alpha |
| **Đóng gói** | [`assets/appicon.ico`](assets/appicon.ico) 37 KB, 7 cỡ trong 1 file |
| **Nhúng vào exe** | `<ApplicationIcon>` trong `CleanTaskbar.csproj` → taskbar, Alt-Tab, task view |
| **Tray icon** | `UI/TrayApplicationContext.cs` → `CreateTrayIcon()` đọc `appicon.ico` cạnh exe, 32×32 |
| **Đăng ký** | `.ico` phải nằm cùng `CleanTaskbar.exe`; thiếu thì fallback icon vẽ tay |
| **Kèm theo** | `preview_16/24/32/48/64/128/256.png` để xem thử các cỡ |

## Tính năng
- Hỗ trợ các chế độ: **Clear** (trong suốt), **Acrylic** (mờ kính), **Blur** (mờ cổ điển), **Opaque** (màu đặc), **Normal** (mặc định Windows).
- Tự động đổi kiểu Taskbar theo từng màn hình khi có cửa sổ **Maximize**.
- Chỉnh màu RGB & độ trong suốt (Alpha `0–255`) trực tiếp từ giao diện cài đặt.
- Tự áp lại hiệu ứng khi `explorer.exe` khởi động lại (`TaskbarCreated`).
- Tùy chọn **Khởi động cùng Windows** (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`).
- Lưu cấu hình tại `%APPDATA%\CleanTaskbar\config.json`.

## Chạy & Build
- Chạy bản đã đóng gói: `D:\clean_taskbar\dist\CleanTaskbar.exe` (giữ `CleanTaskbarTap.dll` và `assets/` nằm cùng thư mục).
- Build từ mã nguồn:
  ```powershell
  zig c++ -target x86_64-windows-gnu -shared -O2 -std=c++17 tap\CleanTaskbarTap.cpp tap\CleanTaskbarTap.def -lole32 -loleaut32 -luuid -o dist\CleanTaskbarTap.dll
  dotnet publish -c Release -r win-x64 -o dist
  ```

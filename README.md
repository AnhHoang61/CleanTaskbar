# CleanTaskbar

Ứng dụng gọn nhẹ cho Windows 11 giúp làm trong suốt / mờ kính thanh Taskbar (tương tự TranslucentTB), chạy ở System Tray và **không hook bàn phím/chuột**.

## Thành phần
- `CleanTaskbar.exe`: App quản lý UI System Tray, cài đặt, theo dõi cửa sổ Maximize và áp dụng Win32 `SetWindowCompositionAttribute`.
- `CleanTaskbarTap.dll`: Native COM XAML TAP DLL gắn qua `InitializeXamlDiagnosticsEx` vào `explorer.exe` để làm trong suốt lớp nền XAML `Taskbar.TaskbarFrame` (`BackgroundFill`, `BackgroundStroke`, `ScreenEdgeStroke`) trên Windows 11, tự động hoàn trả giao diện mặc định khi thoát hoặc tắt app.

## Tính năng
- Icon: `assets/appicon.ico` (256px, multi-size) được nhúng vào exe và dùng cho System Tray; chạy `dist/CleanTaskbar.exe` là có icon trong taskbar và Alt-Tab.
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

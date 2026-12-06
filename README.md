<div align="center">

# TFT Meta Overlay

**Overlay tra cứu đội hình Meta Đấu Trường Chân Lý (TFT) siêu nhẹ dành cho Windows**

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64)-0078D6?style=flat-square)](https://github.com/ninhdn/TFT_Overplay)
[![Runtime](https://img.shields.io/badge/.NET%2010-Native%20WPF-512BD4?style=flat-square)](https://github.com/ninhdn/TFT_Overplay)
[![Package](https://img.shields.io/badge/Download-Single--File%20EXE-F5B942?style=flat-square)](https://github.com/ninhdn/TFT_Overplay/releases/latest)
[![Release](https://img.shields.io/github/v/release/ninhdn/TFT_Overplay?style=flat-square&color=22C55E)](https://github.com/ninhdn/TFT_Overplay/releases/latest)

</div>

---

## Tổng quan

**TFT Meta Overlay** được xây dựng cho những máy tính cấu hình yếu cần một công cụ tra cứu đội hình nhanh ngay trong trận đấu mà không bị tụt FPS hay ngốn RAM như các client chạy trên Electron/Overwolf. Ứng dụng viết bằng **.NET 10 WPF thuần Windows**, tiêu thụ khoảng **75 MB Private RAM** khi mở, **~0% CPU khi ẩn**, không sử dụng nhân trình duyệt và hoàn toàn an toàn với **Riot Vanguard** (không đọc bộ nhớ, không inject vào game).

## Tính năng chính

- **Bảng xếp hạng Meta Comps:** Hiển thị Tier (`S/A/B/C`), `Avg Place`, `Top 4%`, `Win%`, mốc lên cấp và trang bị chuẩn (BIS) cho từng chủ lực / chống chịu.
- **Bàn cờ lục giác 4×7 & Copy Team Planner Code:** Xem trực quan vị trí xếp bài và copy mã đội hình chỉ với 1 click để dán thẳng vào Team Planner trong game.
- **Lọc siêu tốc theo ván đấu:** Tìm kiếm tiếng Việt không dấu, lọc theo **tướng đang ra**, **mảnh đồ đang cầm**, lối chơi (`Fast 8`, `Reroll`, `Fast 9`), và ghim/tạo **Bài tủ** cá nhân.
- **Bảng ghép đồ nhanh:** Chọn 1 mảnh đồ cơ bản để xem ngay toàn bộ trang bị hoàn chỉnh ghép được và nhảy thẳng tới đội hình phù hợp.
- **Tự động cập nhật dữ liệu:**
  - **Meta Feed (< 1 giây, mặc định):** Tải JSON đội hình đã tổng hợp sẵn từ GitHub, không cần nhập API key trên máy cá nhân.
  - **Riot API trực tiếp (tùy chọn):** Kéo trực tiếp trận đấu xếp hạng theo khu vực (`VN2`, `KR`, `NA1`, ...) ngay trong app.

## Tải về & Sử dụng

1. Tải file **`TftMetaOverlay-win-x64.exe`** tại trang [**Releases**](https://github.com/ninhdn/TFT_Overplay/releases/latest) (chỉ 1 file duy nhất, không cần cài đặt thêm gì).
2. Trong game TFT, đặt chế độ hiển thị là **Không viền (Borderless)**.
3. Mở `TftMetaOverlay-win-x64.exe` — ứng dụng tự động tải dữ liệu mùa mới nhất & Meta Feed chỉ trong ~1 giây.

### Phím tắt & Thao tác nhanh

| Phím tắt / Nút | Chức năng |
| :--- | :--- |
| **`Alt + T`** | Ẩn / Hiện nhanh Overlay trong trận *(tùy chỉnh được trong Cài đặt)* |
| **Nút `↻` trên header** | Cập nhật nhanh Meta Feed mới nhất (`< 1s`) |
| **Biểu tượng ghim (`📌`)** | Bật / Tắt chế độ luôn nổi trên game (`Always-on-Top`) |
| **Thanh kéo trên header** | Chỉnh nhanh độ trong suốt của cửa sổ (`50% – 100%`) |
| **Nút `—` / Khay hệ thống** | Thu gọn vào System Tray (click đúp icon khay để mở lại) |

## Tự động cập nhật Meta Feed mỗi 6 giờ (GitHub Actions)

Repository đã tích hợp sẵn workflow `.github/workflows/update-meta-feed.yml` để tự động tổng hợp meta từ `VN2` + `KR` vào `data/meta-latest.json`:

1. Mở repo trên GitHub → **Settings** → **Secrets and variables** → **Actions**.
2. Nhấn **New repository secret**: Name = `RIOT_API_KEY`, Value = Riot *Personal API Key* của bạn.
3. Workflow sẽ tự chạy mỗi 6 giờ (hoặc bấm **Run workflow** trong tab **Actions** để cập nhật ngay).

## Build từ mã nguồn

Yêu cầu **.NET 10 SDK** trên Windows:

```powershell
# Chạy unit & integration tests
dotnet test TftOverlay.slnx -c Release

# Đóng gói thành 1 file EXE độc lập (Self-Contained Single-File)
dotnet publish src/TftOverlay.App/TftOverlay.App.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o publish
```

> Tài liệu kiến trúc chi tiết và schema dữ liệu: [docs/SPEC.md](docs/SPEC.md)

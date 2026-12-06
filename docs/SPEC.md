# TFT Meta Overlay — Đặc tả Kỹ thuật (V1)

## 1. Mục tiêu & Ngưỡng hiệu năng
- **Mục tiêu:** Ứng dụng overlay hiển thị đội hình Meta TFT, bảng ghép đồ nhanh, mã Team Planner, và bộ đồng bộ dữ liệu tự động dành cho người dùng cá nhân trên Windows (tối ưu cho máy cấu hình yếu).
- **Chỉ tiêu hiệu năng:**
  - Bộ nhớ (RAM): `< 60 MB` ở trạng thái bình thường, không dùng Chromium / Electron / WebView2.
  - CPU khi ẩn overlay: `~0%`.
  - Đồ họa: Không sử dụng hiệu ứng blur/shadow nặng GPU (`DropShadowEffect`, `BlurEffect`, Acrylic/Mica).
  - An toàn Riot Vanguard: Không đọc bộ nhớ game, không inject DLL, không hook tiến trình game; chỉ dùng cửa sổ Windows `Always-on-Top` + Global Hotkey (`Alt + T`).

## 2. Kiến trúc Solution
- `src/TftOverlay.Core` (`net10.0`): Models, Storage (atomic JSON), `CDragonSyncService`, `IconCacheService`, `TeamPlannerCodeService`, `RiotRateLimiter`, `RiotApiClient`, `MetaCrawlerService`, `MetaClusteringService`, `StarterMetaGenerator`, `CompFilterService`.
- `src/TftOverlay.App` (`net10.0-windows`, WPF + `NotifyIcon`): Overlay shell, HexBoard 4×7, Meta Comps UI, Item Cheat Sheet, Comp Editor, Settings & Sync UI.
- `tests/TftOverlay.Tests` (`net10.0`, xUnit): Unit & integration tests cho toàn bộ pipeline.

## 3. Lưu trữ cục bộ (`%LOCALAPPDATA%\TftMetaOverlay`)
- `settings.json`: Cấu hình người dùng (`RiotApiKey`, `Region`, `ActiveSetNumber`, `MatchSampleSize`, phím tắt, opacity, vị trí cửa sổ). Lưu cục bộ, không ghi log API key.
- `static-set{N}.json`: Dữ liệu tĩnh tiếng Việt của mùa `N` (`StaticCatalog`).
- `meta-set{N}.json`: Snapshot đội hình meta (`MetaSnapshot`) từ Riot API hoặc Starter generator.
- `custom-comps-set{N}.json`: Danh sách "Bài tủ" do người dùng tự tạo/ghim.
- `match-cache/{region}/set{N}-{matchId}.json`: Cache trận đấu đã tải để tránh tốn quota Riot API.
- `icons/`: Cache ảnh PNG cục bộ được tải một lần từ CommunityDragon.

## 4. Nguồn dữ liệu & Chuẩn hóa CommunityDragon
1. **Phiên bản patch:** `https://ddragon.leagueoflegends.com/api/versions.json`
2. **Team Planner & Active Sets:** `https://raw.communitydragon.org/latest/plugins/rcp-be-lol-game-data/global/default/v1/tftchampions-teamplanner.json`
3. **Dữ liệu tĩnh Tiếng Việt:** `https://raw.communitydragon.org/latest/cdragon/tft/vi_vn.json`
4. **Chuẩn hóa đường dẫn Icon:**
   - Dữ liệu `.tex`/`.dds` (vd: `assets/characters/tft17_briar/hud/tft17_briar_square.tex`): chuyển chữ thường, đổi `.tex`/`.dds` -> `.png`, ghép prefix `https://raw.communitydragon.org/latest/game/`.
   - Đường dẫn TeamPlanner `/lol-game-data/assets/...`: thay `/lol-game-data/assets/` bằng `https://raw.communitydragon.org/latest/plugins/rcp-be-lol-game-data/global/default/` (chữ thường).
   - Bỏ qua các chuỗi hash dạng `{f3b734c3102f71ed}`.
5. **Chuẩn hóa mảnh đồ Set 18 (`DA_Component_*`):**
   - Các ấn hoặc công thức Set 18 dùng `DA_Component_<X>` được ánh xạ sang `TFT_Item_<X>` để khớp với 10 mảnh đồ chuẩn (`BFSword`, `RecurveBow`, `NeedlesslyLargeRod`, `TearOfTheGoddess`, `ChainVest`, `NegatronCloak`, `GiantsBelt`, `SparringGloves`, `Spatula`, `FryingPan`).

## 5. Riot API Crawler & Rate Limiting
- **Platform routing:** `vn2`, `kr`, `na1`, `euw1`, `sg2`, `tw2`, `jp1` (`https://{platform}.api.riotgames.com`).
- **Regional routing (Match-V1):**
  - `VN2`, `SG2`, `TW2` → `sea.api.riotgames.com`
  - `KR`, `JP1` → `asia.api.riotgames.com`
  - `NA1` → `americas.api.riotgames.com`
  - `EUW1` → `europe.api.riotgames.com`
- **Giới hạn an toàn:** Sliding window `18 req / 1.05s` và `90 req / 121s` (thấp hơn giới hạn 20/1s và 100/2m của Riot Development Key), tự động backoff theo `Retry-After` khi gặp HTTP `429` và retry tối đa 3 lần cho `429`/`5xx`.
- **Thuật toán gom cụm (Clustering):**
  - Chỉ lấy trận `queue_id == 1100` (Ranked TFT) đúng mùa.
  - Tính vector đặc trưng có trọng số: tướng 4–5 vàng hoặc 3 sao trọng số `2.0`, tướng khác `1.0`, kèm tộc/hệ kích hoạt chính.
  - Gom cụm theo Weighted Jaccard Similarity (`>= 0.42`).
  - Phân hạng Tier: `S` (`AvgPlace <= 4.15`), `A` (`<= 4.40`), `B` (`<= 4.65`), `C` (`> 4.65`).

## 6. Cách lấy / làm mới Riot API Key
1. Truy cập https://developer.riotgames.com/ và đăng nhập tài khoản Riot.
2. Ở trang Dashboard, nhấn **Regenerate API Key** để lấy **Development API Key** (hạn 24 giờ — dùng để thử nghiệm).
3. Nếu muốn dùng lâu dài không phải tạo lại mỗi ngày: vào **Register Product** → chọn **Personal API Key**, điền mô tả *"Personal lightweight TFT meta viewer for Windows"*.
4. Dán key mới vào tab **Dữ liệu & Cài đặt** trong app và bấm **Kiểm tra API Key**.

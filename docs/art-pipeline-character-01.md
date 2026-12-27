# Art Pipeline Specification — Nhân vật #1 (`sword_cultivator_01`)

## 1. Quy chuẩn thư mục & tạo ảnh AI

Không nên vẽ dải ngang quá dẹt (`1×12`, `1×16`) vì AI dễ làm méo khuôn mặt và lệch kích thước nhân vật giữa đầu và cuối hàng. Hãy sinh từng file hành động riêng trên khung vuông `1:1` hoặc `16:9` chia lưới `2×4`, `2×5`, `2×3` hoặc `4×4`, lưu tại:

`Assets/Raw/sword_cultivator_01/`

- **Atlas đích:** `Assets/Characters/sword_cultivator_01/visual_pack/sword_cultivator_01.png` (`2048×2048`, lưới `16×16` = `256` ô `128×128`).
- **Pivot chuẩn:** `{ "x": 64, "y": 128 }` (giữa đáy ô, chân chạm sàn `Y = 0`).
- **Tổng số frame:** **157 frame** (chưa tính `master_ref.png`), còn dư **99 ô** trong Atlas `2048×2048`.

---

## 2. Bảng phân bổ lưới & Timing 60Hz

| File trong `Assets/Raw/sword_cultivator_01/` | Lưới AI gợi ý | Số frame | Loop | Phân bổ ticks (60Hz) | Ghi chú căn khớp Timing |
|---|---|---:|:---:|---|---|
| `master_ref.png` | 1 hình đơn (1:1) | 1 | — | — | Ảnh chuẩn khóa thiết kế nhân vật (không pack vào Atlas) |
| `idle.png` | 2×4 | 8 | Có | `[5, 5, 5, 5, 5, 5, 5, 5]` (40) | Thở nhẹ, tóc và tà áo khẽ lay |
| `run.png` | 2×4 | 8 | Có | `[4, 4, 4, 4, 4, 4, 4, 4]` (32) | Cúi người chạy nhanh kiểu kiếm khách, tay cầm kiếm hướng sau |
| `jump_up.png` | 2×3 | 6 | Không | `[4, 4, 4, 4, 4, 4]` (24) | Bật nhảy (khung cuối giữ dáng) |
| `fall.png` | 2×3 | 6 | Có | `[4, 4, 4, 4, 4, 4]` (24) | Rơi xuống (áo tốc ngược) |
| `dash.png` | 2×3 | 6 | Không | `[2, 2, 2, 2, 2, 2]` (**12**) | Lướt thấp, dồn trọng tâm về trước (khớp `dash_duration_frames`) |
| `atk_1.png` | 2×4 | 8 | Không | `[3, 2, 1, 2, 2, 3, 3, 3]` (**19**) | Frame 2–4 khớp cửa sổ Hitbox active (`5..9`) |
| `atk_2.png` | 2×4 | 8 | Không | `[3, 3, 2, 1, 2, 3, 4, 4]` (**22**) | Chém ngang phản thủ / quét ngang rộng về phía trước |
| `atk_3.png` | 2×5 | 10 | Không | `[3, 3, 2, 2, 2, 2, 3, 3, 4, 4]` (**28**) | Đòn kết combo giơ kiếm cao bổ dọc mạnh từ trên xuống |
| `air_atk_1.png` | 2×4 (bỏ ô cuối) | 7 | Không | `[2, 2, 1, 2, 2, 3, 4]` (**16**) | Vung kiếm chéo trên không, khung 2–4 là active (`4..8`) |
| `skill_1.png` | 2×5 | 10 | Không | `[3, 3, 2, 2, 2, 2, 3, 3, 3, 3]` (**26**) | Frame 4 (tick `10`) vung kiếm phóng kiếm khí |
| `skill_2.png` | 2×5 | 10 | Không | `[2, 2, 2, 2, 3, 3, 3, 3, 4, 4]` (**28**) | Frame 2 (tick `4`) bắt đầu lướt đâm xuyên (`5..14`) |
| `ult_freeze_pose.png` | 2×3 | 6 | Không | `[4, 4, 4, 4, 4, 4]` (**24**) | Chạy riêng trong 24 tick `super_freeze`: kết ấn, hào quang & áo bay |
| `ult_cast.png` | 4×4 | 16 | Không | `[2, 2, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 4, 4]` (**48**) | Chỉ kiếm lên trời triệu hồi cột kiếm (tick `14`, `20`, `26`) |
| `guard.png` | 1×4 | 4 | Có | `[4, 4, 4, 4]` (16) | Giơ kiếm chắn ngang |
| `blockstun.png` | 1×4 | 4 | Không | `[4, 4, 4, 4]` (16) | Bị đẩy lùi khi đỡ |
| `parry.png` | 2×3 | 6 | Không | `[2, 2, 2, 3, 3, 4]` (16) | Hất kiếm phản đòn dứt khoát |
| `hit.png` | 1×5 | 5 | Không | `[3, 3, 3, 4, 4]` (17) | Khựng người trúng đòn |
| `air_hit.png` | 1×5 | 5 | Không | `[3, 3, 3, 4, 4]` (17) | Bị hất tung trên không |
| `knockdown.png` | 2×3 | 6 | Không | `[3, 3, 3, 4, 4, 4]` (21) | Ngã đập lưng xuống sàn |
| `getup.png` | 2×3 | 6 | Không | `[3, 3, 3, 4, 4, 4]` (21) | Chống kiếm bật dậy |
| `victory.png` | 2×3 | 6 | Có | `[5, 5, 5, 5, 5, 5]` (30) | Thu kiếm vào vỏ |
| `defeat.png` | 2×3 | 6 | Không | `[5, 5, 5, 5, 5, 5]` (30) | Khuỵu gối chống kiếm |

---

## 3. Quy trình đóng gói & căn khớp trong Godot

1. Thả đủ 22 file PNG lưới vào `Assets/Raw/sword_cultivator_01/` (nền đồng màu hoặc nền trong suốt).
2. Chạy script đóng gói (chỉ dùng .NET built-in, không cần cài tool ngoài):
   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\PackCharacterAtlas.ps1
   ```
   - Có thể kiểm tra nhanh danh sách file thiếu/đủ bất kỳ lúc nào (không ghi đè placeholder nếu chưa đủ file).
   - Dùng `-AllowPartial` nếu muốn pack thử một phần file.
   - Dùng `-SkipBgRemove` nếu ảnh AI đã xóa nền trong suốt sẵn.
   - Dùng `-RenderScale 0.5` nếu nhân vật chiếm gần hết chiều cao ô `128px` (cần hiển thị gọn ~48–64px trên viewport ảo `480×270`).
3. Trong Godot, bấm **`F5`** (Hot-Reload) để nạp ngay Atlas mới + `anim_manifest.json`, và bấm **`F1`** (Debug Hitbox Overlay) để kiểm tra độ khớp giữa động tác vung kiếm và Hitbox đỏ / Hurtbox xanh.

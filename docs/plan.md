# PROJECT PLAN & TECHNICAL SPECIFICATION (v2)
**Project Name:** [Tạm đặt: Xianxia 2D Pixel Combat]
**Genre:** 2D Hi-bit Pixel Action / Arena Combat (PvE + PvP)
**Theme:** Tiên hiệp / Huyền huyễn (Xianxia) — Đồ họa pixel sắc nét kết hợp 2D Lighting, Shader VFX hoành tráng và Cutscene ngắn.
**Target Platforms:** PC (Windows - Primary) → Mobile (Android/iOS - Port sau).
**Core Strategy:** **Golden Master Character** — Hoàn thiện 100% Core Game (Combat, PvE AI, Local PvP, UI, Cutscene) với **01 Nhân vật mẫu** duy nhất trên kiến trúc Data-Driven (Plug-and-Play), sau đó mới mở rộng thêm nhân vật mới mà không cần sửa code lõi.

---

## 0. TECH STACK, COORDINATE & DISPLAY CONVENTIONS

*Chốt mặc định trước khi vào Sprint 1 (có thể đổi nếu team có ưu tiên khác, nhưng phải giữ nguyên nguyên tắc tách lớp).*

- **Engine mặc định đề xuất:** **Godot 4.3+ (C# / .NET 8)**
  - **`CoreSimulation`** (thư viện C# thuần, không phụ thuộc Godot Node hay Physics): chứa toàn bộ state machine, vật lý AABB, hit resolution, projectile simulation, RNG seed. Dễ chạy headless unit test và dễ port.
  - **`Presentation`** (Godot 2D Nodes, Shaders, Audio, UI): chỉ đọc `GameStateSnapshot` / sự kiện từ `CoreSimulation` để render sprite, VFX, camera, âm thanh và thu thập input.
- **Fixed-Point Math & Determinism:**
  - File JSON vẫn viết số thập phân cho người đọc (`6.5`, `1.2`).
  - Data Loader quy đổi toàn bộ thông số logic sang **Fixed-Point `int32` (scale `1000` = `1.0` logical unit = `16px`)** ngay khi nạp.
  - **Cấm dùng Physics Engine tích hợp** (Box2D / Godot Physics2D) cho logic combat; `CharacterMotor` và `CombatResolver` dùng **AABB custom thuần logic**.
- **Hệ tọa độ:**
  - `CoreSimulation` dùng **X+ sang phải, Y+ hướng lên**.
  - Mọi `offset_x`, `knockback.x`, vận tốc chiêu thức định nghĩa theo hướng nhìn phải (`facing = +1`) và tự đảo dấu khi quay trái (`facing = -1`).
  - Lớp `Presentation` tự chuyển đổi trục Y sang hệ tọa độ render của engine (Godot Y-down).
- **Độ phân giải & Tỷ lệ màn hình Pixel Art:**
  - Độ phân giải ảo chuẩn: **480×270 (16:9)**, scale pixel-perfect / integer scaling.
  - **Tường biên sàn đấu cố định** theo `logical units` để đảm bảo công bằng tuyệt đối giữa PC (16:9) và Mobile (20:9); phần dư chiều ngang trên màn hình rộng chỉ hiển thị thêm cảnh nền/parallax.

---

## 1. DESIGN PILLARS & CONSTRAINTS (QUY TẮC BẮT BUỘC)

Các quy tắc sau phải được tuân thủ xuyên suốt quá trình code (AI Agent cần áp dụng nghiêm ngặt):

1. **PC-First, Mobile-Ready Controls:**
   - Giới hạn tối đa **6 nút hành động**: `Attack`, `Skill1`, `Skill2`, `Dash`, `Guard/Parry`, `Ultimate` + `Move/Jump`.
   - Không dùng tổ hợp phím phức tạp (như xoay cần nửa vòng).
   - UI HUD phải sử dụng **Safe Area**, đặt thanh máu/nộ ở mép trên, chừa trống 2 góc dưới cho nút cảm ứng khi port Mobile.
2. **Data-Driven & Plug-and-Play:**
   - **CẤM hard-code** chỉ số nhân vật, sát thương, frame data hoặc đường dẫn VFX vào script nhân vật.
   - Mọi nhân vật phải dùng chung 1 bộ Core Controller; khác biệt chỉ nằm ở file dữ liệu (`stats.json`, `moveset.json`, `projectiles.json`) và gói hiển thị (`visual_pack`, `vfx`, `sfx`).
3. **PvE vs PvP Stat Separation:**
   - Hệ thống dữ liệu phải tách riêng 2 nhánh thông số `pve` và `pvp` (sát thương, hồi chiêu, hitstun/blockstun, iframe, chỉ số cơ bản) để cân bằng độc lập.
4. **Deterministic-Friendly Combat Loop:**
   - Toàn bộ logic di chuyển, đếm frame chiêu thức, va chạm Hitbox/Hurtbox chạy ở **Fixed Timestep 60Hz** (`dt = 1/60s`), tách biệt khỏi lớp hiển thị.
   - Toàn bộ trạng thái trận đấu phải đóng gói được vào cấu trúc dữ liệu phẳng **`GameStateSnapshot`** (vị trí, vận tốc, HFSM, frame counter, cooldown, projectile pool, RNG seed, round timer) để phục vụ cả **Input Replay / Automated Test** lẫn **Rollback Netcode (Phase 4)**.

---

## 2. ARCHITECTURE OVERVIEW (KIẾN TRÚC HỆ THỐNG)

### 2.1. Core Engine Layer (Dùng chung cho mọi nhân vật)
- **`InputRouter`**: Chuẩn hóa đầu vào từ Keyboard, Gamepad, Touch UI, AI Bot và Network Packet về 1 cấu trúc lệnh mỗi tick (hỗ trợ đóng gói bitmask khi gửi mạng).
  - `moveX`, `moveY` được **quantize về `{-1, 0, 1}`** để tránh trôi analog làm lệch logic.
  - Tách rõ **`pressed`** (vừa nhấn trong tick này), **`held`** (đang giữ — dùng cho Guard, Variable Jump, Charge), và **`released`** (vừa nhả).
  - **Input Buffer (5 frame)** hoạt động cả trong lúc `hitstop` để không nuốt nút. **Thứ tự ưu tiên:** `Ultimate > Guard/Parry > Dash > Skill2 > Skill1 > Attack > Jump`.
  ```json
  {
    "tick": 1024,
    "moveX": 0,
    "moveY": 0,
    "pressed": {
      "jump": false,
      "attack": false,
      "skill1": false,
      "skill2": false,
      "dash": false,
      "guard": false,
      "ultimate": false
    },
    "held": {
      "jump": false,
      "guard": false
    },
    "released": {
      "jump": false,
      "guard": false
    }
  }
  ```
- **`CharacterMotor`**: Xử lý vật lý 2D bằng AABB custom (chạy, nhảy có Variable Jump Height, trọng lực riêng khi lên/rơi, Coyote Time, xuyên bục nhảy, tường biên cố định, áp dụng vận tốc cưỡng bức từ timeline chiêu thức).
- **`CombatHFSM` (Hierarchical Finite State Machine)**: Quản lý chặt chẽ chuyển đổi trạng thái:
  - `Locomotion`: `idle`, `run`, `jump_up`, `fall`
  - `Action`: `dash`, `atk_1`, `atk_2`, `atk_3`, `skill_1`, `skill_2`, `ult_cast`
  - `Defense`: `guard`, `blockstun`, `parry_window` (6 frame đầu khi bấm Guard; có recovery phạt nếu spam hụt), `parry_success`, `guard_break`
  - `Reaction`: `hitstun`, `air_hitstun` (juggle state có gravity scaling & hitstun decay để chống infinite air combo), `knockdown`, `getup` (kèm `wakeup_invuln_frames`), `defeat`
- **`CombatResolver`**:
  - Quản lý va chạm 3 lớp AABB: `Hitbox` (gây sát thương), `Hurtbox` (nhận sát thương, có thể đổi theo state/animation), `Pushbox` (chống đè nhân vật, tạm tắt khi bật cờ `ignore_pushbox`).
  - **Hitstop:** Đóng băng frame-tick của attacker & defender liên quan (3–7 frame); **Input Buffer vẫn tiếp tục ghi nhận input** trong lúc Hitstop.
  - **Clash:** 2 melee hitbox chạm nhau cùng tick → bật lùi cả 2 + hitstop 6 frame + hiệu ứng clash (có thể cancel sang `dash`/`guard`); chiêu có `clash_priority` cao hơn (vd Ultimate) thắng chiêu thấp hơn; đạn có thể clash với đạn hoặc bị Parry phản/triệt tiêu tùy cấu hình `projectiles.json`.
  - **Damage Scaling & Juggle Decay:** Giảm 10% sát thương mỗi hit combo (sàn 30%); tăng trọng lực +15% và giảm `hitstun_frames` khi đối thủ đang trong `air_hitstun`.
  - **Guard / Parry / Chip / Guard Break:** Xử lý dựa trên `is_unblockable`, `is_parryable`, `blockstun_frames`, `chip_damage`, `guard_damage`.
- **`FXManager` & `ObjectPool`**:
  - Quản lý Hitstop visuals, Camera Shake, Camera Zoom, Flash trắng khi trúng đòn, bóng mờ (Afterimage) khi Dash.
  - Bắt buộc dùng **Object Pooling** cho Projectile, VFX Particle và Damage Numbers để tối ưu cho Mobile.
- **`CutsceneManager`**:
  - Hỗ trợ thanh đen điện ảnh, hộp thoại ngắn, khóa input nhân vật, kích hoạt VFX/Camera/Super Freeze và chuyển mượt trực tiếp sang trạng thái chiến đấu.

### 2.2. Character Pack Layer (Cấu trúc thư mục khi Import nhân vật mới)
```text
/Assets/Characters/{character_id}/
├── stats.json            # Chỉ số cơ bản & hurtbox/pushbox (tách PvE / PvP)
├── moveset.json          # Chiêu thức dạng Frame Timeline Events (tách PvE / PvP)
├── projectiles.json      # Định nghĩa đạn / kiếm khí / vùng AoE
├── visual_pack/          # Sprite Sheet + Animation Mapping (tick duration mỗi frame)
├── vfx/                  # Prefab / Shader hiệu ứng riêng của nhân vật
└── sfx/                  # Âm thanh chiêu thức & giọng nói (nếu có)
```
- **Đồng bộ Animation (8–12 FPS) ↔ Logic (60Hz):** File metadata trong `visual_pack/` khai báo số logic tick cho từng frame sprite (tổng tick khớp với `total_frames` trong `moveset.json`), đảm bảo frame vung kiếm luôn khớp chính xác với frame xuất hiện Hitbox.

---

## 3. DATA SCHEMAS (MẪU DỮ LIỆU CHO AI CODE)

*Tất cả số thập phân trong JSON sẽ được Data Loader quy đổi sang Fixed-Point `int32` (×1000) khi nạp vào `CoreSimulation`.*

### 3.1. `stats.json` (Ví dụ: Nhân vật mẫu #1 - Kiếm Tu)
```json
{
  "character_id": "sword_cultivator_01",
  "display_name": "Thanh Vân Kiếm Tu",
  "pushbox": { "offset_x": 0.0, "offset_y": 0.75, "width": 0.8, "height": 1.5 },
  "default_hurtbox": { "offset_x": 0.0, "offset_y": 0.85, "width": 1.0, "height": 1.7 },
  "pve": {
    "max_hp": 1000,
    "max_qi": 100,
    "guard_max": 100,
    "move_speed": 6.5,
    "jump_force": 14.0,
    "dash_speed": 18.0,
    "dash_iframe_frames": 10,
    "parry_window_frames": 7,
    "wakeup_invuln_frames": 14,
    "damage_multiplier": 1.2
  },
  "pvp": {
    "max_hp": 1000,
    "max_qi": 100,
    "guard_max": 100,
    "move_speed": 6.0,
    "jump_force": 13.5,
    "dash_speed": 16.0,
    "dash_iframe_frames": 8,
    "parry_window_frames": 6,
    "wakeup_invuln_frames": 12,
    "damage_multiplier": 1.0
  }
}
```

### 3.2. `moveset.json` (Kiến trúc Frame Timeline Events)
```json
{
  "moves": [
    {
      "move_id": "atk_1",
      "anim_state": "atk_1",
      "usable_in": ["ground"],
      "total_frames": 19,
      "qi_cost": 0,
      "cooldown_frames": 0,
      "clash_priority": 1,
      "is_unblockable": false,
      "is_parryable": true,
      "cancel_rules": {
        "on_hit": { "window_start": 9, "into": ["atk_2", "dash", "skill_1", "skill_2", "ult_cast"] },
        "on_block": { "window_start": 10, "into": ["atk_2", "dash", "skill_1"] },
        "on_whiff": { "window_start": 14, "into": ["dash"] }
      },
      "pve": { "damage": 65, "qi_gain": 10, "hitstun_frames": 14, "blockstun_frames": 8, "hitstop_frames": 4, "chip_damage": 0, "guard_damage": 12 },
      "pvp": { "damage": 50, "qi_gain": 8, "hitstun_frames": 12, "blockstun_frames": 7, "hitstop_frames": 4, "chip_damage": 0, "guard_damage": 10 },
      "timeline_events": [
        { "type": "sfx", "frame": 3, "sfx_id": "sword_swing_light" },
        { "type": "vfx", "frame": 5, "vfx_id": "slash_arc_01", "offset_x": 0.9, "offset_y": 0.8 },
        {
          "type": "hitbox",
          "hit_id": 1,
          "start_frame": 5,
          "end_frame": 9,
          "box": { "offset_x": 1.2, "offset_y": 0.9, "width": 1.6, "height": 1.0 },
          "knockback": { "x": 3.0, "y": 0.5 },
          "launch": false
        }
      ]
    },
    {
      "move_id": "skill_1",
      "anim_state": "skill_1",
      "usable_in": ["ground", "air"],
      "total_frames": 26,
      "qi_cost": 25,
      "cooldown_frames": 180,
      "cancel_rules": {
        "on_whiff": { "window_start": 20, "into": ["dash"] }
      },
      "timeline_events": [
        { "type": "sfx", "frame": 6, "sfx_id": "sword_wave_cast" },
        { "type": "vfx", "frame": 10, "vfx_id": "qi_burst_01", "offset_x": 0.8, "offset_y": 0.9 },
        { "type": "spawn_projectile", "frame": 10, "projectile_id": "sword_wave_01", "offset_x": 1.0, "offset_y": 0.9 }
      ]
    },
    {
      "move_id": "skill_2",
      "anim_state": "skill_2",
      "usable_in": ["ground", "air"],
      "total_frames": 28,
      "qi_cost": 30,
      "cooldown_frames": 240,
      "clash_priority": 2,
      "is_unblockable": false,
      "is_parryable": true,
      "cancel_rules": {
        "on_hit": { "window_start": 16, "into": ["atk_1", "ult_cast"] },
        "on_block": { "window_start": 20, "into": ["dash"] }
      },
      "pve": { "damage": 120, "qi_gain": 0, "hitstun_frames": 18, "blockstun_frames": 10, "hitstop_frames": 5, "chip_damage": 12, "guard_damage": 20 },
      "pvp": { "damage": 90, "qi_gain": 0, "hitstun_frames": 15, "blockstun_frames": 9, "hitstop_frames": 5, "chip_damage": 8, "guard_damage": 18 },
      "timeline_events": [
        { "type": "flag", "flag": "iframe", "start_frame": 4, "end_frame": 16 },
        { "type": "flag", "flag": "ignore_pushbox", "start_frame": 4, "end_frame": 16 },
        { "type": "velocity", "start_frame": 4, "end_frame": 14, "vx": 18.0, "vy": 0.0, "override_gravity": true },
        { "type": "sfx", "frame": 4, "sfx_id": "sword_dash_through" },
        { "type": "vfx", "frame": 4, "vfx_id": "dash_streak_01", "offset_x": 0.0, "offset_y": 0.8 },
        {
          "type": "hitbox",
          "hit_id": 1,
          "start_frame": 5,
          "end_frame": 14,
          "box": { "offset_x": 0.5, "offset_y": 0.85, "width": 1.8, "height": 1.2 },
          "knockback": { "x": 4.5, "y": 2.0 },
          "launch": true
        }
      ]
    },
    {
      "move_id": "ult_cast",
      "anim_state": "ult_cast",
      "usable_in": ["ground", "air"],
      "total_frames": 54,
      "qi_cost": 100,
      "cooldown_frames": 0,
      "clash_priority": 5,
      "is_unblockable": false,
      "is_parryable": true,
      "cancel_rules": {},
      "timeline_events": [
        { "type": "flag", "flag": "iframe", "start_frame": 0, "end_frame": 32 },
        { "type": "super_freeze", "frame": 0, "duration_frames": 24, "cutscene_id": "ult_sword_rain_intro", "camera_zoom": 1.35 },
        { "type": "sfx", "frame": 1, "sfx_id": "ult_cast_voice" },
        { "type": "spawn_projectile", "frame": 26, "projectile_id": "sword_rain_pillar", "offset_x": 3.0, "offset_y": 6.0 },
        { "type": "spawn_projectile", "frame": 32, "projectile_id": "sword_rain_pillar", "offset_x": 4.5, "offset_y": 6.0 },
        { "type": "spawn_projectile", "frame": 38, "projectile_id": "sword_rain_pillar", "offset_x": 6.0, "offset_y": 6.0 }
      ]
    }
  ]
}
```

### 3.3. `projectiles.json` (Mẫu định nghĩa đạn / kiếm khí)
```json
{
  "projectiles": [
    {
      "projectile_id": "sword_wave_01",
      "hitbox": { "offset_x": 0.0, "offset_y": 0.0, "width": 1.1, "height": 1.4 },
      "speed": { "x": 14.0, "y": 0.0 },
      "lifetime_frames": 90,
      "pierce_count": 0,
      "destroy_on_wall": true,
      "clash_priority": 1,
      "is_unblockable": false,
      "is_parryable": true,
      "parry_reflects": true,
      "pve": { "damage": 140, "hitstun_frames": 16, "blockstun_frames": 10, "hitstop_frames": 5, "chip_damage": 15, "guard_damage": 18 },
      "pvp": { "damage": 100, "hitstun_frames": 14, "blockstun_frames": 8, "hitstop_frames": 5, "chip_damage": 10, "guard_damage": 15 },
      "knockback": { "x": 6.0, "y": 1.5 },
      "vfx_id": "sword_wave_vfx",
      "sfx_id": "sword_wave_hit"
    }
  ]
}
```

---

## 4. GOLDEN MASTER CHARACTER SPEC (NHÂN VẬT MẪU #1)

Nhân vật #1 (Kiếm Tu) phải bao phủ đủ 4 cơ chế cốt lõi để kiểm chứng toàn bộ Core Engine:
1. **Melee Combo (`atk_1` → `atk_2` → `atk_3`):** Kiểm chứng Hitbox cận chiến, Input Buffer (5 frame), Cancel Rules (`on_hit`/`on_block`/`on_whiff`), Hitstop.
2. **Projectile (`skill_1` - Phóng Kiếm Khí):** Kiểm chứng Object Pooling, `projectiles.json`, va chạm đạn-người, clash và phản đạn khi Parry.
3. **Gap Closer (`skill_2` - Lướt Chém Xuyên):** Kiểm chứng Timeline Event (`velocity`, `iframe`, `ignore_pushbox`) và Launcher (`air_hitstun`).
4. **Ultimate (`ult_cast` - Vạn Kiếm Quy Tông):** Kiểm chứng `super_freeze`, Camera Zoom, làm tối nền, Cutscene ngắn và chuỗi `spawn_projectile`.

### Bộ Animation Tối Thiểu (MVAS - ~60–75 Frames, chuẩn 48×48 hoặc 64×64px)
- **Locomotion:** `idle`, `run`, `jump_up`, `fall`, `dash`
- **Combat:** `atk_1`, `atk_2`, `atk_3`, `skill_1`, `skill_2`, `ult_cast`
- **Defense/Reaction:** `guard`, `blockstun`, `parry`, `hit`, `air_hit`, `knockdown`, `getup`
- **Result:** `victory`, `defeat`

*Lưu ý 2D Lighting cho MVP:* Ưu tiên **Rim Light / Additive VFX Glow / Sprite Lighting đơn giản** thay vì bắt buộc vẽ Normal Map thủ công cho toàn bộ 60–75 frame, tránh làm vỡ tiến độ Sprint 2.

---

## 5. SPRINT-BY-SPRINT IMPLEMENTATION PLAN

### SPRINT 1: Core Combat Greybox (Tuần 1 – 3)
*Mục tiêu: Hoàn thiện toàn bộ cơ chế chiến đấu bằng hình khối đơn giản (placeholder), chưa dùng pixel art.*
- [ ] Khởi tạo solution 2 lớp (`CoreSimulation` thuần C# + `Presentation` Godot 4) và vòng lặp Fixed Timestep 60Hz với Fixed-Point `int32`.
- [ ] Code `InputRouter` (Keyboard + Gamepad, quantize `moveX`/`moveY`, tách `pressed`/`held`/`released`, Input Buffer 5 frame, Priority).
- [ ] Code `CharacterMotor` (AABB custom, trọng lực lên/rơi, Variable Jump, Coyote Time, bục nhảy, tường biên cố định).
- [ ] Code `CombatHFSM` đầy đủ trạng thái (kèm `blockstun`, `guard_break`, `air_hitstun`, `wakeup_invuln_frames`).
- [ ] Code Data Loader + **JSON Hot-Reload (nhấn `F5` nạp lại `stats.json`, `moveset.json`, `projectiles.json` ngay trong lúc chạy)**.
- [ ] Code `CombatResolver` với Debug Box (Hitbox đỏ, Hurtbox xanh, Pushbox vàng), Clash, Damage Scaling, Juggle Decay.
- [ ] Cài đặt `GameStateSnapshot`, **Input Replay** và **Headless Determinism Test** (chạy 2 lần cùng chuỗi input phải ra cùng state hash).
- [ ] **Acceptance Criteria:** 2 khối vuông đánh nhau mượt mà (Local 2 người hoặc đánh Dummy), đủ combo 3 hit, bắn đạn, lướt xuyên người, đỡ/parry/clash, Ultimate, F5 hot-reload không lỗi và Headless Determinism Test pass 100%.

### SPRINT 2: Golden Master Visuals, VFX & Cutscene (Tuần 4 – 6)
*Mục tiêu: Biến hình khối thành Nhân vật #1 hoàn chỉnh với chất lượng Hi-bit Pixel.*
- [ ] Tích hợp bộ ~60–75 frame Pixel Art của Nhân vật #1 kèm metadata mapping số tick mỗi frame để khớp chính xác với logic 60Hz.
- [ ] Xây dựng Shader hỗ trợ: Hit Flash (nhấp nháy trắng), Palette Swap (đổi màu áo cho Mirror Match PvP), Rim Light & Bloom (không bắt buộc Normal Map ở MVP).
- [ ] Cài đặt `FXManager` & `ObjectPool` cho vệt chém, kiếm khí, tia sét, cột sáng Ultimate và Afterimage khi Dash.
- [ ] Xây dựng 1 sàn đấu chuẩn ở độ phân giải ảo 480×270 (có Parallax Background) và tích hợp `CutsceneManager` (mở đầu trận + Ultimate intro + chuyển cảnh mượt vào combat).
- [ ] Tích hợp Audio Manager (SFX đòn đánh random pitch 0.95–1.05, tiếng Parry, tiếng Clash, tiếng Ultimate, BGM).
- [ ] **Acceptance Criteria:** Chơi được 1 trận hoàn chỉnh có hình ảnh, hiệu ứng, cutscene và âm thanh đạt chuẩn demo để quay clip marketing.

### SPRINT 3: Core Game Loop, PvE AI & Mirror PvP (Tuần 7 – 9)
*Mục tiêu: Đóng gói thành một game hoàn chỉnh có đủ 2 chế độ PvE và PvP chỉ bằng Nhân vật #1.*
- [ ] Xây dựng **AI Controller** (FSM/Behavior Tree) kết nối qua `InputRouter`:
  - Có độ trễ phản xạ giả lập (150–300ms theo độ khó), không gian lận input-reading 0ms.
  - Hỗ trợ chế độ **Boss PvE** (tăng máu, đổi màu/hào quang, thêm Phase 2 cuồng nộ ở 50% HP kèm mini-cutscene).
- [ ] Xây dựng **Local PvP 1v1 (BO3, 90s/hiệp)**: 2 người cùng máy dùng chung Nhân vật #1 (khác màu nhờ Palette Swap).
- [ ] Xây dựng **Training Room**: Tự hồi máu/nộ, hiển thị tổng sát thương combo, frame advantage cơ bản, bật/tắt Debug Hitbox, Hot-Reload JSON (`F5`) và chế độ AI.
- [ ] Hoàn thiện UI Flow chuẩn **Safe Area**: Main Menu → Mode Select (PvE / Local PvP / Training) → Character Select → Battle HUD → Result Screen → Settings (Remap phím, Âm lượng, Mức VFX Low/High).
- [ ] **Acceptance Criteria:** Chơi xuyên suốt từ Menu → PvE Boss / PvP Local → Result → Rematch không lỗi crash.

### SPRINT 4: Pipeline Verification — Test "Character #1.5" (Tuần 10)
*Mục tiêu: Kiểm chứng khả năng mở rộng nhân vật trước khi sản xuất hàng loạt.*
- [ ] Tạo thư mục mới `/Assets/Characters/dark_sword_01/` (biến thể Hắc Kiếm Tu).
- [ ] Tạo `stats.json`, `moveset.json`, `projectiles.json` mới (đánh chậm hơn, sát thương lớn hơn, đổi VFX sang tông tím/sét) mà **không sửa bất kỳ file code nào trong Core Engine**.
- [ ] **Kiểm chứng hành vi Timeline khác biệt:** Ít nhất 1 chiêu phải dùng cấu trúc timeline mới (ví dụ đòn cận chiến **multi-hit** hoặc **bắn chuỗi đạn có độ trễ**) hoàn toàn bằng JSON.
- [ ] **Acceptance Criteria:** Nhân vật #1.5 xuất hiện ở màn hình chọn tướng và hoạt động trơn tru ở cả PvE lẫn PvP trong vòng < 2 giờ cấu hình.

---

## 6. POST-CORE ROADMAP (SAU KHI XONG SPRINT 4)

- **Phase 3 (Content Expansion):** Sản xuất thêm 3 nhân vật mới (Thể Tu, Pháp Tu, Ám Sát), sàn đấu thứ 2 và Tháp PvE 5 tầng.
- **Phase 4 (Online PvP & PC Launch):** Tận dụng `GameStateSnapshot` + `CoreSimulation` deterministic để tích hợp **Rollback Netcode** cho Online 1v1 Custom Room (mã phòng mời bạn qua Relay / Steam Networking), Playtest cân bằng riêng bảng `pvp`, ra mắt Demo Steam Next Fest và PC Launch.
- **Phase 5 (Mobile Port):** Bật lớp Touch UI trong `InputRouter` (Joystick trái + 6 nút phải tùy chỉnh vị trí/kích thước), thêm Auto-face nhẹ khi đánh thường, kiểm chứng tỷ lệ màn hình **20:9 với tường biên sàn đấu cố định**, profiling 60 FPS trên Android tầm trung (Texture Atlas, giảm Overdraw Shader) và phát hành Mobile.

# PROJECT PLAN & TECHNICAL SPECIFICATION (v3 — AI-Ready)
**Project Name:** [Tạm đặt: Xianxia 2D Pixel Combat]
**Genre:** 2D Hi-bit Pixel Action / Arena Combat (PvE + PvP)
**Theme:** Tiên hiệp / Huyền huyễn (Xianxia) — Đồ họa pixel sắc nét kết hợp 2D Lighting, Shader VFX hoành tráng và Cutscene ngắn.
**Target Platforms:** PC (Windows - Primary) → Mobile (Android/iOS - Port sau).
**Core Strategy:** **Golden Master Character** — Hoàn thiện 100% Core Game (Combat, PvE AI, Local PvP, UI, Cutscene) với **01 Nhân vật mẫu** duy nhất trên kiến trúc Data-Driven (Plug-and-Play), sau đó mới mở rộng thêm nhân vật mới mà không cần sửa code lõi.

---

## 0. TECH STACK, COORDINATE & DISPLAY CONVENTIONS

*Chốt mặc định trước khi vào Sprint 1A. Mọi AI Agent phải tuân thủ nghiêm ngặt quy tắc tách lớp này.*

- **Engine mặc định:** **Godot 4.3+ (C# / .NET 8)**
  - **`CoreSimulation`** (thư viện C# thuần, **không** tham chiếu `Godot.*`): chứa toàn bộ HFSM, vật lý AABB, hit resolution, projectile simulation, RNG seed. Chạy được Headless Unit Test độc lập.
  - **`Presentation`** (Godot 2D Nodes, Shaders, Audio, UI): thu thập input gửi vào `CoreSimulation`, sau đó chỉ đọc `GameStateSnapshot` và **Event Buffer** để render sprite, VFX, camera, âm thanh.
- **Giao tiếp `CoreSimulation` → `Presentation` (Event Bus thuần dữ liệu):**
  - Mỗi tick, `CoreSimulation` ghi các sự kiện phát sinh vào mảng cố định các **Event Struct** thuần dữ liệu (`HitEvent`, `BlockEvent`, `ParryEvent`, `ClashEvent`, `VfxEvent`, `SfxEvent`, `SuperFreezeEvent`).
  - `Presentation` chỉ tiêu thụ Event Buffer ở các tick hiển thị thực tế (**bỏ qua toàn bộ Event Buffer khi đang chạy Rollback re-simulation**).
- **Fixed-Point Math (`FixedInt`) & Determinism:**
  - File JSON viết số thập phân cho người đọc (`6.5`, `1.2`). Data Loader quy đổi sang struct **`FixedInt`** (`int32`, `SCALE = 1000`, `1.0 logical unit = 16px`).
  - **Chống tràn số (Overflow):** Mọi phép nhân/chia trung gian của `FixedInt` **bắt buộc ép kiểu lên `int64`** (ví dụ: `Mul(a, b) => new FixedInt((int)(((long)a.Raw * b.Raw) / 1000))`), làm tròn hướng về 0 (truncation toward zero) để đồng nhất mọi CPU.
  - **Đơn vị vật lý trong JSON:** Mọi vận tốc (`move_speed`, `jump_force`, `dash_speed`, `speed`, `vx`, `vy`, `knockback`) tính theo **`logical units / giây`**, mọi gia tốc (`gravity_up`, `gravity_down`, `gravity`) tính theo **`logical units / giây²`**, và được tích phân ở 60Hz (`÷ 60`) bằng `FixedInt` với phép tính trung gian `int64`.
  - **Cấm dùng Physics Engine tích hợp** (Godot Physics2D / Box2D) cho logic combat; dùng **AABB custom thuần logic**.
- **Hệ tọa độ:**
  - `CoreSimulation` dùng **X+ sang phải, Y+ hướng lên**, mặt sàn chuẩn tại `Y = 0`.
  - Mọi `offset_x`, `knockback.x`, vận tốc chiêu thức định nghĩa theo hướng nhìn phải (`facing = +1`) và tự đảo dấu khi quay trái (`facing = -1`).
  - **Quy ước gốc tọa độ hình chữ nhật & bục nhảy:**
    - Mọi hình chữ nhật (`pushbox`, `hurtbox`, `hitbox`) định nghĩa `offset_x`, `offset_y` theo **tâm (center)** hình chữ nhật, tính tương đối từ gốc nhân vật (chân chạm sàn `Y = 0`).
    - Bục nhảy (`platforms` trong `arena.json`) định nghĩa theo **`center_x`** (tâm theo trục X) và **`y`** (mặt trên của bục nhảy).
  - `Presentation` tự quy đổi sang hệ trục Y-down của Godot khi render.
- **Độ phân giải & Sàn đấu chuẩn:**
  - Độ phân giải ảo chuẩn: **480×270 (16:9)**, scale pixel-perfect (`30` logical units chiều ngang × `16.875` logical units chiều dọc).
  - **Tường biên sàn đấu cố định** theo `arena.json` để đảm bảo công bằng tuyệt đối giữa PC (16:9) và Mobile (20:9); phần dư chiều ngang trên màn hình rộng chỉ hiển thị thêm cảnh nền/parallax.
  - **Camera & Khoảng cách tối đa:** Khi `arena.json` rộng hơn viewport `30` units (ví dụ `[-18, 18]` = `36` units), camera pan ngang theo trung điểm 2 nhân vật và clamp trong biên sàn đấu; `CoreSimulation` đồng thời giới hạn khoảng cách ngang giữa 2 nhân vật theo `max_player_separation` trong `arena.json` để cả 2 luôn nằm trong khung hình.

---

## 1. DESIGN PILLARS & CONSTRAINTS (QUY TẮC BẮT BUỘC)

1. **PC-First, Mobile-Ready Controls:**
   - Giới hạn tối đa **6 nút hành động**: `Attack`, `Skill1`, `Skill2`, `Dash`, `Guard/Parry`, `Ultimate` + `Move/Jump`.
   - Không dùng tổ hợp phím phức tạp (xoay cần nửa vòng).
   - UI HUD dùng **Safe Area**, đặt thanh máu/nộ sát mép trên, chừa trống 2 góc dưới cho nút cảm ứng khi port Mobile.
2. **Data-Driven & Plug-and-Play:**
   - **CẤM hard-code** chỉ số nhân vật, sát thương, frame data, chuỗi combo (`atk_1 → atk_2`) hoặc đường dẫn VFX vào code lõi.
   - Mọi nhân vật dùng chung 1 Core Controller; khác biệt chỉ nằm ở thư mục dữ liệu (`stats.json`, `moveset.json`, `projectiles.json`, `anim_manifest.json`) và tài nguyên hiển thị.
3. **PvE vs PvP Stat Separation:**
   - Tách riêng 2 nhánh `pve` và `pvp` cho chỉ số cơ bản, sát thương, `qi_cost`, `cooldown_frames`, `hitstun/blockstun`, `iframe` để cân bằng độc lập.
4. **Zero-Allocation `GameStateSnapshot` & 60Hz Fixed Timestep:**
   - Logic combat chạy cố định **60Hz** (`dt = 1/60s`).
   - Toàn bộ chuỗi (`character_id`, `move_id`, `projectile_id`, `vfx_id`, `sfx_id`) được Data Loader ánh xạ sang **`ushort` ID** lúc nạp game.
   - `GameStateSnapshot` bắt buộc là **value-type (`struct`) kích thước cố định**, không dùng `string` hay `List<T>` (dùng mảng cố định, ví dụ tối đa `32` projectile active; trên .NET 8 / C# 12 ưu tiên **`[InlineArray(N)]`** cho mảng cố định trong `GameStateSnapshot` và Event Buffer để zero-allocation mà không cần `unsafe`) nhằm tránh phát sinh Garbage Collection (GC) khi chạy Rollback Netcode và giữ 60 FPS trên Android tầm trung.

---

## 2. ARCHITECTURE OVERVIEW (KIẾN TRÚC HỆ THỐNG)

### 2.1. Core Engine Layer (Dùng chung cho mọi nhân vật)
- **`InputRouter`**: Chuẩn hóa đầu vào từ Keyboard, Gamepad, Touch UI, AI Bot và Network Packet về 1 struct mỗi tick (hỗ trợ đóng gói bitmask).
  - `moveX`, `moveY` **quantize về `{-1, 0, 1}`** để tránh trôi analog.
  - Tách rõ **`pressed`**, **`held`** (Guard, Variable Jump), và **`released`**.
  - **Input Buffer (5 frame)** hoạt động cả trong `hitstop` và `super_freeze`. **Thứ tự ưu tiên:** `Ultimate > Guard/Parry > Dash > Skill2 > Skill1 > Attack > Jump`.
  ```json
  {
    "tick": 1024,
    "moveX": 0,
    "moveY": 0,
    "pressed": { "jump": false, "attack": false, "skill1": false, "skill2": false, "dash": false, "guard": false, "ultimate": false },
    "held": { "jump": false, "guard": false },
    "released": { "jump": false, "guard": false }
  }
  ```
- **`CharacterMotor`**: Vật lý 2D bằng AABB custom (chạy, Variable Jump Height, trọng lực lên/rơi riêng, Coyote Time, xuyên bục nhảy, tường biên cố định từ `arena.json`, vận tốc cưỡng bức từ timeline chiêu thức).
- **`CombatHFSM` (Hierarchical Finite State Machine)**:
  - `Locomotion`: `idle`, `run`, `jump_up`, `fall`
  - `Action`: điều khiển hoàn toàn bởi `moveset.json` thông qua `trigger_input` và `cancel_rules` (không hard-code nhánh combo):
    - Từ trạng thái neutral (`idle`, `run`, `jump_up`, `fall`), `CombatHFSM` chỉ chọn chiêu có `"is_chain_only": false` khớp `trigger_input` (nhờ vậy `atk_1` mở combo, còn `atk_2`/`atk_3` đặt `"is_chain_only": true`). Khi đang trong cửa sổ `cancel_rules`, engine lọc trong danh sách `cancel_rules.*.into` theo `trigger_input`.
    - `dash` là trạng thái built-in của `CombatHFSM` đọc thông số từ `stats.json` (có thể tham chiếu trực tiếp bằng chuỗi `"dash"` trong `cancel_rules.*.into`).
  - `Defense`: `guard`, `blockstun`, `parry_window` (6–7 frame đầu khi bấm Guard; có recovery phạt nếu spam hụt), `parry_success`, `guard_break`
  - `Reaction`: `hitstun`, `air_hitstun` (juggle state có gravity scaling & hitstun decay), `knockdown`, `getup` (kèm `wakeup_invuln_frames`), `defeat`
- **`CombatResolver`**:
  - **3 lớp AABB:** `Hitbox` (gây sát thương), `Hurtbox` (nhận sát thương), `Pushbox` (chống đè nhân vật, tạm tắt khi bật cờ `ignore_pushbox`).
  - **Chống đánh trùng nhiều tick (Hit Deduplication):**
    - **Melee `hitbox`:** Mỗi lần thi triển chiêu sinh ra một `move_instance_id` tăng dần. Mỗi mục tiêu lưu bitmask/mảng các `(move_instance_id, hit_id)` đã trúng để đảm bảo mỗi `hit_id` chỉ gây sát thương **đúng 1 lần** lên cùng mục tiêu (hỗ trợ chuẩn cả single-hit lẫn multi-hit).
    - **Projectile:** Mỗi `projectile_instance_id` theo dõi `last_hit_tick` riêng cho từng mục tiêu. Nếu `hit_interval_frames == 0`, đạn chỉ gây sát thương **đúng 1 lần**; nếu `hit_interval_frames > 0` (ví dụ `stationary_aoe`), đạn được phép gây sát thương lại sau mỗi `hit_interval_frames` tick.
  - **Quy tắc Guard (Cross-up Rule):** Vì game dùng nút `Guard` riêng (tối ưu cho cả PC và Mobile), **`Guard` chặn đòn 360 độ (cả 2 hướng)** để tránh gây ức chế khi bị lướt xuyên người (`skill_2`); chiều sâu phòng thủ nằm ở thanh `Guard Break`, `Chip Damage`, đòn `is_unblockable` và căn nhịp `Parry`.
  - **Quy tắc `super_freeze`:** Khi kích hoạt `super_freeze`, đóng băng **người tung chiêu, đối thủ, toàn bộ Projectile đang tồn tại, bộ đếm Cooldown và đồng hồ hiệp đấu (90s)** trong suốt `duration_frames` để phát cắt cảnh/Zoom/VFX (`Input Buffer` vẫn tiếp tục ghi nhận nút); sau khi hết `super_freeze`, logic tiếp tục chạy từ frame kế tiếp. Mọi chiêu Ultimate phải có tối thiểu **10–15 frame startup/telegraph sau khi hết `super_freeze`** trước khi Hitbox/Projectile gây sát thương để đảm bảo công bằng phản xạ trong PvP.
  - **Knockback & `ground_friction`:** Chỉ áp dụng `knockback.y` khi `launch == true` hoặc mục tiêu đang ở trên không (`!is_grounded`). Nếu mục tiêu đang đứng trên sàn và `launch == false`, chỉ áp dụng `knockback.x` và giảm tốc trượt theo `ground_friction` (khai báo trong `stats.json`).
  - **Parry phản đạn (`parry_reflects: true`):** Khi Parry thành công projectile có `parry_reflects: true`, bắt buộc **đổi `owner_id` sang người Parry, đảo dấu `vx`, reset `lifetime_frames` về giá trị gốc và xóa `last_hit_tick`** để viên đạn dội ngược gây được sát thương lại cho chủ cũ.
  - **Hitstop:** Đóng băng frame-tick của attacker & defender liên quan (3–7 frame); `Input Buffer` vẫn ghi nhận nút.
  - **Clash:** 2 melee hitbox chạm nhau cùng tick → bật lùi cả 2 + hitstop 6 frame + hiệu ứng clash (cho phép cancel sang `dash`/`guard`); `clash_priority` cao hơn thắng thấp hơn.
  - **Damage Scaling & Juggle Decay:** Giảm 10% sát thương mỗi hit combo (sàn 30%); tăng trọng lực +15% và giảm `hitstun_frames` khi đối thủ ở trạng thái `air_hitstun`.
- **`FXManager` & `ObjectPool` & `CutsceneManager` (Lớp `Presentation`):**
  - Chỉ đọc Event Buffer từ `CoreSimulation`.
  - Dùng **Object Pooling** cho toàn bộ Projectile VFX, Particle và Damage Numbers.

### 2.2. Character Pack Layer (Cấu trúc thư mục khi Import nhân vật mới)
```text
/Assets/Characters/{character_id}/
├── stats.json            # Chỉ số cơ bản & hurtbox/pushbox (tách PvE / PvP)
├── moveset.json          # Chiêu thức dạng Frame Timeline Events (tách PvE / PvP)
├── projectiles.json      # Định nghĩa đạn thẳng, đạn rơi & vùng AoE
├── anim_manifest.json    # Mapping sprite frame → logic tick (60Hz)
├── visual_pack/          # Sprite Sheet
├── vfx/                  # Prefab / Shader hiệu ứng riêng
└── sfx/                  # Âm thanh chiêu thức & giọng nói
```

---

## 3. DATA SCHEMAS (MẪU DỮ LIỆU CHO AI CODE)

*Tất cả số thập phân trong JSON được Data Loader quy đổi sang `FixedInt` (`×1000`) và mọi ID chuỗi được ánh xạ sang `ushort` khi nạp.*

### 3.1. `arena.json` (Thông số sàn đấu cố định)
```json
{
  "arena_id": "cloud_pavilion_01",
  "display_name": "Vân Đỉnh Luận Kiếm Đài",
  "bounds": { "left_x": -18.0, "right_x": 18.0, "floor_y": 0.0, "ceiling_y": 16.0 },
  "max_player_separation": 26.0,
  "spawn_points": {
    "p1": { "x": -5.0, "y": 0.0, "facing": 1 },
    "p2": { "x": 5.0, "y": 0.0, "facing": -1 }
  },
  "platforms": [
    { "center_x": -5.0, "y": 4.0, "width": 5.0, "one_way": true },
    { "center_x": 5.0, "y": 4.0, "width": 5.0, "one_way": true }
  ]
}
```

### 3.2. `stats.json` (Nhân vật mẫu #1 - Kiếm Tu)
```json
{
  "character_id": "sword_cultivator_01",
  "display_name": "Thanh Vân Kiếm Tu",
  "pushbox": { "offset_x": 0.0, "offset_y": 0.75, "width": 0.8, "height": 1.5 },
  "default_hurtbox": { "offset_x": 0.0, "offset_y": 0.85, "width": 1.0, "height": 1.7 },
  "pve": {
    "max_hp": 1000, "max_qi": 100, "guard_max": 100,
    "move_speed": 6.5, "jump_force": 14.0, "max_jumps": 2, "dash_speed": 18.0,
    "gravity_up": 32.0, "gravity_down": 48.0, "ground_friction": 35.0, "coyote_frames": 5,
    "dash_duration_frames": 12, "dash_cooldown_frames": 24, "dash_iframe_frames": 10,
    "parry_window_frames": 7, "parry_whiff_recovery_frames": 14,
    "guard_regen_per_sec": 15.0, "guard_break_stun_frames": 45,
    "wakeup_invuln_frames": 14, "damage_multiplier": 1.2
  },
  "pvp": {
    "max_hp": 1000, "max_qi": 100, "guard_max": 100,
    "move_speed": 6.0, "jump_force": 13.5, "max_jumps": 2, "dash_speed": 16.0,
    "gravity_up": 32.0, "gravity_down": 48.0, "ground_friction": 35.0, "coyote_frames": 5,
    "dash_duration_frames": 12, "dash_cooldown_frames": 30, "dash_iframe_frames": 8,
    "parry_window_frames": 6, "parry_whiff_recovery_frames": 16,
    "guard_regen_per_sec": 12.0, "guard_break_stun_frames": 40,
    "wakeup_invuln_frames": 12, "damage_multiplier": 1.0
  }
}
```

### 3.3. `moveset.json` (Frame Timeline Events + Data-Driven Combo + Multi-Hit Override)
```json
{
  "moves": [
    {
      "move_id": "atk_1",
      "anim_state": "atk_1",
      "trigger_input": "attack",
      "is_chain_only": false,
      "usable_in": ["ground"],
      "total_frames": 19,
      "clash_priority": 1,
      "is_unblockable": false,
      "is_parryable": true,
      "cancel_rules": {
        "on_hit": { "window_start": 9, "into": ["atk_2", "dash", "skill_1", "skill_2", "ult_cast"] },
        "on_block": { "window_start": 10, "into": ["atk_2", "dash", "skill_1"] },
        "on_whiff": { "window_start": 14, "into": ["dash"] }
      },
      "pve": { "qi_cost": 0, "cooldown_frames": 0, "damage": 65, "qi_gain": 10, "hitstun_frames": 14, "blockstun_frames": 8, "hitstop_frames": 4, "chip_damage": 0, "guard_damage": 12 },
      "pvp": { "qi_cost": 0, "cooldown_frames": 0, "damage": 50, "qi_gain": 8, "hitstun_frames": 12, "blockstun_frames": 7, "hitstop_frames": 4, "chip_damage": 0, "guard_damage": 10 },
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
          "launch": false,
          "override": null
        }
      ]
    },
    {
      "move_id": "air_atk_1",
      "anim_state": "air_atk_1",
      "trigger_input": "attack",
      "is_chain_only": false,
      "usable_in": ["air"],
      "total_frames": 16,
      "clash_priority": 1,
      "is_unblockable": false,
      "is_parryable": true,
      "cancel_rules": {
        "on_hit": { "window_start": 8, "into": ["dash", "skill_1", "skill_2", "ult_cast"] },
        "on_whiff": { "window_start": 12, "into": ["dash"] }
      },
      "pve": { "qi_cost": 0, "cooldown_frames": 0, "damage": 55, "qi_gain": 8, "hitstun_frames": 12, "blockstun_frames": 7, "hitstop_frames": 4, "chip_damage": 0, "guard_damage": 10 },
      "pvp": { "qi_cost": 0, "cooldown_frames": 0, "damage": 45, "qi_gain": 6, "hitstun_frames": 11, "blockstun_frames": 6, "hitstop_frames": 4, "chip_damage": 0, "guard_damage": 8 },
      "timeline_events": [
        { "type": "sfx", "frame": 2, "sfx_id": "sword_swing_light" },
        { "type": "vfx", "frame": 4, "vfx_id": "slash_arc_01", "offset_x": 0.9, "offset_y": 0.8 },
        {
          "type": "hitbox",
          "hit_id": 1,
          "start_frame": 4,
          "end_frame": 8,
          "box": { "offset_x": 1.1, "offset_y": 0.8, "width": 1.5, "height": 1.1 },
          "knockback": { "x": 2.5, "y": 1.5 },
          "launch": false,
          "override": null
        }
      ]
    },
    {
      "move_id": "skill_1",
      "anim_state": "skill_1",
      "trigger_input": "skill1",
      "usable_in": ["ground", "air"],
      "total_frames": 26,
      "cancel_rules": { "on_whiff": { "window_start": 20, "into": ["dash"] } },
      "pve": { "qi_cost": 20, "cooldown_frames": 150 },
      "pvp": { "qi_cost": 25, "cooldown_frames": 180 },
      "timeline_events": [
        { "type": "sfx", "frame": 6, "sfx_id": "sword_wave_cast" },
        { "type": "vfx", "frame": 10, "vfx_id": "qi_burst_01", "offset_x": 0.8, "offset_y": 0.9 },
        { "type": "spawn_projectile", "frame": 10, "projectile_id": "sword_wave_01", "offset_x": 1.0, "offset_y": 0.9 }
      ]
    },
    {
      "move_id": "skill_2",
      "anim_state": "skill_2",
      "trigger_input": "skill2",
      "usable_in": ["ground", "air"],
      "total_frames": 28,
      "clash_priority": 2,
      "is_unblockable": false,
      "is_parryable": true,
      "cancel_rules": {
        "on_hit": { "window_start": 16, "into": ["atk_1", "ult_cast"] },
        "on_block": { "window_start": 20, "into": ["dash"] }
      },
      "pve": { "qi_cost": 25, "cooldown_frames": 210, "damage": 120, "qi_gain": 0, "hitstun_frames": 18, "blockstun_frames": 10, "hitstop_frames": 5, "chip_damage": 12, "guard_damage": 20 },
      "pvp": { "qi_cost": 30, "cooldown_frames": 240, "damage": 90, "qi_gain": 0, "hitstun_frames": 15, "blockstun_frames": 9, "hitstop_frames": 5, "chip_damage": 8, "guard_damage": 18 },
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
      "trigger_input": "ultimate",
      "usable_in": ["ground", "air"],
      "total_frames": 48,
      "clash_priority": 5,
      "is_unblockable": false,
      "is_parryable": true,
      "cancel_rules": {},
      "pve": { "qi_cost": 100, "cooldown_frames": 0 },
      "pvp": { "qi_cost": 100, "cooldown_frames": 0 },
      "timeline_events": [
        { "type": "flag", "flag": "iframe", "start_frame": 0, "end_frame": 20 },
        { "type": "velocity", "start_frame": 0, "end_frame": 32, "vx": 0.0, "vy": 0.0, "override_gravity": true },
        { "type": "super_freeze", "frame": 1, "duration_frames": 24, "cutscene_id": "ult_sword_rain_intro", "camera_zoom": 1.35 },
        { "type": "sfx", "frame": 2, "sfx_id": "ult_cast_voice" },
        { "type": "spawn_projectile", "frame": 14, "projectile_id": "sword_rain_pillar", "spawn_anchor": "floor_below_caster", "offset_x": 3.0, "offset_y": 0.0 },
        { "type": "spawn_projectile", "frame": 20, "projectile_id": "sword_rain_pillar", "spawn_anchor": "floor_below_caster", "offset_x": 5.0, "offset_y": 0.0 },
        { "type": "spawn_projectile", "frame": 26, "projectile_id": "sword_rain_pillar", "spawn_anchor": "floor_below_caster", "offset_x": 7.0, "offset_y": 0.0 }
      ]
    }
  ]
}
```
*(Ghi chú: Giá trị mặc định của Data Loader — `is_chain_only` mặc định là `false` nếu không khai báo; `spawn_anchor` mặc định là `"caster"` nếu không khai báo (giá trị hợp lệ: `"caster"` | `"floor_below_caster"` — khi dùng `"floor_below_caster"`, `offset_y` tính từ mặt sàn `arena.bounds.floor_y`). Các đòn nối combo như `atk_2`, `atk_3` đặt `"is_chain_only": true` để từ neutral chỉ kích hoạt `atk_1`. Với `ult_cast`, sau khi `super_freeze` kết thúc ở frame 1, đối thủ có thêm `13` frame + `startup_frames` của `sword_rain_pillar` để quan sát vệt sáng báo hiệu và né/Parry công bằng. Với chiêu cận chiến multi-hit, chỉ cần thêm nhiều `hitbox` có `hit_id: 1, 2, 3...` và tách riêng nhánh cân bằng trong `override`: `override: { "pve": { "damage": 30, "hitstop_frames": 2 }, "pvp": { "damage": 22, "hitstop_frames": 2 } }`, hoặc dùng `damage_scale` theo nhánh `pve`/`pvp` đang chạy.)*

### 3.4. `projectiles.json` (Hỗ trợ cả Đạn thẳng & Cột sáng / AoE)
```json
{
  "projectiles": [
    {
      "projectile_id": "sword_wave_01",
      "behavior": "linear",
      "hitbox": { "offset_x": 0.0, "offset_y": 0.0, "width": 1.1, "height": 1.4 },
      "speed": { "x": 14.0, "y": 0.0 },
      "gravity": 0.0,
      "startup_frames": 0,
      "lifetime_frames": 90,
      "hit_interval_frames": 0,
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
    },
    {
      "projectile_id": "sword_rain_pillar",
      "behavior": "stationary_aoe",
      "hitbox": { "offset_x": 0.0, "offset_y": 3.0, "width": 1.8, "height": 6.0 },
      "speed": { "x": 0.0, "y": 0.0 },
      "gravity": 0.0,
      "startup_frames": 10,
      "lifetime_frames": 30,
      "hit_interval_frames": 8,
      "pierce_count": 99,
      "destroy_on_wall": false,
      "clash_priority": 5,
      "is_unblockable": false,
      "is_parryable": true,
      "parry_reflects": false,
      "pve": { "damage": 90, "hitstun_frames": 16, "blockstun_frames": 10, "hitstop_frames": 4, "chip_damage": 12, "guard_damage": 15 },
      "pvp": { "damage": 65, "hitstun_frames": 14, "blockstun_frames": 8, "hitstop_frames": 4, "chip_damage": 8, "guard_damage": 12 },
      "knockback": { "x": 2.0, "y": 4.0 },
      "telegraph_vfx_id": "pillar_warning_mark",
      "vfx_id": "gold_sword_pillar_vfx",
      "sfx_id": "pillar_impact"
    }
  ]
}
```

### 3.5. `anim_manifest.json` (Đồng bộ Sprite 8–12 FPS ↔ Logic 60Hz)
```json
{
  "sprite_sheet": "visual_pack/sword_cultivator_01.png",
  "frame_size": { "w": 64, "h": 64 },
  "animations": {
    "atk_1": {
      "loop": false,
      "frames": [
        { "index": 12, "ticks": 5 },
        { "index": 13, "ticks": 4 },
        { "index": 14, "ticks": 5 },
        { "index": 15, "ticks": 5 }
      ]
    }
  }
}
```
*(Tổng `ticks` của `atk_1` = `5 + 4 + 5 + 5 = 19`, khớp tuyệt đối với `total_frames: 19` trong `moveset.json`.)*

---

## 4. GOLDEN MASTER CHARACTER SPEC (NHÂN VẬT MẪU #1)

Nhân vật #1 (Kiếm Tu) bao phủ đủ 4 cơ chế cốt lõi:
1. **Melee Combo (`atk_1` → `atk_2` → `atk_3`):** Hitbox cận chiến, Input Buffer (5 frame), `cancel_rules`, Hitstop.
2. **Projectile (`skill_1` - Phóng Kiếm Khí):** Object Pooling, `linear` projectile, clash và phản đạn khi Parry.
3. **Gap Closer (`skill_2` - Lướt Chém Xuyên):** Timeline Event (`velocity`, `iframe`, `ignore_pushbox`), Launcher (`air_hitstun`).
4. **Ultimate (`ult_cast` - Vạn Kiếm Quy Tông):** `super_freeze`, Camera Zoom, làm tối nền, Cutscene ngắn và `stationary_aoe` pillar có `startup_frames` báo hiệu.

### Bộ Animation Tối Thiểu (MVAS - ~60–75 Frames, chuẩn 48×48 hoặc 64×64px)
- **Locomotion:** `idle`, `run`, `jump_up`, `fall`, `dash`
- **Combat:** `atk_1`, `atk_2`, `atk_3`, `air_atk_1`, `skill_1`, `skill_2`, `ult_cast`
- **Defense/Reaction:** `guard`, `blockstun`, `parry`, `hit`, `air_hit`, `knockdown`, `getup`
- **Result:** `victory`, `defeat`
- *Lưu ý 2D Lighting MVP:* Ưu tiên **Rim Light / Additive VFX Glow / Sprite Lighting đơn giản**, không bắt buộc vẽ Normal Map thủ công cho toàn bộ 60–75 frame.

---

## 5. SPRINT-BY-SPRINT IMPLEMENTATION PLAN

### SPRINT 1A: Foundation, Movement & Basic Melee Greybox (Tuần 1 – 2)
*Mục tiêu: Dựng khung kiến trúc 2 lớp sạch, di chuyển mượt và đánh combo cận chiến bằng hình khối.*
- [ ] Khởi tạo solution 2 lớp (`CoreSimulation` thuần C# + `Presentation` Godot 4.3+ C#), thiết lập `FixedInt` (`int32` scale 1000, trung gian `int64`).
- [ ] **Toolchain Sanity Check:** Build thử 1 bản trống (Hello World C#) export chạy được trên 1 máy Android thật để xác nhận pipeline Mobile thông suốt từ đầu.
- [ ] Code `InputRouter` (Keyboard + Gamepad, quantize `moveX/Y`, `pressed`/`held`/`released`, Input Buffer 5 frame, Priority).
- [ ] Code Data Loader đọc `arena.json`, `stats.json`, `moveset.json` (ánh xạ chuỗi sang `ushort` ID) + **JSON Hot-Reload (`F5`)**.
- [ ] Code `CharacterMotor` (AABB custom, trọng lực lên/rơi, Variable Jump, Coyote Time, bục nhảy `one_way`, tường biên cố định).
- [ ] Code `CombatHFSM` cơ bản + Melee Combo `atk_1 → atk_2 → atk_3` theo `trigger_input` & `cancel_rules`, hiển thị Debug Box (Hitbox đỏ, Hurtbox xanh, Pushbox vàng).
- [ ] **Acceptance Criteria:** 2 khối vuông chạy nhảy mượt, đánh combo 3 hit có hitstop/knockback, chống đánh trùng `hit_id`, bấm `F5` nạp lại JSON không crash.

### SPRINT 1B: Advanced Combat, Snapshot & Determinism (Tuần 3 – 4)
*Mục tiêu: Hoàn thiện toàn bộ cơ chế chiến đấu nâng cao và khóa chặt tính tất định (Determinism).*
- [ ] Code hệ thống Projectile (`linear` + `stationary_aoe` có `startup_frames` & `hit_interval_frames`) đọc từ `projectiles.json`.
- [ ] Code đầy đủ Defense & Reaction: Guard 360 độ, `blockstun`, `guard_break`, `parry_window` (kèm phản đạn), `Clash`, `air_hitstun` (Juggle Decay), `wakeup_invuln_frames`.
- [ ] Code `super_freeze` và toàn bộ 4 chiêu của Nhân vật #1 (`atk_1..3`, `skill_1`, `skill_2`, `ult_cast`).
- [ ] Đóng gói **Zero-Allocation `GameStateSnapshot`** (struct kích thước cố định) + Event Buffer thuần dữ liệu gửi sang `Presentation`.
- [ ] Viết **Input Replay** và **Headless Determinism Unit Test** (chạy 2 lần cùng chuỗi input 3000 tick phải ra cùng state hash 100%).
- [ ] **Acceptance Criteria:** Đầy đủ 4 cơ chế chiến đấu chạy mượt trên Greybox, không phát sinh GC trong vòng lặp 60Hz và Headless Determinism Test pass 100%.

### SPRINT 2: Golden Master Visuals, VFX & Cutscene (Tuần 5 – 7)
*Mục tiêu: Biến hình khối thành Nhân vật #1 hoàn chỉnh với chất lượng Hi-bit Pixel.*
- [ ] Tích hợp bộ ~60–75 frame Pixel Art của Nhân vật #1 + parser đọc `anim_manifest.json` đồng bộ chính xác với 60Hz.
- [ ] Xây dựng Shader hỗ trợ: Hit Flash, Palette Swap (đổi màu áo Mirror Match PvP), Rim Light & Bloom.
- [ ] Cài đặt `FXManager` & `ObjectPool` tiêu thụ Event Buffer cho vệt chém, kiếm khí, cột sáng Ultimate và Afterimage khi Dash.
- [ ] Xây dựng sàn đấu `cloud_pavilion_01` ở độ phân giải ảo 480×270 (Parallax Background) và `CutsceneManager` (mở đầu trận + Ultimate intro).
- [ ] Tích hợp Audio Manager (SFX đòn đánh random pitch 0.95–1.05, tiếng Parry, Clash, Ultimate, BGM).
- [ ] **Acceptance Criteria:** Chơi được 1 trận hoàn chỉnh có đồ họa, VFX, cutscene và âm thanh đạt chuẩn demo để quay clip marketing.

### SPRINT 3: Core Game Loop, PvE AI & Mirror PvP (Tuần 8 – 10)
*Mục tiêu: Đóng gói thành game hoàn chỉnh có đủ PvE và PvP chỉ bằng Nhân vật #1.*
- [ ] Xây dựng **AI Controller** (FSM/Behavior Tree) kết nối qua `InputRouter` (độ trễ phản xạ giả lập 150–300ms, không input-reading 0ms) + chế độ **Boss PvE** (Phase 2 cuồng nộ ở 50% HP kèm mini-cutscene).
- [ ] Xây dựng **Local PvP 1v1 (BO3, 90s/hiệp)** dùng chung Nhân vật #1 (khác màu nhờ Palette Swap).
- [ ] Xây dựng **Training Room** (tự hồi máu/nộ, tổng sát thương combo, frame advantage cơ bản, bật/tắt Debug Hitbox, Hot-Reload `F5`).
- [ ] Hoàn thiện UI Flow chuẩn **Safe Area**: Main Menu → Mode Select (PvE / Local PvP / Training) → Character Select → Battle HUD → Result Screen → Settings (Remap phím, Âm lượng, Mức VFX Low/High).
- [ ] **Acceptance Criteria:** Chơi xuyên suốt từ Menu → PvE Boss / PvP Local → Result → Rematch không lỗi crash.

### SPRINT 4: Pipeline Verification — Test "Character #1.5" (Tuần 11)
*Mục tiêu: Kiểm chứng khả năng mở rộng nhân vật trước khi sản xuất hàng loạt.*
- [ ] Tạo thư mục mới `/Assets/Characters/dark_sword_01/` (biến thể Hắc Kiếm Tu).
- [ ] Tạo `stats.json`, `moveset.json`, `projectiles.json`, `anim_manifest.json` mới mà **không sửa bất kỳ file code nào trong `CoreSimulation`**.
- [ ] **Kiểm chứng hành vi Timeline mới:** Ít nhất 1 chiêu cận chiến **multi-hit** (dùng nhiều `hit_id` + `override`) và 1 chiêu **bắn chuỗi đạn có độ trễ** cấu hình 100% bằng JSON.
- [ ] **Acceptance Criteria:** Nhân vật #1.5 xuất hiện ở màn hình chọn tướng và hoạt động trơn tru ở cả PvE lẫn PvP trong vòng < 2 giờ cấu hình.

---

## 6. POST-CORE ROADMAP (SAU KHI XONG SPRINT 4)

- **Phase 3 (Content Expansion):** Sản xuất thêm 3 nhân vật mới (Thể Tu, Pháp Tu, Ám Sát), sàn đấu thứ 2 và Tháp PvE 5 tầng.
- **Phase 4 (Online PvP & PC Launch):** Tận dụng `GameStateSnapshot` + `CoreSimulation` deterministic để tích hợp **Rollback Netcode** cho Online 1v1 Custom Room (mã phòng mời bạn qua Relay / Steam Networking), Playtest cân bằng riêng bảng `pvp`, ra mắt Demo Steam Next Fest và PC Launch.
- **Phase 5 (Mobile Port):** Bật lớp Touch UI trong `InputRouter` (Joystick trái + 6 nút phải tùy chỉnh vị trí/kích thước), thêm Auto-face nhẹ khi đánh thường, kiểm chứng tỷ lệ màn hình **20:9 với tường biên sàn đấu cố định**, profiling 60 FPS trên Android tầm trung (Texture Atlas, giảm Overdraw Shader) và phát hành Mobile.
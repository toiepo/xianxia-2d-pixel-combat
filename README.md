# Xianxia 2D Pixel Combat

Game hành động đối kháng 2D Hi-bit Pixel chủ đề Tiên hiệp / Huyền huyễn (PvE + PvP), phát triển theo chiến lược **Golden Master Character** và kiến trúc **Data-Driven**.

## Tech Stack (mặc định)

- **Engine:** Godot 4.3+ (C# / .NET 8)
- **Simulation:** `CoreSimulation` thuần C#, Fixed Timestep 60Hz, Fixed-Point `int32` (scale `1000` = `1.0` logical unit = `16px`), AABB custom (không dùng Physics Engine tích hợp)
- **Presentation:** `Presentation` (Godot 2D Nodes, Shaders, Audio, UI) độ phân giải ảo `480×270` (16:9)

## Cấu trúc thư mục

```text
xianxia-2d-pixel-combat/
├── docs/
│   └── plan.md                         # Kế hoạch dự án & đặc tả kỹ thuật (v3)
├── plans/
│   └── reports/                        # Báo cáo & ghi chú kỹ thuật
├── src/
│   ├── CoreSimulation/                 # Logic combat thuần C# (deterministic)
│   └── Presentation/                   # Layer hiển thị Godot 4 (render, shader, UI, audio)
├── tests/
│   └── CoreSimulation.Tests/           # Headless unit test & determinism test
└── Assets/
    ├── Characters/
    │   └── sword_cultivator_01/        # Nhân vật mẫu #1 (Golden Master - Kiếm Tu)
    │       ├── visual_pack/
    │       ├── vfx/
    │       └── sfx/
    ├── Stages/                         # Sàn đấu & parallax background
    └── Audio/                          # BGM & SFX dùng chung
```

## Tài liệu tham chiếu

- Xem toàn bộ kế hoạch, kiến trúc, data schemas và roadmap Sprint 1–4 tại [docs/plan.md](./docs/plan.md).

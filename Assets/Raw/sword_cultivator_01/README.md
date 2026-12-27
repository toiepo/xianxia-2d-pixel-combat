# Raw AI Sprite Grids — `sword_cultivator_01`

Đặt các file PNG lưới hành động sinh bởi AI vào thư mục này theo đúng quy chuẩn tại [docs/art-pipeline-character-01.md](../../../docs/art-pipeline-character-01.md).

- `master_ref.png` — ảnh chuẩn khóa thiết kế nhân vật (1:1, không pack vào Atlas).
- 22 file animation (`idle.png`, `run.png`, ..., `defeat.png`) — sau khi đủ file, chạy:

```powershell
powershell -ExecutionPolicy Bypass -File tools\PackCharacterAtlas.ps1
```

Script sẽ tự cắt lưới, xóa nền theo màu góc, căn chân về pivot `(64, 128)`, ghép thành `Assets/Characters/sword_cultivator_01/visual_pack/sword_cultivator_01.png` (`2048×2048`) và sinh lại `anim_manifest.json`.

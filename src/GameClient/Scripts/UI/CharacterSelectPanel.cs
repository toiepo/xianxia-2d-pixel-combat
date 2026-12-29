using CoreSimulation.Simulation;
using GameClient.Audio;
using GameClient.Session;
using Godot;

namespace GameClient.UI;

/// <summary>
/// Avatar-based Character Select panel entered from any game mode.
/// - PvPLocal (non-AI): both P1 and P2 pick independently (Mouse or Keyboard).
/// - vs AI / Training: P1 picks; CPU opponent is randomized on confirm.
/// - PvEBoss: P1 picks against locked Boss Huyết Kiếm Ma.
/// </summary>
public partial class CharacterSelectPanel : PanelContainer
{
    public event Action<string, string>? MatchConfirmed;
    public event Action? BackRequested;

    private readonly RandomNumberGenerator _rng = new();
    private readonly Dictionary<string, Texture2D?> _avatars = new();
    private readonly List<PanelContainer> _cardFrames = new();
    private readonly List<TextureRect> _cardPortraits = new();
    private readonly List<Label> _cardBadges = new();

    private BattleMode _mode = BattleMode.PvPLocal;
    private bool _vsAi;
    private string _aiDifficulty = "normal";
    private string _assetsRoot = "";

    private int _p1Idx;
    private int _p2Idx; // -1 = Random CPU opponent (allowed in vs AI / Training)
    private bool _p1Locked;
    private bool _p2Locked;

    private Label _modeTitle = null!;
    private Label _hintLabel = null!;
    private TextureRect _p1Portrait = null!;
    private Label _p1Name = null!;
    private Label _p1Tag = null!;
    private Label _p1Status = null!;
    private TextureRect _p2Portrait = null!;
    private Label _p2Name = null!;
    private Label _p2Tag = null!;
    private Label _p2Status = null!;
    private Button _backBtn = null!;

    private bool IsTwoPlayerPick => _mode == BattleMode.PvPLocal && !_vsAi;

    public override void _Ready()
    {
        _rng.Randomize();
        AddThemeStyleboxOverride("panel", MakeFrameBox(new Color(0.05f, 0.08f, 0.12f, 0.92f), new Color(0.72f, 0.60f, 0.30f, 0.90f)));
        CustomMinimumSize = new Vector2(360, 0);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 6);
        AddChild(root);

        _modeTitle = new Label { Text = "CHỌN NHÂN VẬT", HorizontalAlignment = HorizontalAlignment.Center };
        _modeTitle.AddThemeFontSizeOverride("font_size", 11);
        _modeTitle.AddThemeColorOverride("font_color", new Color(0.90f, 0.80f, 0.42f));
        root.AddChild(_modeTitle);

        var body = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        body.AddThemeConstantOverride("separation", 8);
        root.AddChild(body);

        // Left: P1 preview
        (_p1Portrait, _p1Name, _p1Tag, _p1Status) = BuildPreviewSide(body, "P1", new Color(0.32f, 0.86f, 0.92f));

        // Center: Avatar grid
        var gridWrap = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        gridWrap.AddThemeConstantOverride("separation", 4);
        body.AddChild(gridWrap);

        var grid = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        grid.AddThemeConstantOverride("separation", 6);
        gridWrap.AddChild(grid);

        for (int i = 0; i < CharacterRoster.Playable.Length; i++)
        {
            int capturedIdx = i;
            var entry = CharacterRoster.Playable[i];
            var frame = new PanelContainer { CustomMinimumSize = new Vector2(56, 62), MouseFilter = MouseFilterEnum.Stop };
            frame.AddThemeStyleboxOverride("panel", MakeFrameBox(new Color(0.08f, 0.12f, 0.18f, 0.92f), new Color(0.36f, 0.46f, 0.56f, 0.85f)));
            frame.GuiInput += ev => OnCardGuiInput(capturedIdx, ev);

            var cv = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
            cv.AddThemeConstantOverride("separation", 1);
            frame.AddChild(cv);

            var texRect = new TextureRect
            {
                CustomMinimumSize = new Vector2(44, 44),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = TextureFilterEnum.Nearest,
                MouseFilter = MouseFilterEnum.Ignore
            };
            texRect.Name = "Portrait";
            cv.AddChild(texRect);

            var badge = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
            badge.AddThemeFontSizeOverride("font_size", 7);
            cv.AddChild(badge);

            grid.AddChild(frame);
            _cardFrames.Add(frame);
            _cardPortraits.Add(texRect);
            _cardBadges.Add(badge);
        }

        // Right: P2 / CPU / Boss preview
        (_p2Portrait, _p2Name, _p2Tag, _p2Status) = BuildPreviewSide(body, "ĐỐI THỦ", new Color(0.90f, 0.42f, 0.42f));

        _hintLabel = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center };
        _hintLabel.AddThemeFontSizeOverride("font_size", 7);
        _hintLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.84f, 0.88f));
        root.AddChild(_hintLabel);

        var footer = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        root.AddChild(footer);
        _backBtn = new Button { Text = "Quay lại (Esc)", CustomMinimumSize = new Vector2(100, 18), FocusMode = FocusModeEnum.None };
        _backBtn.AddThemeFontSizeOverride("font_size", 8);
        _backBtn.Pressed += () =>
        {
            AudioManager.GetOrCreateFallback().PlayUiCancel();
            BackRequested?.Invoke();
        };
        footer.AddChild(_backBtn);
    }

    public void InitializeAssets(string assetsRoot)
    {
        _assetsRoot = assetsRoot;
        _avatars.Clear();
        foreach (var entry in CharacterRoster.Playable)
            _avatars[entry.Id] = CharacterRoster.LoadAvatar(assetsRoot, entry.AvatarRelPath);
        _avatars[CharacterRoster.Boss.Id] = CharacterRoster.LoadAvatar(assetsRoot, CharacterRoster.Boss.AvatarRelPath);

        for (int i = 0; i < CharacterRoster.Playable.Length && i < _cardPortraits.Count; i++)
            _cardPortraits[i].Texture = _avatars.GetValueOrDefault(CharacterRoster.Playable[i].Id);
    }

    public void Open(BattleMode mode, bool vsAi, string aiDifficulty)
    {
        _mode = mode;
        _vsAi = vsAi;
        _aiDifficulty = aiDifficulty;
        var cfg = GameSessionConfig.GetOrCreateFallback();
        _p1Idx = FindIndex(cfg.P1CharacterId);
        _p2Idx = IsTwoPlayerPick ? FindIndex(cfg.P2CharacterId) : -1;
        _p1Locked = false;
        _p2Locked = false;

        _modeTitle.Text = mode switch
        {
            BattleMode.PvEBoss => "ĐẤU BOSS — CHỌN NHÂN VẬT",
            BattleMode.Training => "PHÒNG TẬP — CHỌN NHÂN VẬT",
            _ when vsAi => $"ĐẤU MÁY ({aiDifficulty.ToUpperInvariant()}) — CHỌN NHÂN VẬT",
            _ => "ĐỐI KHÁNG 2 NGƯỜI — CHỌN NHÂN VẬT"
        };
        _hintLabel.Text = IsTwoPlayerPick
            ? "P1: A/D + J/Space | P2: ←/→ + KP1/Enter | Chuột: P1 → P2 | Esc: Lùi"
            : (mode == BattleMode.PvEBoss
                ? "P1: A/D hoặc Chuột để chọn • J/Space/Enter xác nhận • Esc: Quay lại"
                : "P1: A/D hoặc ←/→ / Chuột để chọn • Đối thủ Máy: Ngẫu nhiên • J/Space/Enter xác nhận");

        Visible = true;
        RefreshVisuals();
    }

    public void HandleKey(Key keycode)
    {
        if (!Visible) return;
        var audio = AudioManager.GetOrCreateFallback();
        int count = CharacterRoster.Playable.Length;

        if (keycode == Key.Escape)
        {
            audio.PlayUiCancel();
            if (IsTwoPlayerPick && _p2Locked) { _p2Locked = false; RefreshVisuals(); return; }
            if (_p1Locked) { _p1Locked = false; RefreshVisuals(); return; }
            BackRequested?.Invoke();
            return;
        }

        // P1 navigation
        if (!_p1Locked && keycode is Key.A or Key.D)
        {
            int next = (_p1Idx + (keycode == Key.A ? -1 : 1) + count) % count;
            if (next != _p1Idx) { _p1Idx = next; audio.PlayUiMove(); RefreshVisuals(); }
            return;
        }

        // P2 navigation (Local PvP only). In single-player modes (vs AI / Training / Boss), Left/Right also move P1.
        if (keycode is Key.Left or Key.Right)
        {
            int dir = keycode == Key.Left ? -1 : 1;
            if (IsTwoPlayerPick)
            {
                if (!_p2Locked)
                {
                    int next = (_p2Idx + dir + count) % count;
                    if (next != _p2Idx) { _p2Idx = next; audio.PlayUiMove(); RefreshVisuals(); }
                }
            }
            else if (!_p1Locked)
            {
                int next = (_p1Idx + dir + count) % count;
                if (next != _p1Idx) { _p1Idx = next; audio.PlayUiMove(); RefreshVisuals(); }
            }
            return;
        }

        if (keycode is Key.J or Key.Space)
        {
            ConfirmP1();
            return;
        }
        if (keycode == Key.Kp1 && IsTwoPlayerPick)
        {
            ConfirmP2();
            return;
        }
        if (keycode == Key.Enter)
        {
            if (!_p1Locked) ConfirmP1();
            else if (IsTwoPlayerPick && !_p2Locked) ConfirmP2();
        }
    }

    private void OnCardGuiInput(int idx, InputEvent ev)
    {
        if (ev is not InputEventMouseButton mb || !mb.Pressed || mb.ButtonIndex != MouseButton.Left) return;
        var audio = AudioManager.GetOrCreateFallback();

        if (!_p1Locked)
        {
            if (_p1Idx != idx) { _p1Idx = idx; audio.PlayUiMove(); }
            ConfirmP1();
        }
        else if (IsTwoPlayerPick && !_p2Locked)
        {
            if (_p2Idx != idx) { _p2Idx = idx; audio.PlayUiMove(); }
            ConfirmP2();
        }
    }

    private void ConfirmP1()
    {
        if (_p1Locked) return;
        AudioManager.GetOrCreateFallback().PlayUiConfirm();
        _p1Locked = true;
        RefreshVisuals();

        if (!IsTwoPlayerPick)
        {
            var cfg = GameSessionConfig.GetOrCreateFallback();
            string p1Id = CharacterRoster.Playable[_p1Idx].Id;
            if (_mode == BattleMode.PvEBoss)
            {
                cfg.RandomizeP2 = false;
                MatchConfirmed?.Invoke(p1Id, "sword_cultivator_01");
            }
            else
            {
                cfg.RandomizeP2 = true;
                _rng.Randomize();
                string p2Id = CharacterRoster.PickRandomId(_rng);
                MatchConfirmed?.Invoke(p1Id, p2Id);
            }
        }
    }

    private void ConfirmP2()
    {
        if (_p2Locked) return;
        AudioManager.GetOrCreateFallback().PlayUiConfirm();
        _p2Locked = true;
        RefreshVisuals();

        if (_p1Locked)
        {
            GameSessionConfig.GetOrCreateFallback().RandomizeP2 = false;
            MatchConfirmed?.Invoke(CharacterRoster.Playable[_p1Idx].Id, CharacterRoster.Playable[_p2Idx].Id);
        }
    }

    private void RefreshVisuals()
    {
        var p1 = CharacterRoster.Playable[_p1Idx];
        _p1Portrait.Texture = _avatars.GetValueOrDefault(p1.Id);
        _p1Name.Text = p1.DisplayName;
        _p1Name.AddThemeColorOverride("font_color", p1.AccentColor);
        _p1Tag.Text = p1.ShortTag;
        _p1Status.Text = _p1Locked ? "✓ ĐÃ CHỌN" : "Đang chọn...";
        _p1Status.AddThemeColorOverride("font_color", _p1Locked ? new Color(0.35f, 0.90f, 0.52f) : new Color(0.75f, 0.85f, 0.90f));

        if (_mode == BattleMode.PvEBoss)
        {
            var boss = CharacterRoster.Boss;
            _p2Portrait.Texture = _avatars.GetValueOrDefault(boss.Id);
            _p2Name.Text = boss.DisplayName;
            _p2Name.AddThemeColorOverride("font_color", boss.AccentColor);
            _p2Tag.Text = boss.ShortTag;
            _p2Status.Text = "CỐ ĐỊNH";
            _p2Status.AddThemeColorOverride("font_color", boss.AccentColor);
        }
        else if (!IsTwoPlayerPick && _p2Idx < 0)
        {
            _p2Portrait.Texture = null;
            _p2Name.Text = "NGẪU NHIÊN";
            _p2Name.AddThemeColorOverride("font_color", new Color(0.88f, 0.72f, 0.40f));
            _p2Tag.Text = _mode == BattleMode.Training ? "Mộc nhân AI" : "Đối thủ Máy";
            _p2Status.Text = "Tự chọn khi vào trận";
            _p2Status.AddThemeColorOverride("font_color", new Color(0.75f, 0.80f, 0.86f));
        }
        else if (!IsTwoPlayerPick)
        {
            var p2 = CharacterRoster.Playable[_p2Idx];
            _p2Portrait.Texture = _avatars.GetValueOrDefault(p2.Id);
            _p2Name.Text = p2.DisplayName;
            _p2Name.AddThemeColorOverride("font_color", p2.AccentColor);
            _p2Tag.Text = _mode == BattleMode.Training ? "Mộc nhân chỉ định" : "Đối thủ chỉ định";
            _p2Status.Text = "←/→ để đổi (hoặc Random)";
            _p2Status.AddThemeColorOverride("font_color", new Color(0.75f, 0.85f, 0.90f));
        }
        else
        {
            var p2 = CharacterRoster.Playable[_p2Idx];
            _p2Portrait.Texture = _avatars.GetValueOrDefault(p2.Id);
            _p2Name.Text = p2.DisplayName;
            _p2Name.AddThemeColorOverride("font_color", new Color(0.92f, 0.48f, 0.46f));
            _p2Tag.Text = p2.ShortTag;
            _p2Status.Text = _p2Locked ? "✓ ĐÃ CHỌN" : "Đang chọn...";
            _p2Status.AddThemeColorOverride("font_color", _p2Locked ? new Color(0.35f, 0.90f, 0.52f) : new Color(0.88f, 0.65f, 0.62f));
        }

        for (int i = 0; i < _cardFrames.Count; i++)
        {
            bool isP1 = i == _p1Idx;
            bool isP2 = _mode != BattleMode.PvEBoss && i == _p2Idx;
            Color border = isP1 && isP2 ? new Color(0.92f, 0.78f, 0.34f)
                : isP1 ? new Color(0.28f, 0.86f, 0.92f)
                : isP2 ? new Color(0.90f, 0.38f, 0.38f)
                : new Color(0.32f, 0.42f, 0.52f, 0.80f);
            _cardFrames[i].AddThemeStyleboxOverride("panel", MakeFrameBox(new Color(0.08f, 0.12f, 0.18f, 0.92f), border));
            _cardBadges[i].Text = isP1 && isP2 ? "P1 / P2" : isP1 ? "P1" : isP2 ? (IsTwoPlayerPick ? "P2" : "CPU") : CharacterRoster.Playable[i].ShortTag.Split('•')[0].Trim();
            _cardBadges[i].AddThemeColorOverride("font_color", border);
        }
    }

    private static (TextureRect Portrait, Label Name, Label Tag, Label Status) BuildPreviewSide(HBoxContainer parent, string header, Color accent)
    {
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(102, 0), Alignment = BoxContainer.AlignmentMode.Center };
        box.AddThemeConstantOverride("separation", 2);
        parent.AddChild(box);

        var hdr = new Label { Text = header, HorizontalAlignment = HorizontalAlignment.Center };
        hdr.AddThemeFontSizeOverride("font_size", 7);
        hdr.AddThemeColorOverride("font_color", accent);
        box.AddChild(hdr);

        var portrait = new TextureRect
        {
            CustomMinimumSize = new Vector2(48, 48),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest
        };
        var pCenter = new CenterContainer();
        pCenter.AddChild(portrait);
        box.AddChild(pCenter);

        var name = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center };
        name.AddThemeFontSizeOverride("font_size", 8);
        box.AddChild(name);

        var tag = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center };
        tag.AddThemeFontSizeOverride("font_size", 6);
        tag.AddThemeColorOverride("font_color", new Color(0.72f, 0.78f, 0.84f));
        box.AddChild(tag);

        var status = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center };
        status.AddThemeFontSizeOverride("font_size", 7);
        box.AddChild(status);

        return (portrait, name, tag, status);
    }

    private static int FindIndex(string id)
    {
        for (int i = 0; i < CharacterRoster.Playable.Length; i++)
            if (string.Equals(CharacterRoster.Playable[i].Id, id, StringComparison.OrdinalIgnoreCase))
                return i;
        return 0;
    }

    private static StyleBoxFlat MakeFrameBox(Color bg, Color border) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        ContentMarginLeft = 6,
        ContentMarginRight = 6,
        ContentMarginTop = 5,
        ContentMarginBottom = 5
    };
}

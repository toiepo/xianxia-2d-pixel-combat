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
    public event Action<string, string, string>? MatchConfirmed;
    public event Action? BackRequested;

    private readonly RandomNumberGenerator _rng = new();
    private readonly Dictionary<string, Texture2D?> _avatars = new();
    private readonly Dictionary<string, Texture2D?> _stageThumbs = new();
    private readonly List<PanelContainer> _cardFrames = new();
    private readonly List<TextureRect> _cardPortraits = new();
    private readonly List<Label> _cardBadges = new();

    private BattleMode _mode = BattleMode.PvPLocal;
    private bool _vsAi;
    private string _aiDifficulty = "normal";
    private string _assetsRoot = "";

    private int _p1Idx;
    private int _p2Idx; // -1 = Random CPU opponent (allowed in vs AI / Training)
    private int _stageIdx; // -1 = Random Stage
    private bool _p1Locked;
    private bool _p2Locked;

    private Label _modeTitle = null!;
    private Label _hintLabel = null!;
    private TextureRect _p1Portrait = null!;
    private Label _p1Name = null!;
    private Label _p1Tag = null!;
    private Label _p1Status = null!;
    private ColorRect[] _p1StatFills = null!;
    private Label _p2Header = null!;
    private TextureRect _p2Portrait = null!;
    private Label _p2Name = null!;
    private Label _p2Tag = null!;
    private Label _p2Status = null!;
    private ColorRect[] _p2StatFills = null!;
    private PanelContainer _stageThumbFrame = null!;
    private TextureRect _stageThumb = null!;
    private Label _stageRandomMark = null!;
    private Label _stageName = null!;
    private Label _stageLayout = null!;
    private Button _backBtn = null!;

    private bool IsTwoPlayerPick => _mode == BattleMode.PvPLocal && !_vsAi;

    public override void _Ready()
    {
        _rng.Randomize();
        AddThemeStyleboxOverride("panel", MakeFrameBox(new Color(0.05f, 0.08f, 0.12f, 0.92f), new Color(0.72f, 0.60f, 0.30f, 0.90f)));
        CustomMinimumSize = new Vector2(410, 0);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 5);
        AddChild(root);

        _modeTitle = new Label { Text = "CHARACTER SELECT", HorizontalAlignment = HorizontalAlignment.Center };
        _modeTitle.AddThemeFontSizeOverride("font_size", 11);
        _modeTitle.AddThemeColorOverride("font_color", new Color(0.90f, 0.80f, 0.42f));
        root.AddChild(_modeTitle);

        var body = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        body.AddThemeConstantOverride("separation", 8);
        root.AddChild(body);

        // Left: P1 preview
        (_, _p1Portrait, _p1Name, _p1Tag, _p1Status, _p1StatFills) = BuildPreviewSide(body, "PLAYER 1", new Color(0.32f, 0.86f, 0.92f));

        // Center: 2x2 Portrait Grid (cohesive 4-fighter layout fitting 480x270)
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 5);
        grid.AddThemeConstantOverride("v_separation", 5);
        body.AddChild(grid);

        for (int i = 0; i < CharacterRoster.Playable.Length; i++)
        {
            int capturedIdx = i;
            var frame = new PanelContainer { CustomMinimumSize = new Vector2(54, 52), MouseFilter = MouseFilterEnum.Stop };
            frame.AddThemeStyleboxOverride("panel", MakeFrameBox(new Color(0.08f, 0.12f, 0.18f, 0.92f), new Color(0.36f, 0.46f, 0.56f, 0.85f)));
            frame.GuiInput += ev => OnCardGuiInput(capturedIdx, ev);

            var cv = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
            cv.AddThemeConstantOverride("separation", 1);
            frame.AddChild(cv);

            var texRect = new TextureRect
            {
                CustomMinimumSize = new Vector2(36, 36),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = TextureFilterEnum.Nearest,
                MouseFilter = MouseFilterEnum.Ignore
            };
            texRect.Name = "Portrait";
            cv.AddChild(texRect);

            var badge = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
            badge.AddThemeFontSizeOverride("font_size", 6);
            cv.AddChild(badge);

            grid.AddChild(frame);
            _cardFrames.Add(frame);
            _cardPortraits.Add(texRect);
            _cardBadges.Add(badge);
        }

        // Right: P2 / CPU / Boss preview
        (_p2Header, _p2Portrait, _p2Name, _p2Tag, _p2Status, _p2StatFills) = BuildPreviewSide(body, "PLAYER 2", new Color(0.90f, 0.42f, 0.42f));

        BuildStageSelector(root);

        _hintLabel = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center };
        _hintLabel.AddThemeFontSizeOverride("font_size", 7);
        _hintLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.84f, 0.88f));
        root.AddChild(_hintLabel);

        var footer = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        root.AddChild(footer);
        _backBtn = new Button { Text = "Back (Esc)", CustomMinimumSize = new Vector2(100, 18), FocusMode = FocusModeEnum.None };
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
            _avatars[entry.Id] = CharacterRoster.LoadPortraitOrIdleCrop(assetsRoot, entry);
        _avatars[CharacterRoster.Boss.Id] = CharacterRoster.LoadAvatar(assetsRoot, CharacterRoster.Boss.AvatarRelPath);

        for (int i = 0; i < CharacterRoster.Playable.Length && i < _cardPortraits.Count; i++)
            _cardPortraits[i].Texture = _avatars.GetValueOrDefault(CharacterRoster.Playable[i].Id);

        _stageThumbs.Clear();
        foreach (var st in StageRoster.All)
            _stageThumbs[st.Id] = StageRoster.LoadThumb(assetsRoot, st.ThumbRelPath);
    }

    public void Open(BattleMode mode, bool vsAi, string aiDifficulty)
    {
        _mode = mode;
        _vsAi = vsAi;
        _aiDifficulty = aiDifficulty;
        var cfg = GameSessionConfig.GetOrCreateFallback();
        _p1Idx = FindIndex(cfg.P1CharacterId);
        _p2Idx = IsTwoPlayerPick ? FindIndex(cfg.P2CharacterId) : -1;
        _stageIdx = mode == BattleMode.PvEBoss
            ? StageRoster.FindIndex("sword_tomb_01")
            : (cfg.RandomizeStage ? -1 : StageRoster.FindIndex(cfg.StageId));
        _p1Locked = false;
        _p2Locked = false;

        _modeTitle.Text = mode switch
        {
            BattleMode.PvEBoss => "CHARACTER SELECT • BOSS",
            BattleMode.Training => "CHARACTER SELECT • TRAINING",
            _ when vsAi => $"CHARACTER SELECT • CPU ({aiDifficulty.ToUpperInvariant()})",
            _ => "CHARACTER SELECT • LOCAL VS"
        };
        _p2Header.Text = mode == BattleMode.PvEBoss ? "BOSS" : (IsTwoPlayerPick ? "PLAYER 2" : "CPU");
        _hintLabel.Text = IsTwoPlayerPick
            ? "P1: A/D+J | P2: ←/→+KP1 | Q/E: Stage | R: Random | Esc: Back"
            : "A/D or ←/→: Fighter | Q/E: Stage | R: Random | J/Enter: Start";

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
        if (keycode is Key.Q or Key.E)
        {
            CycleStage(keycode == Key.Q ? -1 : 1);
            return;
        }
        if (keycode == Key.R)
        {
            SelectRandomStage();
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
            string stageId = ResolveSelectedStageId(cfg);
            if (_mode == BattleMode.PvEBoss)
            {
                cfg.RandomizeP2 = false;
                MatchConfirmed?.Invoke(p1Id, "sword_cultivator_01", stageId);
            }
            else
            {
                cfg.RandomizeP2 = true;
                _rng.Randomize();
                string p2Id = CharacterRoster.PickRandomId(_rng);
                MatchConfirmed?.Invoke(p1Id, p2Id, stageId);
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
            var cfg = GameSessionConfig.GetOrCreateFallback();
            cfg.RandomizeP2 = false;
            string stageId = ResolveSelectedStageId(cfg);
            MatchConfirmed?.Invoke(CharacterRoster.Playable[_p1Idx].Id, CharacterRoster.Playable[_p2Idx].Id, stageId);
        }
    }

    private string ResolveSelectedStageId(GameSessionConfig cfg)
    {
        if (_stageIdx < 0)
        {
            cfg.RandomizeStage = true;
            _rng.Randomize();
            return StageRoster.PickRandomId(_rng);
        }
        cfg.RandomizeStage = false;
        return StageRoster.All[_stageIdx].Id;
    }

    private void CycleStage(int dir)
    {
        int span = StageRoster.All.Length + 1; // [-1 (Random), 0..N-1]
        int shifted = (_stageIdx + 1 + dir + span) % span;
        _stageIdx = shifted - 1;
        AudioManager.GetOrCreateFallback().PlayUiMove();
        RefreshStageVisuals();
    }

    private void SelectRandomStage()
    {
        _stageIdx = -1;
        AudioManager.GetOrCreateFallback().PlayUiConfirm();
        RefreshStageVisuals();
    }

    private void RefreshVisuals()
    {
        var p1 = CharacterRoster.Playable[_p1Idx];
        _p1Portrait.Texture = _avatars.GetValueOrDefault(p1.Id);
        _p1Name.Text = p1.DisplayName;
        _p1Name.AddThemeColorOverride("font_color", p1.AccentColor);
        _p1Tag.Text = p1.ShortTag;
        _p1Status.Text = _p1Locked ? "✓ READY" : "Selecting...";
        _p1Status.AddThemeColorOverride("font_color", _p1Locked ? new Color(0.35f, 0.90f, 0.52f) : new Color(0.75f, 0.85f, 0.90f));
        UpdateStatBars(_p1StatFills, p1.Pwr, p1.Spd, p1.Rng, p1.AccentColor);

        if (_mode == BattleMode.PvEBoss)
        {
            var boss = CharacterRoster.Boss;
            _p2Portrait.Texture = _avatars.GetValueOrDefault(boss.Id);
            _p2Name.Text = boss.DisplayName;
            _p2Name.AddThemeColorOverride("font_color", boss.AccentColor);
            _p2Tag.Text = boss.ShortTag;
            _p2Status.Text = "LOCKED";
            _p2Status.AddThemeColorOverride("font_color", boss.AccentColor);
            UpdateStatBars(_p2StatFills, boss.Pwr, boss.Spd, boss.Rng, boss.AccentColor);
        }
        else if (!IsTwoPlayerPick && _p2Idx < 0)
        {
            _p2Portrait.Texture = null;
            _p2Name.Text = "RANDOM";
            _p2Name.AddThemeColorOverride("font_color", new Color(0.88f, 0.72f, 0.40f));
            _p2Tag.Text = _mode == BattleMode.Training ? "Training Dummy" : "CPU Opponent";
            _p2Status.Text = "Random on start";
            _p2Status.AddThemeColorOverride("font_color", new Color(0.75f, 0.80f, 0.86f));
            UpdateStatBars(_p2StatFills, 0, 0, 0, new Color(0.5f, 0.55f, 0.62f));
        }
        else if (!IsTwoPlayerPick)
        {
            var p2 = CharacterRoster.Playable[_p2Idx];
            _p2Portrait.Texture = _avatars.GetValueOrDefault(p2.Id);
            _p2Name.Text = p2.DisplayName;
            _p2Name.AddThemeColorOverride("font_color", p2.AccentColor);
            _p2Tag.Text = _mode == BattleMode.Training ? "Selected Dummy" : "Selected CPU";
            _p2Status.Text = "Random on start";
            _p2Status.AddThemeColorOverride("font_color", new Color(0.75f, 0.85f, 0.90f));
            UpdateStatBars(_p2StatFills, p2.Pwr, p2.Spd, p2.Rng, p2.AccentColor);
        }
        else
        {
            var p2 = CharacterRoster.Playable[_p2Idx];
            _p2Portrait.Texture = _avatars.GetValueOrDefault(p2.Id);
            _p2Name.Text = p2.DisplayName;
            _p2Name.AddThemeColorOverride("font_color", new Color(0.92f, 0.48f, 0.46f));
            _p2Tag.Text = p2.ShortTag;
            _p2Status.Text = _p2Locked ? "✓ READY" : "Selecting...";
            _p2Status.AddThemeColorOverride("font_color", _p2Locked ? new Color(0.35f, 0.90f, 0.52f) : new Color(0.88f, 0.65f, 0.62f));
            UpdateStatBars(_p2StatFills, p2.Pwr, p2.Spd, p2.Rng, new Color(0.92f, 0.48f, 0.46f));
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
        RefreshStageVisuals();
    }

    private void BuildStageSelector(VBoxContainer root)
    {
        var strip = new PanelContainer();
        strip.AddThemeStyleboxOverride("panel", MakeFrameBox(new Color(0.06f, 0.09f, 0.14f, 0.88f), new Color(0.42f, 0.50f, 0.58f, 0.72f)));
        root.AddChild(strip);

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 6);
        strip.AddChild(row);

        var prevBtn = new Button { Text = "< Q", CustomMinimumSize = new Vector2(28, 22), FocusMode = FocusModeEnum.None };
        prevBtn.AddThemeFontSizeOverride("font_size", 7);
        prevBtn.Pressed += () => CycleStage(-1);
        row.AddChild(prevBtn);

        _stageThumbFrame = new PanelContainer { CustomMinimumSize = new Vector2(88, 48) };
        _stageThumbFrame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.04f, 0.06f, 0.10f, 0.96f),
            BorderColor = new Color(0.76f, 0.62f, 0.30f, 0.88f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1
        });
        row.AddChild(_stageThumbFrame);

        var thumbStack = new Control { CustomMinimumSize = new Vector2(86, 46), MouseFilter = MouseFilterEnum.Ignore };
        _stageThumbFrame.AddChild(thumbStack);

        _stageThumb = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _stageThumb.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        thumbStack.AddChild(_stageThumb);

        _stageRandomMark = new Label
        {
            Text = "?",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _stageRandomMark.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _stageRandomMark.AddThemeFontSizeOverride("font_size", 22);
        _stageRandomMark.AddThemeColorOverride("font_color", new Color(0.88f, 0.71f, 0.32f));
        thumbStack.AddChild(_stageRandomMark);

        var info = new VBoxContainer { CustomMinimumSize = new Vector2(126, 0), Alignment = BoxContainer.AlignmentMode.Center };
        info.AddThemeConstantOverride("separation", 1);
        row.AddChild(info);

        var hdr = new Label { Text = "STAGE SELECT" };
        hdr.AddThemeFontSizeOverride("font_size", 6);
        hdr.AddThemeColorOverride("font_color", new Color(0.70f, 0.78f, 0.84f));
        info.AddChild(hdr);

        _stageName = new Label { Text = "Cloud Pavilion Summit", ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        _stageName.AddThemeFontSizeOverride("font_size", 8);
        _stageName.AddThemeColorOverride("font_color", new Color(0.89f, 0.77f, 0.43f));
        info.AddChild(_stageName);

        _stageLayout = new Label { Text = "2 SYM PLATS" };
        _stageLayout.AddThemeFontSizeOverride("font_size", 6);
        _stageLayout.AddThemeColorOverride("font_color", new Color(0.62f, 0.80f, 0.84f));
        info.AddChild(_stageLayout);

        var nextBtn = new Button { Text = "E >", CustomMinimumSize = new Vector2(28, 22), FocusMode = FocusModeEnum.None };
        nextBtn.AddThemeFontSizeOverride("font_size", 7);
        nextBtn.Pressed += () => CycleStage(1);
        row.AddChild(nextBtn);

        var randBtn = new Button { Text = "R: Rnd", CustomMinimumSize = new Vector2(36, 22), FocusMode = FocusModeEnum.None };
        randBtn.AddThemeFontSizeOverride("font_size", 7);
        randBtn.Pressed += SelectRandomStage;
        row.AddChild(randBtn);
    }

    private void RefreshStageVisuals()
    {
        if (_stageName is null) return;
        if (_stageIdx < 0)
        {
            _stageThumb.Texture = null;
            _stageThumb.Visible = false;
            _stageRandomMark.Visible = true;
            _stageName.Text = "RANDOM STAGE";
            _stageName.AddThemeColorOverride("font_color", new Color(0.88f, 0.71f, 0.32f));
            _stageLayout.Text = "ANY LAYOUT";
            return;
        }
        var st = StageRoster.All[_stageIdx];
        _stageThumb.Texture = _stageThumbs.GetValueOrDefault(st.Id);
        _stageThumb.Visible = true;
        _stageRandomMark.Visible = false;
        _stageName.Text = st.DisplayName;
        _stageName.AddThemeColorOverride("font_color", st.AccentColor);
        _stageLayout.Text = st.LayoutTag;
    }

    private static void UpdateStatBars(ColorRect[] fills, int pwr, int spd, int rng, Color col)
    {
        int[] vals = { pwr, spd, rng };
        for (int i = 0; i < 3; i++)
        {
            float ratio = Mathf.Clamp(vals[i] / 5f, 0f, 1f);
            fills[i].Size = new Vector2(48f * ratio, 4f);
            fills[i].Color = col;
        }
    }

    private static (Label Header, TextureRect Portrait, Label Name, Label Tag, Label Status, ColorRect[] StatFills) BuildPreviewSide(HBoxContainer parent, string header, Color accent)
    {
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(106, 0), Alignment = BoxContainer.AlignmentMode.Center };
        box.AddThemeConstantOverride("separation", 2);
        parent.AddChild(box);

        var hdr = new Label { Text = header, HorizontalAlignment = HorizontalAlignment.Center };
        hdr.AddThemeFontSizeOverride("font_size", 7);
        hdr.AddThemeColorOverride("font_color", accent);
        box.AddChild(hdr);

        var portrait = new TextureRect
        {
            CustomMinimumSize = new Vector2(46, 46),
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

        var fills = new ColorRect[3];
        string[] labels = { "PWR", "SPD", "RNG" };
        for (int i = 0; i < 3; i++)
        {
            var statRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            statRow.AddThemeConstantOverride("separation", 4);
            var lbl = new Label { Text = labels[i], CustomMinimumSize = new Vector2(18, 0) };
            lbl.AddThemeFontSizeOverride("font_size", 6);
            lbl.AddThemeColorOverride("font_color", new Color(0.66f, 0.74f, 0.82f));
            statRow.AddChild(lbl);

            var track = new Control { CustomMinimumSize = new Vector2(48, 4) };
            track.AddChild(new ColorRect { Size = new Vector2(48, 4), Color = new Color(0.10f, 0.14f, 0.22f, 0.95f) });
            var fill = new ColorRect { Size = new Vector2(24, 4), Color = accent };
            track.AddChild(fill);
            fills[i] = fill;
            statRow.AddChild(track);
            box.AddChild(statRow);
        }

        var status = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center };
        status.AddThemeFontSizeOverride("font_size", 7);
        box.AddChild(status);

        return (hdr, portrait, name, tag, status, fills);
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

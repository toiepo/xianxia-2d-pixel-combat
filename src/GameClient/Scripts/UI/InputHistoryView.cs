using CoreSimulation.Input;
using Godot;

namespace GameClient.UI;

/// <summary>
/// Fixed-size 12-row Input History ring buffer for Training Room.
/// Reuses 12 pre-allocated Labels and only updates Text when a new input arrives or hold-frame increments.
/// </summary>
public partial class InputHistoryView : PanelContainer
{
    private const int MaxRows = 12;

    private struct Entry
    {
        public sbyte MoveX;
        public sbyte MoveY;
        public InputButtons Held;
        public int HoldFrames;
    }

    private readonly Entry[] _entries = new Entry[MaxRows];
    private readonly Label[] _labels = new Label[MaxRows];
    private int _count;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(78, 0);
        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.04f, 0.07f, 0.10f, 0.72f),
            BorderColor = new Color(0.32f, 0.44f, 0.50f, 0.65f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            ContentMarginLeft = 4,
            ContentMarginRight = 4,
            ContentMarginTop = 3,
            ContentMarginBottom = 3
        });

        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 0);
        AddChild(box);

        for (int i = 0; i < MaxRows; i++)
        {
            var lbl = new Label { Text = "", CustomMinimumSize = new Vector2(0, 10), MouseFilter = MouseFilterEnum.Ignore };
            lbl.AddThemeFontSizeOverride("font_size", 7);
            lbl.AddThemeColorOverride("font_color", i == 0 ? new Color(0.88f, 0.84f, 0.55f) : new Color(0.76f, 0.82f, 0.86f));
            _labels[i] = lbl;
            box.AddChild(lbl);
        }
    }

    public void Record(in InputFrame input)
    {
        bool sameAsTop = _count > 0 &&
            _entries[0].MoveX == input.MoveX &&
            _entries[0].MoveY == input.MoveY &&
            _entries[0].Held == input.Held;

        if (sameAsTop)
        {
            int nextHold = System.Math.Min(999, _entries[0].HoldFrames + 1);
            if (nextHold == _entries[0].HoldFrames) return;
            _entries[0].HoldFrames = nextHold;
            _labels[0].Text = FormatEntry(in _entries[0]);
            return;
        }

        // Shift down (no heap allocation).
        int limit = System.Math.Min(_count, MaxRows - 1);
        for (int i = limit; i > 0; i--)
        {
            _entries[i] = _entries[i - 1];
            _labels[i].Text = _labels[i - 1].Text;
        }

        _entries[0] = new Entry
        {
            MoveX = input.MoveX,
            MoveY = input.MoveY,
            Held = input.Held,
            HoldFrames = 1
        };
        if (_count < MaxRows) _count++;
        _labels[0].Text = FormatEntry(in _entries[0]);
    }

    public void Clear()
    {
        _count = 0;
        for (int i = 0; i < MaxRows; i++)
        {
            _entries[i] = default;
            _labels[i].Text = "";
        }
    }

    private static string FormatEntry(in Entry e)
    {
        string dir = (e.MoveX, e.MoveY) switch
        {
            (-1, -1) => "↙", (0, -1) => "↓", (1, -1) => "↘",
            (-1, 0) => "←", (0, 0) => "·", (1, 0) => "→",
            (-1, 1) => "↖", (0, 1) => "↑", (1, 1) => "↗",
            _ => "·"
        };

        string btns = "";
        if ((e.Held & InputButtons.Attack) != 0) btns += "J";
        if ((e.Held & InputButtons.Skill1) != 0) btns += "K";
        if ((e.Held & InputButtons.Skill2) != 0) btns += "L";
        if ((e.Held & InputButtons.Dash) != 0) btns += "U";
        if ((e.Held & InputButtons.Guard) != 0) btns += "I";
        if ((e.Held & InputButtons.Ultimate) != 0) btns += "O";
        if ((e.Held & InputButtons.Jump) != 0) btns += "^";
        if (btns.Length == 0) btns = "-";

        return $"{e.HoldFrames,2}f {dir} {btns}";
    }
}

using Godot;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Game.App;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// Camera rig that glides along the row of bookcases (spec §3.1). Bookcases stay put; the rig moves, so the side
/// walls' perspective changes as units pass. No wrap-around. Edge arrows and HUD buttons are 3D so they survive
/// see-through mode.
/// Two camera poses: the overview (a whole bookcase plus its sign) and the focus view (spec §12.4: the unit fills
/// the screen width, about two shelves visible, the wheel scrolls up and down the shelves).
/// </summary>
public partial class CarouselRig : Node3D
{
    public const float FieldOfView = 30f;

    /// <summary>Depth in front of the camera at which arrows and HUD buttons sit.</summary>
    public const float HudDistance = 1f;

    private const float ArrowPixelSize = 0.00034f;
    private const float HudMargin = 0.022f;

    /// <summary>Space left and right of the unit in the focus view (metres).</summary>
    private const float FocusSideMargin = 0.035f;

    /// <summary>The focus camera sits a little above what it looks at, so shelf tops read as depth.</summary>
    private const float FocusCameraRise = 0.05f;

    private readonly List<HudButton> _buttons = [];
    private CarouselModel? _model;
    private Tween? _glide;
    private Tween? _pose;
    private Label3D _left = null!;
    private Label3D _right = null!;
    private ClickTarget _leftClick = null!;
    private ClickTarget _rightClick = null!;
    private HudButton _back = null!;
    private Font _uiFont = null!;

    private float _overviewDistance;
    private float _overviewHeight;
    private float _overviewLook;
    private float _bottom;
    private float _top;
    private float _focusWidth = 1f;
    private float _shelfStep = 0.32f;
    private float _focusLook;
    private float _camDistance;
    private float _camHeight;
    private float _camLook;
    private bool _locked;

    public Camera3D Camera { get; private set; } = null!;

    public int CurrentUnit { get; private set; }

    /// <summary>True while the camera is in (or zooming into) the focus view.</summary>
    public bool Focused { get; private set; }

    /// <summary>Raised when a glide finishes (or a jump happens) with the unit now centred.</summary>
    public event Action<int>? Settled;

    /// <summary>Raised when the focus view is entered (true) or left (false).</summary>
    public event Action<bool>? FocusChanged;

    /// <summary>Raised whenever the HUD should be re-laid out (viewport resize).</summary>
    public event Action? HudResized;

    /// <summary>Half the visible width and height (metres) at the HUD depth.</summary>
    public Vector2 HudHalfExtents
    {
        get
        {
            var halfHeight = Mathf.Tan(Mathf.DegToRad(FieldOfView / 2)) * HudDistance;
            return new Vector2(halfHeight * Aspect(), halfHeight);
        }
    }

    /// <summary>Camera distance to the plane of the shelf fronts (z = 0).</summary>
    public float DistanceToShelves => _camDistance;

    /// <summary>
    /// While a book is out or a search trip runs (spec §3.6/§3.8) the carousel controls are hidden: arrows and the
    /// "All bookcases" button would move the camera away from the book in hand.
    /// </summary>
    public bool Locked
    {
        get => _locked;
        set
        {
            _locked = value;
            UpdateHudVisibility();
        }
    }

    /// <summary>Frames a whole bookcase plus its sign: <paramref name="bottom"/>..<paramref name="top"/> in metres.</summary>
    public void Setup(CarouselModel model, float bottom, float top, Font arrowFont, Font uiFont)
    {
        _model = model;
        _uiFont = uiFont;
        _bottom = bottom;
        _top = top;
        Name = "CarouselRig";

        var visibleHeight = (top - bottom) * 1.1f;
        _overviewDistance = visibleHeight / 2 / Mathf.Tan(Mathf.DegToRad(FieldOfView / 2));
        _overviewLook = (top + bottom) / 2;
        _overviewHeight = _overviewLook + 0.18f;

        Camera = new Camera3D { Name = "Camera", Fov = FieldOfView, Near = 0.05f, Far = 60f, Current = true };
        AddChild(Camera);
        SetPose(_overviewDistance, _overviewHeight, _overviewLook);

        _left = Arrow("ArrowLeft", "‹", arrowFont);
        _right = Arrow("ArrowRight", "›", arrowFont);
        _leftClick = ClickTarget.Box("ArrowLeftClick", new Vector3(0.05f, 0.09f, 0.01f), () => Step(-1));
        _rightClick = ClickTarget.Box("ArrowRightClick", new Vector3(0.05f, 0.09f, 0.01f), () => Step(1));
        Camera.AddChild(_leftClick);
        Camera.AddChild(_rightClick);
        _back = AddButton("AllBookcases", "‹  All bookcases", HudCorner.TopLeft, () => Unfocus());
        LayoutHud();
        GetViewport().SizeChanged += OnViewportResized;
    }

    /// <summary>Focus-view geometry: the unit's full width (metres) and one wheel step (a shelf pitch).</summary>
    public void ConfigureFocus(float unitWidth, float shelfStep)
    {
        _focusWidth = unitWidth;
        _shelfStep = shelfStep;
    }

    /// <summary>A camera-fixed button (hidden until shown); the scene decides when it applies.</summary>
    public HudButton AddButton(string name, string text, HudCorner corner, Action onClick)
    {
        var button = HudButton.Create(name, text, _uiFont, corner, onClick);
        Camera.AddChild(button);
        _buttons.Add(button);
        LayoutHud();
        return button;
    }

    /// <summary>Moves the camera close to the top shelves (review screenshots of spine text).</summary>
    public void UseCloseup(float lookHeight, float visibleHeight)
    {
        _overviewDistance = visibleHeight / 2 / Mathf.Tan(Mathf.DegToRad(FieldOfView / 2));
        _overviewHeight = lookHeight + 0.05f;
        _overviewLook = lookHeight;
        SetPose(_overviewDistance, _overviewHeight, _overviewLook);
    }

    public void SetAccent(Color accent)
    {
        foreach (var arrow in new[] { _left, _right })
        {
            arrow.Modulate = new Color(accent, 0.8f);
            arrow.OutlineModulate = new Color(0, 0, 0, 0.35f);
        }

        foreach (var button in _buttons)
        {
            button.SetAccent(accent.Lerp(Colors.White, 0.78f));
        }
    }

    public void Step(int delta) => GoTo(CurrentUnit + delta, animate: true);

    public void GoTo(int unit, bool animate)
    {
        if (_model is null || _model.Count == 0)
        {
            Position = Vector3.Zero;
            UpdateHudVisibility();
            return;
        }

        var target = _model.Clamp(unit);
        var distanceUnits = Math.Abs(target - CurrentUnit);
        var x = SceneUnits.M(_model.CenterOf(target));
        CurrentUnit = target;
        UpdateHudVisibility();
        _glide?.Kill();

        if (!animate || (distanceUnits == 0 && Mathf.IsEqualApprox(Position.X, x)))
        {
            Position = new Vector3(x, 0, 0);
            Settled?.Invoke(target);
            return;
        }

        var seconds = Math.Min(Timings.MaxGlideSeconds, Timings.GlideSeconds + (Timings.GlidePerExtraUnitSeconds * Math.Max(0, distanceUnits - 1)));
        _glide = CreateTween();
        _glide.TweenProperty(this, "position:x", x, seconds)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        _glide.Finished += () => Settled?.Invoke(target);
    }

    /// <summary>A new row after a re-layout: keeps the camera on <paramref name="unit"/> without a glide.</summary>
    public void SetModel(CarouselModel model, int unit)
    {
        _model = model;
        CurrentUnit = -1;
        GoTo(unit, animate: false);
    }

    /// <summary>Zooms into <paramref name="unit"/> (gliding there first if needed); already focused, it just moves along.</summary>
    public void Focus(int unit, bool animate = true)
    {
        if (_model is null || _model.Count == 0)
        {
            return;
        }

        var entering = !Focused;
        Focused = true;
        GoTo(unit, animate);
        var distance = FocusDistance();
        var (_, max) = FocusLookRange(distance);
        _focusLook = entering ? max : ClampLook(_focusLook, distance);
        MovePose(distance, _focusLook + FocusCameraRise, _focusLook, animate ? Timings.FocusSeconds : 0);
        UpdateHudVisibility();
        if (entering)
        {
            FocusChanged?.Invoke(true);
        }
    }

    /// <summary>Back to the overview of the current unit.</summary>
    public void Unfocus(bool animate = true)
    {
        if (!Focused)
        {
            return;
        }

        Focused = false;
        MovePose(_overviewDistance, _overviewHeight, _overviewLook, animate ? Timings.FocusSeconds : 0);
        UpdateHudVisibility();
        FocusChanged?.Invoke(false);
    }

    /// <summary>Focus view only: moves <paramref name="shelves"/> shelf pitches down (positive) or up (negative).</summary>
    public bool Scroll(int shelves, bool animate = true)
    {
        if (!Focused || shelves == 0)
        {
            return false;
        }

        var distance = FocusDistance();
        var look = ClampLook(_focusLook - (shelves * _shelfStep), distance);
        if (Mathf.IsEqualApprox(look, _focusLook))
        {
            return false;
        }

        _focusLook = look;
        MovePose(distance, look + FocusCameraRise, look, animate ? Timings.ShelfScrollSeconds : 0);
        return true;
    }

    /// <summary>Focus view: centres the view on a height (metres), e.g. the shelf of a book found by search.</summary>
    public void ShowHeight(float height, bool animate = true)
    {
        if (!Focused)
        {
            return;
        }

        var distance = FocusDistance();
        _focusLook = ClampLook(height, distance);
        MovePose(distance, _focusLook + FocusCameraRise, _focusLook, animate ? Timings.ShelfScrollSeconds : 0);
    }

    /// <summary>Search travel (spec §3.8) drives the camera x directly, frame by frame.</summary>
    public void SetTravelX(float x)
    {
        _glide?.Kill();
        Position = new Vector3(x, 0, 0);
    }

    /// <summary>Ends a search trip on <paramref name="unit"/> and reports it settled.</summary>
    public void FinishTravel(int unit)
    {
        if (_model is null || _model.Count == 0)
        {
            return;
        }

        CurrentUnit = _model.Clamp(unit);
        Position = new Vector3(SceneUnits.M(_model.CenterOf(CurrentUnit)), 0, 0);
        UpdateHudVisibility();
        Settled?.Invoke(CurrentUnit);
    }

    private float FocusDistance()
    {
        var halfTan = Mathf.Tan(Mathf.DegToRad(FieldOfView / 2));
        return ((_focusWidth / 2) + FocusSideMargin) / (halfTan * Aspect());
    }

    /// <summary>Look heights that keep the view between the floor and the top of the sign.</summary>
    private (float Min, float Max) FocusLookRange(float distance)
    {
        var half = Mathf.Tan(Mathf.DegToRad(FieldOfView / 2)) * distance;
        var min = _bottom + half;
        var max = _top - half;
        return min <= max ? (min, max) : ((min + max) / 2, (min + max) / 2);
    }

    private float ClampLook(float look, float distance)
    {
        var (min, max) = FocusLookRange(distance);
        return Mathf.Clamp(look, min, max);
    }

    private void MovePose(float distance, float height, float look, double seconds)
    {
        _pose?.Kill();
        if (seconds <= 0)
        {
            SetPose(distance, height, look);
            return;
        }

        var (d0, h0, l0) = (_camDistance, _camHeight, _camLook);
        _pose = CreateTween();
        _pose.TweenMethod(
                Callable.From<float>(t => SetPose(Mathf.Lerp(d0, distance, t), Mathf.Lerp(h0, height, t), Mathf.Lerp(l0, look, t))),
                0f,
                1f,
                seconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.InOut);
    }

    private void SetPose(float distance, float height, float lookHeight)
    {
        _camDistance = distance;
        _camHeight = height;
        _camLook = lookHeight;
        Camera.Position = new Vector3(0, height, distance);
        Camera.Basis = Basis.LookingAt(new Vector3(0, lookHeight, 0) - Camera.Position, Vector3.Up);
    }

    private void OnViewportResized()
    {
        LayoutHud();
        HudResized?.Invoke();
        if (Focused)
        {
            var distance = FocusDistance();
            _focusLook = ClampLook(_focusLook, distance);
            MovePose(distance, _focusLook + FocusCameraRise, _focusLook, 0);
        }
    }

    private float Aspect()
    {
        var size = GetViewport().GetVisibleRect().Size;
        return size.Y > 0 ? size.X / size.Y : 16f / 9f;
    }

    private Label3D Arrow(string name, string glyph, Font font)
    {
        var label = new Label3D
        {
            Name = name,
            Text = glyph,
            Font = font,
            FontSize = 220,
            PixelSize = ArrowPixelSize,
            Shaded = false,
            NoDepthTest = true,
            RenderPriority = 10,
            OutlineSize = 18,
            OutlineRenderPriority = 9,
            Billboard = BaseMaterial3D.BillboardModeEnum.Disabled,
        };
        Camera.AddChild(label);
        return label;
    }

    /// <summary>Arrows at the left/right screen edges (vertically centred), buttons in the top corners.</summary>
    private void LayoutHud()
    {
        if (Camera is null)
        {
            return;
        }

        var halfHeight = Mathf.Tan(Mathf.DegToRad(FieldOfView / 2)) * HudDistance;
        var halfWidth = halfHeight * Aspect();
        var x = halfWidth - 0.05f;
        _left.Position = new Vector3(-x, 0, -HudDistance);
        _right.Position = new Vector3(x, 0, -HudDistance);
        _leftClick.Position = _left.Position;
        _rightClick.Position = _right.Position;

        foreach (var button in _buttons.Where(b => b.Corner != HudCorner.Free))
        {
            var size = button.PanelSize;
            var bx = halfWidth - HudMargin - (size.X / 2);
            var by = halfHeight - HudMargin - (size.Y / 2);
            button.Position = new Vector3(button.Corner == HudCorner.TopLeft ? -bx : bx, button.Corner == HudCorner.BottomRight ? -by : by, -HudDistance);
        }
    }

    private void UpdateHudVisibility()
    {
        var count = _model?.Count ?? 0;
        _left.Visible = !_locked && count > 1 && CurrentUnit > 0;
        _right.Visible = !_locked && count > 1 && CurrentUnit < count - 1;
        _leftClick.Visible = _left.Visible;
        _rightClick.Visible = _right.Visible;
        _leftClick.ProcessMode = _left.Visible ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        _rightClick.ProcessMode = _right.Visible ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        _back?.SetShown(Focused && !_locked);
    }
}

using Godot;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Game.App;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// Camera rig that glides along the row of bookcases (spec §3.1). Bookcases stay put; the rig moves, so the side
/// walls' perspective changes as units pass. No wrap-around. Edge arrows are 3D so they survive see-through mode.
/// </summary>
public partial class CarouselRig : Node3D
{
    public const float FieldOfView = 30f;
    private const float ArrowDistance = 1f;
    private const float ArrowPixelSize = 0.00034f;

    private CarouselModel? _model;
    private Tween? _tween;
    private Label3D _left = null!;
    private Label3D _right = null!;
    private ClickTarget _leftClick = null!;
    private ClickTarget _rightClick = null!;
    private float _cameraHeight;
    private float _lookHeight;
    private float _distance;

    public Camera3D Camera { get; private set; } = null!;

    public int CurrentUnit { get; private set; }

    /// <summary>Raised when a glide finishes (or a jump happens) with the unit now centred.</summary>
    public event Action<int>? Settled;

    /// <summary>Frames a whole bookcase plus its sign: <paramref name="bottom"/>..<paramref name="top"/> in metres.</summary>
    public void Setup(CarouselModel model, float bottom, float top, Font arrowFont)
    {
        _model = model;
        Name = "CarouselRig";

        var visibleHeight = (top - bottom) * 1.1f;
        _distance = visibleHeight / 2 / Mathf.Tan(Mathf.DegToRad(FieldOfView / 2));
        _lookHeight = (top + bottom) / 2;
        _cameraHeight = _lookHeight + 0.18f;

        Camera = new Camera3D { Name = "Camera", Fov = FieldOfView, Near = 0.05f, Far = 60f, Current = true };
        AddChild(Camera);
        PlaceCamera(_distance, _cameraHeight, _lookHeight);

        _left = Arrow("ArrowLeft", "‹", arrowFont);
        _right = Arrow("ArrowRight", "›", arrowFont);
        _leftClick = ClickTarget.Box("ArrowLeftClick", new Vector3(0.05f, 0.09f, 0.01f), () => Step(-1));
        _rightClick = ClickTarget.Box("ArrowRightClick", new Vector3(0.05f, 0.09f, 0.01f), () => Step(1));
        Camera.AddChild(_leftClick);
        Camera.AddChild(_rightClick);
        LayoutArrows();
        GetViewport().SizeChanged += LayoutArrows;
    }

    /// <summary>Moves the camera close to the top shelves (review screenshots of spine text).</summary>
    public void UseCloseup(float lookHeight, float visibleHeight)
    {
        var distance = visibleHeight / 2 / Mathf.Tan(Mathf.DegToRad(FieldOfView / 2));
        PlaceCamera(distance, lookHeight + 0.05f, lookHeight);
        LayoutArrows();
    }

    public void SetAccent(Color accent)
    {
        foreach (var arrow in new[] { _left, _right })
        {
            arrow.Modulate = new Color(accent, 0.8f);
            arrow.OutlineModulate = new Color(0, 0, 0, 0.35f);
        }
    }

    public void Step(int delta) => GoTo(CurrentUnit + delta, animate: true);

    public void GoTo(int unit, bool animate)
    {
        if (_model is null || _model.Count == 0)
        {
            Position = Vector3.Zero;
            UpdateArrowVisibility();
            return;
        }

        var target = _model.Clamp(unit);
        var distanceUnits = Math.Abs(target - CurrentUnit);
        var x = SceneUnits.M(_model.CenterOf(target));
        CurrentUnit = target;
        UpdateArrowVisibility();
        _tween?.Kill();

        if (!animate || (distanceUnits == 0 && Mathf.IsEqualApprox(Position.X, x)))
        {
            Position = new Vector3(x, 0, 0);
            Settled?.Invoke(target);
            return;
        }

        var seconds = Math.Min(Timings.MaxGlideSeconds, Timings.GlideSeconds + (Timings.GlidePerExtraUnitSeconds * Math.Max(0, distanceUnits - 1)));
        _tween = CreateTween();
        _tween.TweenProperty(this, "position:x", x, seconds)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        _tween.Finished += () => Settled?.Invoke(target);
    }

    private void PlaceCamera(float distance, float height, float lookHeight)
    {
        Camera.Position = new Vector3(0, height, distance);
        Camera.Basis = Basis.LookingAt(new Vector3(0, lookHeight, 0) - Camera.Position, Vector3.Up);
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

    /// <summary>Keeps the arrows at the left/right screen edges, vertically centred, at a fixed depth in front of the camera.</summary>
    private void LayoutArrows()
    {
        if (Camera is null)
        {
            return;
        }

        var size = GetViewport().GetVisibleRect().Size;
        var aspect = size.Y > 0 ? size.X / size.Y : 16f / 9f;
        var halfHeight = Mathf.Tan(Mathf.DegToRad(FieldOfView / 2)) * ArrowDistance;
        var halfWidth = halfHeight * aspect;
        var x = halfWidth - 0.05f;
        _left.Position = new Vector3(-x, 0, -ArrowDistance);
        _right.Position = new Vector3(x, 0, -ArrowDistance);
        _leftClick.Position = _left.Position;
        _rightClick.Position = _right.Position;
    }

    private void UpdateArrowVisibility()
    {
        var count = _model?.Count ?? 0;
        _left.Visible = count > 1 && CurrentUnit > 0;
        _right.Visible = count > 1 && CurrentUnit < count - 1;
        _leftClick.Visible = _left.Visible;
        _rightClick.Visible = _right.Visible;
        _leftClick.ProcessMode = _left.Visible ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        _rightClick.ProcessMode = _right.Visible ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
    }
}

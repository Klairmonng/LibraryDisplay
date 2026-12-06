using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Interaction;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Scene;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Interaction;

/// <summary>What the controller needs from the library scene.</summary>
public interface IBookShelfHost
{
    CarouselRig Rig { get; }

    /// <summary>Accent colour of the current mood (glow, HUD).</summary>
    Color Accent { get; }

    /// <summary>The book's transform standing in its slot.</summary>
    Transform3D HomeTransform(BookNode book);

    /// <summary>Gives the book its front-cover texture (file or generated) if it has none yet.</summary>
    Task EnsureCoverAsync(BookNode book);

    /// <summary>The summary page text for a book.</summary>
    SummaryPage PageFor(Book book);

    PageRenderer Pages { get; }

    BookNode? BookById(long id);
}

/// <summary>
/// Pull out → inspect → open → put back (spec §3.6; senior-engineer T3.2–T3.4). Core's <see cref="InteractionMachine"/>
/// decides what may happen; this node plays the matching animation and reports back when it ends. Every pose is a
/// function of one progress value, so put back is the pull-out played in reverse from wherever the book is.
/// </summary>
public partial class InteractionController : Node
{
    /// <summary>The book tips out from the top by this much before it slides (pivot at its bottom-back edge).</summary>
    private const float TipDegrees = 12f;

    /// <summary>Lift while sliding out, so it clears the shelf lip.</summary>
    private const float SlideLift = 0.004f;

    /// <summary>Share of the view height a held (closed) book fills, and of the width an open spread may take.</summary>
    private const float HeldHeightShare = 0.5f;
    private const float OpenWidthShare = 0.8f;

    /// <summary>Scene dimming while a book is out (spec §3.6: "the rest of the scene dims slightly").</summary>
    private const float DimAlpha = 0.5f;

    private readonly InteractionMachine _machine = new();
    private IBookShelfHost _host = null!;
    private ILogger _log = null!;
    private MeshInstance3D _dim = null!;
    private HudButton _openButton = null!;
    private HudButton _putBackButton = null!;
    private Tween? _tween;
    private BookNode? _book;
    private Transform3D _home;
    private InspectTurn _turn;
    private float _progress;
    private float _openAmount;
    private Action? _travel;

    public InteractionState State => _machine.State;
    public bool BookOut => _machine.BookOut;
    public bool Busy => _machine.Busy;

    /// <summary>The book out of its shelf, if any.</summary>
    public BookNode? Current => _book;

    /// <summary>Raised after every state change (screenshot scenarios wait on it).</summary>
    public event Action<InteractionState>? StateChanged;

    /// <summary>Total pull-out time; <see cref="_progress"/> runs 0 → this.</summary>
    private static float PullTotal => (float)(Timings.TipSeconds + Timings.SlideSeconds + Timings.FloatSeconds);

    public void Setup(IBookShelfHost host)
    {
        _host = host;
        _log = AppServices.Logger<InteractionController>();
        Name = "Interaction";

        _dim = new MeshInstance3D
        {
            Name = "Dim",
            Mesh = new QuadMesh { Size = Vector2.One },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(0, 0, 0, 0),
                RenderPriority = -1,
            },
            Visible = false,
        };
        host.Rig.Camera.AddChild(_dim);

        _openButton = host.Rig.AddButton("OpenBook", "Open", HudCorner.Free, ToggleOpen);
        _putBackButton = host.Rig.AddButton("PutBack", "Put back", HudCorner.Free, () => PutBack());
        host.Rig.HudResized += LayoutPanel;
        LayoutPanel();
    }

    // ── Requests (from input and search) ────────────────────────────────────────────────────────────────────

    /// <summary>A plain click on a book on a shelf (focus view).</summary>
    public void ClickBook(BookNode book)
    {
        ArgumentNullException.ThrowIfNull(book);
        var change = _machine.ClickBook(book.Book.Id);
        if (!change.Accepted)
        {
            return;
        }

        if (change.To == InteractionState.PullingOut)
        {
            PullOut(book);
        }
        else
        {
            AnimatePutBack(Timings.PutBackSeconds, pending: book);
        }
    }

    /// <summary>[Put back], a click on empty space, right-click or Esc.</summary>
    public bool PutBack()
    {
        if (!_machine.PutBack().Accepted)
        {
            return false;
        }

        AnimatePutBack(Timings.PutBackSeconds, pending: null);
        return true;
    }

    public void ToggleOpen()
    {
        if (_machine.State == InteractionState.Inspecting)
        {
            _ = OpenAsync();
        }
        else if (_machine.State == InteractionState.Open && _machine.Close().Accepted)
        {
            Changed();
            AnimateOpen(to: 0f);
        }
    }

    /// <summary>
    /// A search pick (spec §3.8): runs <paramref name="travel"/> now, or once a pulled-out book is back (quick
    /// put back). Ignored mid-animation; returns false then.
    /// </summary>
    public bool RequestTravel(Action travel)
    {
        var change = _machine.StartTravel();
        if (!change.Accepted)
        {
            return false;
        }

        _host.Rig.Locked = true;
        if (change.To == InteractionState.Travelling)
        {
            Changed();
            travel();
        }
        else
        {
            _travel = travel;
            AnimatePutBack(Timings.QuickPutBackSeconds, pending: null);
        }

        return true;
    }

    /// <summary>The trip arrived: pull out the picked book, or settle idle for a genre.</summary>
    public void Arrive(BookNode? book)
    {
        var change = _machine.Arrive(book?.Book.Id);
        if (!change.Accepted)
        {
            return;
        }

        if (book is not null && change.To == InteractionState.PullingOut)
        {
            PullOut(book);
        }
        else
        {
            EnterIdle();
            Changed();
        }
    }

    /// <summary>Turns the book in hand by a pointer drag (spec §3.6 Inspect).</summary>
    public void Turn(Vector2 deltaPixels)
    {
        if (_book is null || _machine.State is not (InteractionState.Inspecting or InteractionState.Open))
        {
            return;
        }

        _turn = _turn.Drag(deltaPixels.X, deltaPixels.Y);
        ApplyPose();
    }

    /// <summary>True when a screen point is on the book in hand (including its open cover).</summary>
    public bool Hits(Vector2 screen)
    {
        if (_book is null)
        {
            return false;
        }

        var camera = _host.Rig.Camera;
        var inverse = _book.GlobalTransform.AffineInverse();
        var origin = inverse * camera.ProjectRayOrigin(screen);
        var direction = inverse.Basis * camera.ProjectRayNormal(screen);
        var size = _book.Model.Size;
        var min = new Vector3(-size.X / 2, 0, -size.Z);
        var max = new Vector3(size.X / 2, size.Y, _openAmount > 0.1f ? size.Z : 0);
        return RayHitsBox(origin, direction, min - (Vector3.One * 0.004f), max + (Vector3.One * 0.004f));
    }

    // ── Animations ─────────────────────────────────────────────────────────────────────────────────────────

    private void PullOut(BookNode book)
    {
        _book = book;
        _home = _host.HomeTransform(book);
        _turn = InspectTurn.Facing;
        _openAmount = 0;
        _progress = 0;
        book.SetGlow(null);
        _ = EnsureCoverSafeAsync(book);
        _host.Rig.Locked = true;
        Changed();
        _log.LogInformation("Pull out book {Id} '{Title}'", book.Book.Id, book.Book.Title);

        _tween?.Kill();
        _dim.Visible = true;
        LayoutDim();
        _tween = CreateTween().SetParallel();
        _tween.TweenMethod(Callable.From<float>(SetProgress), 0f, PullTotal, PullTotal);
        _tween.TweenMethod(Callable.From<float>(SetDim), DimAmount(), 1f, PullTotal * 0.8f);
        _tween.Chain().TweenCallback(Callable.From(AnimationDone));
    }

    private void AnimatePutBack(double seconds, BookNode? pending)
    {
        if (_book is null)
        {
            AnimationDone();
            return;
        }

        Changed();
        UpdatePanel();
        _log.LogInformation("Put back book {Id}{Next}", _book.Book.Id, pending is null ? string.Empty : $", then pull out {pending.Book.Id}");
        _tween?.Kill();
        var startOpen = _openAmount;
        var startProgress = _progress;
        _tween = CreateTween().SetParallel();
        _tween.TweenMethod(
            Callable.From<float>(t =>
            {
                // Close the cover during the first part of the way back.
                _openAmount = startOpen * (1 - Mathf.SmoothStep(0f, 0.4f, t));
                _book?.SetOpenAmount(_openAmount);
                SetProgress(startProgress * (1 - t));
            }),
            0f,
            1f,
            seconds);
        if (pending is null)
        {
            _tween.TweenMethod(Callable.From<float>(SetDim), DimAmount(), 0f, seconds);
        }

        _tween.Chain().TweenCallback(Callable.From(() =>
        {
            if (_book is { } book)
            {
                book.Transform = _host.HomeTransform(book);
                book.SetOpenAmount(0);
                book.HidePage();
            }

            _book = null;
            AnimationDone();
        }));
    }

    private async Task OpenAsync()
    {
        if (_book is not { } book || !_machine.Open().Accepted)
        {
            return;
        }

        Changed();
        try
        {
            var page = _host.PageFor(book.Book);
            var style = book.Book.Format == BookFormat.Ebook ? PageStyle.EInk : PageStyle.Paper;
            var texture = await _host.Pages.RenderAsync(page, book.PageSizeMm, style);
            if (_book != book || _machine.State != InteractionState.Opening)
            {
                texture.Dispose();
                return;
            }

            if (book.Book.Format == BookFormat.Ebook)
            {
                // E-ink refresh: a short pause, then the summary replaces the cover on the screen.
                _tween?.Kill();
                _tween = CreateTween();
                _tween.TweenMethod(Callable.From<float>(t => _openAmount = t), 0f, 1f, Timings.ScreenRefreshSeconds);
                _tween.TweenCallback(Callable.From(() => book.ShowPage(texture)));
                _tween.TweenCallback(Callable.From(AnimationDone));
                return;
            }

            book.ShowPage(texture);
            AnimateOpen(to: 1f);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Rendering the summary page of book {Id} failed", book.Book.Id);
            AnimationDone();
        }
    }

    private void AnimateOpen(float to)
    {
        if (_book is not { } book)
        {
            return;
        }

        UpdatePanel();
        _tween?.Kill();
        _tween = CreateTween();
        if (book.Book.Format == BookFormat.Ebook)
        {
            _tween.TweenMethod(Callable.From<float>(t => _openAmount = t), _openAmount, to, Timings.ScreenRefreshSeconds);
            _tween.TweenCallback(Callable.From(book.HidePage));
        }
        else
        {
            _tween.TweenMethod(
                    Callable.From<float>(amount =>
                    {
                        _openAmount = amount;
                        book.SetOpenAmount(amount);
                        ApplyPose();
                    }),
                    _openAmount,
                    to,
                    Timings.OpenSeconds)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.InOut);
            if (to <= 0)
            {
                _tween.TweenCallback(Callable.From(book.HidePage));
            }
        }

        _tween.TweenCallback(Callable.From(AnimationDone));
    }

    private void AnimationDone()
    {
        var change = _machine.AnimationDone();
        if (!change.Accepted)
        {
            return;
        }

        switch (change.To)
        {
            case InteractionState.PullingOut when _machine.BookId is { } next && _host.BookById(next) is { } book:
                PullOut(book);
                return;
            case InteractionState.Travelling when _travel is { } travel:
                _travel = null;
                Changed();
                travel();
                return;
            case InteractionState.Idle:
                EnterIdle();
                break;
        }

        Changed();
    }

    private void EnterIdle()
    {
        _host.Rig.Locked = false;
        SetDim(0);
    }

    // ── Poses ──────────────────────────────────────────────────────────────────────────────────────────────

    private void SetProgress(float progress)
    {
        _progress = progress;
        ApplyPose();
    }

    private void ApplyPose()
    {
        if (_book is { } book)
        {
            book.Transform = Pose(book, _progress);
        }
    }

    /// <summary>
    /// The book's transform at a point of the pull-out: tip (0 → TipSeconds), slide out (→ +SlideSeconds),
    /// float to the reader (→ end). Past the end it is the inspect pose (turn and open amount applied).
    /// </summary>
    private Transform3D Pose(BookNode book, float progress)
    {
        var tipEnd = (float)Timings.TipSeconds;
        var slideEnd = tipEnd + (float)Timings.SlideSeconds;
        var size = book.Model.Size * book.Scale.X;
        var slide = size.Z - _home.Origin.Z + 0.02f;

        if (progress <= tipEnd)
        {
            var tip = Mathf.Sin(progress / tipEnd * Mathf.Pi / 2);
            return Tipped(book, tip * TipDegrees);
        }

        if (progress <= slideEnd)
        {
            var s = Ease((progress - tipEnd) / (slideEnd - tipEnd));
            return new Transform3D(Basis.Identity, new Vector3(0, SlideLift * s, slide * s)) * Tipped(book, TipDegrees * (1 - s));
        }

        var f = Mathf.Clamp((progress - slideEnd) / (PullTotal - slideEnd), 0f, 1f);
        var e = 1 - Mathf.Pow(1 - f, 3); // cubic out
        var outPose = new Transform3D(Basis.Identity, new Vector3(0, SlideLift, slide)) * _home;
        var inspect = InspectPose(book);
        var center = CenterOffset(book);
        var from = outPose * center;
        var to = inspect * center;
        var rotation = outPose.Basis.GetRotationQuaternion().Slerp(inspect.Basis.GetRotationQuaternion(), e);
        var basis = new Basis(rotation).Scaled(book.Scale);
        var position = from.Lerp(to, e) + (Vector3.Up * Mathf.Sin(e * Mathf.Pi) * 0.03f);
        return new Transform3D(basis, position - (basis * center));
    }

    /// <summary>Home pose tipped forward about the bottom-back edge.</summary>
    private Transform3D Tipped(BookNode book, float degrees)
    {
        var pivot = new Vector3(0, 0, -book.Model.Size.Z);
        var local = new Transform3D(Basis.Identity, pivot)
            * new Transform3D(new Basis(Vector3.Right, Mathf.DegToRad(degrees)), Vector3.Zero)
            * new Transform3D(Basis.Identity, -pivot);
        return _home * local;
    }

    /// <summary>In front of the camera, cover first (spine on the left), turned by the reader's drag.</summary>
    private Transform3D InspectPose(BookNode book)
    {
        var camera = _host.Rig.Camera.GlobalTransform;
        var distance = HoldDistance(book);
        var anchor = camera.Origin - (camera.Basis.Z * distance) + (camera.Basis.Y * distance * 0.025f);
        var basis = camera.Basis.Orthonormalized()
            * new Basis(Vector3.Right, Mathf.DegToRad((float)_turn.PitchDegrees))
            * new Basis(Vector3.Up, Mathf.DegToRad((float)_turn.YawDegrees))
            * new Basis(Vector3.Up, -Mathf.Pi / 2);
        basis = basis.Scaled(book.Scale);
        return new Transform3D(basis, anchor - (basis * CenterOffset(book)));
    }

    /// <summary>The point held at the anchor: the book's centre, moving to the spine as it opens (centres the spread).</summary>
    private Vector3 CenterOffset(BookNode book)
    {
        var center = book.LocalCenter;
        var spread = book.Book.Format == BookFormat.Ebook ? 0 : _openAmount;
        return new Vector3(center.X, center.Y, center.Z * (1 - spread));
    }

    private float HoldDistance(BookNode book)
    {
        var size = book.Model.Size * book.Scale.X;
        var tan = Mathf.Tan(Mathf.DegToRad(CarouselRig.FieldOfView / 2)) * 2;
        var aspect = _host.Rig.HudHalfExtents.X / _host.Rig.HudHalfExtents.Y;
        var byHeight = size.Y / (HeldHeightShare * tan);
        var byWidth = 2 * size.Z / (OpenWidthShare * tan * aspect);
        return Mathf.Min(Mathf.Max(byHeight, byWidth), _host.Rig.DistanceToShelves - 0.25f);
    }

    private static float Ease(float t) => -(Mathf.Cos(Mathf.Pi * t) - 1) / 2;

    // ── Dimming and the panel ──────────────────────────────────────────────────────────────────────────────

    private float DimAmount() => ((StandardMaterial3D)_dim.MaterialOverride).AlbedoColor.A / DimAlpha;

    private void SetDim(float amount)
    {
        var material = (StandardMaterial3D)_dim.MaterialOverride;
        material.AlbedoColor = new Color(0, 0, 0, DimAlpha * amount);
        _dim.Visible = amount > 0.001f;
    }

    /// <summary>The dimming sheet hangs between the held book and the bookcase, filling the view.</summary>
    private void LayoutDim()
    {
        var depth = _host.Rig.DistanceToShelves - 0.06f;
        var half = _host.Rig.HudHalfExtents / CarouselRig.HudDistance * depth;
        _dim.Position = new Vector3(0, 0, -depth);
        ((QuadMesh)_dim.Mesh).Size = half * 2.4f;
    }

    private void LayoutPanel()
    {
        var half = _host.Rig.HudHalfExtents;
        var y = -half.Y + 0.03f;
        const float gap = 0.012f;
        var total = _openButton.PanelSize.X + gap + _putBackButton.PanelSize.X;
        _openButton.Position = new Vector3((-total / 2) + (_openButton.PanelSize.X / 2), y, -CarouselRig.HudDistance);
        _putBackButton.Position = new Vector3((total / 2) - (_putBackButton.PanelSize.X / 2), y, -CarouselRig.HudDistance);
        LayoutDim();
    }

    private void UpdatePanel()
    {
        var shown = _machine.State is InteractionState.Inspecting or InteractionState.Open;
        _openButton.SetText(_machine.State == InteractionState.Open ? "Close" : "Open");
        _openButton.SetAccent(_host.Accent.Lerp(Colors.White, 0.78f));
        _openButton.SetShown(shown);
        _putBackButton.SetShown(shown);
        LayoutPanel();
    }

    private void Changed()
    {
        UpdatePanel();
        StateChanged?.Invoke(_machine.State);
    }

    private async Task EnsureCoverSafeAsync(BookNode book)
    {
        try
        {
            await _host.EnsureCoverAsync(book);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Cover for book {Id} failed", book.Book.Id);
        }
    }

    /// <summary>Slab test of a ray against an axis-aligned box.</summary>
    private static bool RayHitsBox(Vector3 origin, Vector3 direction, Vector3 min, Vector3 max)
    {
        var tMin = 0f;
        var tMax = float.MaxValue;
        for (var axis = 0; axis < 3; axis++)
        {
            var o = origin[axis];
            var d = direction[axis];
            if (Mathf.Abs(d) < 1e-7f)
            {
                if (o < min[axis] || o > max[axis])
                {
                    return false;
                }

                continue;
            }

            var t1 = (min[axis] - o) / d;
            var t2 = (max[axis] - o) / d;
            tMin = Mathf.Max(tMin, Mathf.Min(t1, t2));
            tMax = Mathf.Min(tMax, Mathf.Max(t1, t2));
            if (tMin > tMax)
            {
                return false;
            }
        }

        return true;
    }
}

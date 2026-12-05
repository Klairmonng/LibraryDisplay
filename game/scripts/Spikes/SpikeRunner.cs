using Godot;
using LibraryDisplay.Game.Desktop;
using LibraryDisplay.Game.Desktop.Native;
using Microsoft.Data.Sqlite;

namespace LibraryDisplay.Game.Spikes;

/// <summary>
/// M0 spike harness (temporary; replaced by the real Display in M2). Usage after "--":
///   --spike=sqlite | wallpaper | window | seethrough   [--seconds=N] [--bg=quad|clear] [--opacity=0.6]
/// Prints machine-readable lines (SPIKE ..., EVT ..., RESULT ...) to stdout for verification.
/// </summary>
public partial class SpikeRunner : Node3D
{
    private readonly Dictionary<string, string> _args = new();
    private readonly WallpaperHost _wallpaper = new();
    private MouseForwarder? _forwarder;
    private MeshInstance3D _book = null!;
    private Label _hud = null!;
    private Window? _popup;
    private RECT _monitor;
    private Vector2 _lastForwardedPos;
    private bool _leftHeld;
    private int _clicks;
    private int _wheel;
    private float _drag;
    private string _popupText = string.Empty;
    private string _focus = "-";

    public override async void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            var parts = arg.TrimStart('-').Split('=', 2);
            _args[parts[0]] = parts.Length > 1 ? parts[1] : "true";
        }

        var spike = Arg("spike", "window");
        Out($"SPIKE start mode={spike} godot={Engine.GetVersionInfo()["string"]} dotnet={System.Environment.Version} " +
            $"renderer={RenderingServer.GetCurrentRenderingMethod()} lowproc={OS.LowProcessorUsageMode}");

        if (spike == "sqlite")
        {
            RunSqlite();
            GetTree().Quit();
            return;
        }

        BuildScene(spike == "seethrough");
        PlaceOnSecondaryMonitor();

        // Let the window appear before touching its native handle.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var hwnd = (nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
        if (spike == "wallpaper")
        {
            if (_wallpaper.TryEmbed(hwnd, _monitor, out var error))
            {
                Out($"RESULT embed=ok layout={_wallpaper.Layout} parent=0x{_wallpaper.Parent:X}");
            }
            else
            {
                Out($"RESULT embed=failed error=\"{error}\"");
            }

            _forwarder = new MouseForwarder();
            var hooked = _forwarder.Start(_monitor, hwnd);
            Out($"RESULT hook={(hooked ? "ok" : "failed " + _forwarder.LastError)}");
        }
        else if (spike == "seethrough")
        {
            ReportWallpaper();
        }

        var seconds = double.Parse(Arg("seconds", "60"), System.Globalization.CultureInfo.InvariantCulture);
        GetTree().CreateTimer(seconds).Timeout += Shutdown;
        Out($"SPIKE ready pid={OS.GetProcessId()} monitor={_monitor} hwnd=0x{hwnd:X}");
        UpdateHud();
    }

    public override void _Process(double delta)
    {
        if (_forwarder is null)
        {
            return;
        }

        while (_forwarder.TryDequeue(out var e))
        {
            InjectForwarded(e);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } b:
                _leftHeld = b.Pressed;
                if (b.Pressed)
                {
                    _clicks++;
                    Out($"EVT click pos={b.Position}");
                    Spin();
                }

                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle, Pressed: true }:
                Out("EVT middle -> open popup");
                OpenPopup();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } w:
                _wheel += w.ButtonIndex == MouseButton.WheelUp ? 1 : -1;
                _book.Scale = Vector3.One * Mathf.Clamp(1f + (_wheel * 0.1f), 0.5f, 2f);
                Out($"EVT wheel total={_wheel}");
                break;
            case InputEventMouseMotion m when _leftHeld:
                _drag += Mathf.Abs(m.Relative.X);
                _book.RotateY(m.Relative.X * 0.01f);
                break;
            default:
                return;
        }

        UpdateHud();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest || what == NotificationPredelete)
        {
            Cleanup();
        }
    }

    private void InjectForwarded(ForwardedMouseEvent e)
    {
        var pos = new Vector2(e.X, e.Y);
        InputEvent? input = e.Kind switch
        {
            ForwardedMouseKind.Move => new InputEventMouseMotion
            {
                Position = pos,
                GlobalPosition = pos,
                Relative = pos - _lastForwardedPos,
                ButtonMask = _leftHeld ? MouseButtonMask.Left : 0,
            },
            ForwardedMouseKind.LeftDown or ForwardedMouseKind.LeftUp => Button(MouseButton.Left, e.Kind == ForwardedMouseKind.LeftDown, pos),
            ForwardedMouseKind.MiddleDown or ForwardedMouseKind.MiddleUp => Button(MouseButton.Middle, e.Kind == ForwardedMouseKind.MiddleDown, pos),
            ForwardedMouseKind.Wheel => Button(e.WheelDelta > 0 ? MouseButton.WheelUp : MouseButton.WheelDown, true, pos),
            _ => null,
        };
        _lastForwardedPos = pos;
        if (input is not null)
        {
            Input.ParseInputEvent(input);
        }
    }

    private static InputEventMouseButton Button(MouseButton button, bool pressed, Vector2 pos) =>
        new() { ButtonIndex = button, Pressed = pressed, Position = pos, GlobalPosition = pos };

    private void BuildScene(bool seeThrough)
    {
        var midnight = new Color(0.059f, 0.106f, 0.239f);
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = midnight,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.55f, 0.5f, 0.6f),
            AmbientLightEnergy = 0.6f,
        };
        AddChild(new WorldEnvironment { Environment = env });
        AddChild(new Camera3D { Position = new Vector3(0, 0, 4), Fov = 45 });
        var sun = new DirectionalLight3D { ShadowEnabled = true, LightColor = new Color(1f, 0.92f, 0.8f) };
        AddChild(sun);
        sun.RotationDegrees = new Vector3(-40, -35, 0);

        _book = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.0f, 1.45f, 0.3f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.75f, 0.3f, 0.25f), Roughness = 0.8f },
        };
        AddChild(_book);
        _book.RotationDegrees = new Vector3(8, -25, 0);

        var layer = new CanvasLayer();
        AddChild(layer);
        _hud = new Label { Position = new Vector2(40, 40) };
        _hud.AddThemeFontSizeOverride("font_size", 28);
        layer.AddChild(_hud);

        if (seeThrough)
        {
            var opacity = float.Parse(Arg("opacity", "0.6"), System.Globalization.CultureInfo.InvariantCulture);
            GetWindow().Transparent = true;
            GetViewport().TransparentBg = true;
            if (Arg("bg", "quad") == "quad")
            {
                // Tint quad far behind the scene; alpha = chosen opacity.
                var tint = new MeshInstance3D
                {
                    Mesh = new QuadMesh { Size = new Vector2(40, 25) },
                    MaterialOverride = new StandardMaterial3D
                    {
                        AlbedoColor = new Color(midnight, opacity),
                        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    },
                    Position = new Vector3(0, 0, -6),
                };
                AddChild(tint);
            }
            else
            {
                env.BackgroundMode = Godot.Environment.BGMode.ClearColor;
            }
        }
    }

    private void PlaceOnSecondaryMonitor()
    {
        var screen = DisplayServer.GetPrimaryScreen();
        for (var i = 0; i < DisplayServer.GetScreenCount(); i++)
        {
            if (i != DisplayServer.GetPrimaryScreen())
            {
                screen = i;
                break;
            }
        }

        var pos = DisplayServer.ScreenGetPosition(screen);
        var size = DisplayServer.ScreenGetSize(screen);
        _monitor = new RECT { Left = pos.X, Top = pos.Y, Right = pos.X + size.X, Bottom = pos.Y + size.Y };
        var window = GetWindow();
        window.Borderless = true;
        window.Position = pos;
        window.Size = size;
    }

    private void OpenPopup()
    {
        if (_popup is not null)
        {
            ForegroundHelperBring();
            return;
        }

        _popup = new Window
        {
            Title = "Find a book",
            Size = new Vector2I(640, 90),
            Borderless = true,
            AlwaysOnTop = true,
            Transient = false,
            Unresizable = true,
        };
        var edit = new LineEdit { PlaceholderText = "Title, author or genre…" };
        edit.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        edit.AddThemeFontSizeOverride("font_size", 30);
        edit.TextChanged += text =>
        {
            _popupText = text;
            Out($"EVT popup_text=\"{text}\"");
            UpdateHud();
        };
        edit.GuiInput += e =>
        {
            if (e is InputEventKey { Keycode: Key.Escape, Pressed: true })
            {
                ClosePopup();
            }
        };
        _popup.AddChild(edit);
        AddChild(_popup);
        _popup.Position = new Vector2I(_monitor.Left + ((_monitor.Width - 640) / 2), _monitor.Top + 80);
        _popup.Show();
        edit.GrabFocus();
        ForegroundHelperBring();
    }

    private void ForegroundHelperBring()
    {
        if (_popup is null)
        {
            return;
        }

        var popupHwnd = (nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle, _popup.GetWindowId());
        _focus = ForegroundHelper.Bring(popupHwnd);
        Out($"RESULT popup_foreground={_focus} popup_hwnd=0x{popupHwnd:X}");
    }

    private void ClosePopup()
    {
        _popup?.QueueFree();
        _popup = null;
        Out("EVT popup closed");
    }

    private void Spin()
    {
        var tween = CreateTween();
        tween.TweenProperty(_book, "rotation:y", _book.Rotation.Y + Mathf.Tau, 0.9).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    private void UpdateHud()
    {
        _hud.Text = $"M0 spike — {Arg("spike", "window")}\nclicks {_clicks}   wheel {_wheel}   drag {_drag:0}px\n" +
                    $"forwarded {_forwarder?.CapturedCount ?? 0}   popup focus {_focus}\nsearch: {_popupText}";
    }

    private void ReportWallpaper()
    {
        try
        {
            var (monitors, position, _) = DesktopWallpaperReader.Read();
            foreach (var m in monitors)
            {
                Out($"RESULT wallpaper monitor={m.Rect} position={position} path=\"{m.ImagePath}\"");
            }
        }
        catch (Exception ex)
        {
            Out($"RESULT wallpaper=failed error=\"{ex.GetType().Name}: {ex.Message}\"");
        }
    }

    private static void RunSqlite()
    {
        var file = Path.Combine(Path.GetTempPath(), $"ld-spike-{Guid.NewGuid():N}.db");
        try
        {
            using (var connection = new SqliteConnection($"Data Source={file}"))
            {
                connection.Open();
                using var cmd = connection.CreateCommand();
                cmd.CommandText = "PRAGMA journal_mode=WAL; CREATE TABLE books(id INTEGER PRIMARY KEY, title TEXT NOT NULL);" +
                                  "INSERT INTO books(title) VALUES ($t);";
                cmd.Parameters.AddWithValue("$t", "Под игото");
                cmd.ExecuteNonQuery();
                cmd.Parameters.Clear();
                cmd.CommandText = "SELECT title, sqlite_version(), (SELECT journal_mode FROM pragma_journal_mode) FROM books";
                using var reader = cmd.ExecuteReader();
                reader.Read();
                Out($"RESULT sqlite=ok title=\"{reader.GetString(0)}\" version={reader.GetString(1)} journal={reader.GetString(2)}");
            }

            SqliteConnection.ClearAllPools();
        }
        catch (Exception ex)
        {
            Out($"RESULT sqlite=failed error=\"{ex.GetType().Name}: {ex.Message}\"");
        }
        finally
        {
            foreach (var f in new[] { file, file + "-wal", file + "-shm" })
            {
                if (File.Exists(f))
                {
                    File.Delete(f);
                }
            }
        }
    }

    private void Shutdown()
    {
        Out($"SPIKE end clicks={_clicks} wheel={_wheel} drag={_drag:0} forwarded={_forwarder?.CapturedCount ?? 0} text=\"{_popupText}\"");
        Cleanup();
        GetTree().Quit();
    }

    private void Cleanup()
    {
        _forwarder?.Dispose();
        _forwarder = null;
        _wallpaper.Restore();
    }

    private string Arg(string name, string fallback) => _args.TryGetValue(name, out var v) ? v : fallback;

    private static void Out(string line)
    {
        // Console output is UTF-8 so Cyrillic survives the pipe.
        GD.Print(line);
    }
}

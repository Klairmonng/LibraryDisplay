using System.Collections.Concurrent;
using Godot;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Ipc;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Desktop;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Manager;

/// <summary>
/// Listens on the Manager's per-user pipe so tray clicks and second launches can switch the running Manager to the
/// requested section and bring it to the front.
/// </summary>
public partial class ManagerLink : Node
{
    private readonly ConcurrentQueue<IpcMessage> _inbox = new();
    private ILogger _log = null!;
    private PipeServer? _server;
    private Action<ManagerSection> _showSection = null!;

    public void Setup(Action<ManagerSection> showSection)
    {
        ArgumentNullException.ThrowIfNull(showSection);
        Name = "ManagerLink";
        _log = AppServices.Logger<ManagerLink>();
        _showSection = showSection;
        try
        {
            _server = new PipeServer(PipeNames.ManagerPipeName(PipeNames.CurrentUserSid()), _inbox.Enqueue, AppServices.Logger<PipeServer>());
            _server.Start();
            _log.LogInformation("Listening for section requests");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _log.LogWarning(ex, "Manager pipe server could not start; tray clicks will focus without switching sections");
        }
    }

    public override void _Process(double delta)
    {
        while (_inbox.TryDequeue(out var message))
        {
            switch (message)
            {
                case CloseManagerMessage:
                    _log.LogInformation("Closing Manager via pipe");
                    GetTree().Quit();
                    return;
                case ShowManagerSectionMessage show:
                    _showSection(show.Section);
                    var window = GetWindow();
                    if (window.Mode == Window.ModeEnum.Minimized)
                    {
                        window.Mode = Window.ModeEnum.Windowed;
                    }

                    ManagerInstance.FocusExisting();
                    _log.LogInformation("Switched to section {Section} via pipe", show.Section);
                    break;
            }
        }
    }

    public override void _ExitTree()
    {
        if (_server is not null)
        {
            _ = _server.DisposeAsync().AsTask();
            _server = null;
        }
    }
}

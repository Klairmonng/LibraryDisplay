using Godot;

namespace LibraryDisplay.Game.Scene;

/// <summary>
/// Renders 2D canvases (spines, covers) to images through short-lived SubViewports. While work is pending the
/// engine renders continuously (low-processor mode would otherwise skip the frames the bake needs).
/// </summary>
public partial class CanvasBaker : Node
{
    public const int MaxBatch = 32;

    private int _busy;
    private bool _lowProcessorBefore;

    /// <summary>Renders each canvas at its size; the canvases are freed afterwards.</summary>
    public async Task<Image[]> RenderAsync(IReadOnlyList<(Vector2I Size, Node2D Canvas)> jobs)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        var images = new Image[jobs.Count];
        if (jobs.Count == 0)
        {
            return images;
        }

        Hold();
        try
        {
            for (var start = 0; start < jobs.Count; start += MaxBatch)
            {
                var count = Math.Min(MaxBatch, jobs.Count - start);
                var viewports = new SubViewport[count];
                for (var i = 0; i < count; i++)
                {
                    var (size, canvas) = jobs[start + i];
                    var viewport = new SubViewport
                    {
                        Size = size,
                        Disable3D = true,
                        TransparentBg = false,
                        RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
                        RenderTargetClearMode = SubViewport.ClearMode.Always,
                    };
                    viewport.AddChild(canvas);
                    AddChild(viewport);
                    viewports[i] = viewport;
                }

                // One frame draws the viewports; the second guarantees the readback sees the finished target.
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

                for (var i = 0; i < count; i++)
                {
                    using var texture = viewports[i].GetTexture();
                    images[start + i] = texture.GetImage();
                    viewports[i].QueueFree();
                }
            }
        }
        finally
        {
            Release();
        }

        return images;
    }

    private void Hold()
    {
        if (_busy++ == 0)
        {
            _lowProcessorBefore = OS.LowProcessorUsageMode;
            OS.LowProcessorUsageMode = false;
        }
    }

    private void Release()
    {
        if (--_busy == 0)
        {
            OS.LowProcessorUsageMode = _lowProcessorBefore;
        }
    }
}

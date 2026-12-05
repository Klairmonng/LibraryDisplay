namespace LibraryDisplay.Core.Interaction;

/// <summary>How a pulled-out book is turned in the hand (spec §3.6 Inspect): free yaw, pitch limited to ±35°.</summary>
public readonly record struct InspectTurn(double YawDegrees, double PitchDegrees)
{
    public const double MaxPitchDegrees = 35;

    /// <summary>Degrees of turn per pixel of pointer travel.</summary>
    public const double DegreesPerPixel = 0.45;

    public static InspectTurn Facing => default;

    /// <summary>
    /// Turns by a pointer drag: right turns the book to the right (yaw +), down tips its top towards the viewer
    /// (pitch +). Yaw wraps into (−180°, 180°]; pitch is clamped.
    /// </summary>
    public InspectTurn Drag(double dxPixels, double dyPixels)
    {
        var yaw = Wrap(YawDegrees + (dxPixels * DegreesPerPixel));
        var pitch = Math.Clamp(PitchDegrees + (dyPixels * DegreesPerPixel), -MaxPitchDegrees, MaxPitchDegrees);
        return new InspectTurn(yaw, pitch);
    }

    private static double Wrap(double degrees)
    {
        var d = degrees % 360;
        if (d <= -180)
        {
            d += 360;
        }
        else if (d > 180)
        {
            d -= 360;
        }

        return d;
    }
}

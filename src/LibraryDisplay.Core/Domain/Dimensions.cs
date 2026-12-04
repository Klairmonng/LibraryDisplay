namespace LibraryDisplay.Core.Domain;

/// <summary>Physical size in millimetres; any part may be unknown.</summary>
public readonly record struct Dimensions(double? HeightMm, double? WidthMm, double? ThicknessMm)
{
    public bool IsEmpty => HeightMm is null && WidthMm is null && ThicknessMm is null;
}

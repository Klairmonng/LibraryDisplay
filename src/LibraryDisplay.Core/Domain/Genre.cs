namespace LibraryDisplay.Core.Domain;

/// <summary>A genre = one bookcase group. Exactly one genre is "Other" and cannot be deleted.</summary>
public sealed record Genre(long Id, string Name, int SortOrder, IReadOnlyList<string> Keywords, bool IsOther);

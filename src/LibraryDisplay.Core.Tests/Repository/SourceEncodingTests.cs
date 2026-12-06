using System.Text;
using System.Text.RegularExpressions;

namespace LibraryDisplay.Core.Tests.Repository;

/// <summary>
/// An edit that read a UTF-8 file as Windows-1251 (this PC's ANSI code page) once turned the Cyrillic book titles
/// in the screenshot scenarios into mojibake, and six scenarios silently lost their book (QA T6.1).
/// </summary>
public sealed class SourceEncodingTests
{
    private const string SolutionFile = "LibraryDisplay.sln";
    private static readonly string[] ScannedFolders = ["src", "game", "tools", "docs", "installer", ".10x"];
    private static readonly string[] SkippedFolders = ["bin", "obj", ".godot"];
    private static readonly string[] TextExtensions = [".cs", ".md", ".ps1", ".iss", ".cfg", ".tscn", ".json"];
    private static readonly Regex Mojibake = BuildMojibakePattern();

    [Fact]
    public void Mojibake_CyrillicReadAsWindows1251_IsDetected()
    {
        const string title = "Под игото — роман";
        var garbled = Windows1251().GetString(Encoding.UTF8.GetBytes(title));

        Assert.Matches(Mojibake, garbled);
        Assert.DoesNotMatch(Mojibake, title);
    }

    [Fact]
    public void SourceFiles_ReadAsUtf8_ContainNoMojibake()
    {
        var root = RepositoryRoot();
        var hits = ScannedFolders
            .Select(folder => Path.Combine(root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            .Where(IsScanned)
            .SelectMany(path => File.ReadLines(path, Encoding.UTF8)
                .Select((line, index) => (path, line, number: index + 1))
                .Where(entry => Mojibake.IsMatch(entry.line)))
            .Select(entry => $"{Path.GetRelativePath(root, entry.path)}:{entry.number}: {entry.line.Trim()}")
            .ToList();

        Assert.True(hits.Count == 0, "Text read with the wrong encoding:\n" + string.Join('\n', hits));
    }

    /// <summary>
    /// Two Cyrillic letters in a row as Windows-1251 shows their UTF-8 bytes (lead byte D0/D1 → Р/С, then a
    /// continuation byte 80–BF), or the start of a garbled dash, quote or ellipsis (bytes E2 80).
    /// </summary>
    private static Regex BuildMojibakePattern()
    {
        var cp1251 = Windows1251();
        var leads = Escape(cp1251.GetString([0xD0, 0xD1]));
        var continuations = Escape(cp1251.GetString([.. Enumerable.Range(0x80, 0x40).Select(b => (byte)b)]));
        var punctuation = Escape(cp1251.GetString([0xE2, 0x80]));
        return new Regex($"(?:[{leads}][{continuations}]){{2}}|{punctuation}", RegexOptions.CultureInvariant);
    }

    private static string Escape(string text) => string.Concat(text.Select(c => $"\\u{(int)c:X4}"));

    private static Encoding Windows1251() => CodePagesEncodingProvider.Instance.GetEncoding(1251)
        ?? throw new InvalidOperationException("Windows-1251 encoding is not available");

    private static bool IsScanned(string path) =>
        TextExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)
        && !path.Split(Path.DirectorySeparatorChar).Any(part => SkippedFolders.Contains(part, StringComparer.OrdinalIgnoreCase));

    private static string RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, SolutionFile)))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"{SolutionFile} not found above {AppContext.BaseDirectory}");
    }
}

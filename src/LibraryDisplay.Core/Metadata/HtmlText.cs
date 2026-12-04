using System.Net;
using System.Text.RegularExpressions;

namespace LibraryDisplay.Core.Metadata;

/// <summary>Turns API blurbs (HTML or Markdown-ish text) into plain text (spec §4.4, §8).</summary>
public static partial class HtmlText
{
    /// <summary>Strips tags/comments/scripts, decodes entities, collapses whitespace; paragraph breaks become spaces.</summary>
    public static string ToPlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var text = ScriptOrStyleRegex().Replace(html, " ");
        text = CommentRegex().Replace(text, " ");
        text = BreakRegex().Replace(text, " ");
        text = TagRegex().Replace(text, string.Empty);
        text = WebUtility.HtmlDecode(text);
        text = MarkdownLinkRegex().Replace(text, "$1"); // Open Library descriptions use [text](url)
        text = WhitespaceRegex().Replace(text, " ");
        return text.Trim();
    }

    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex ScriptOrStyleRegex();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex CommentRegex();

    [GeneratedRegex(@"<\s*(br|/p|p|/div|div|li|/li)\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BreakRegex();

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\((?:https?://)[^)]*\)")]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}

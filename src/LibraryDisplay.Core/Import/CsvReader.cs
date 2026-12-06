using System.Text;

namespace LibraryDisplay.Core.Import;

/// <summary>One logical CSV row (1-based: row 1 is the header, row 2 is the first data row).</summary>
public sealed record CsvRecord(int RowNumber, IReadOnlyList<string> Fields);

/// <summary>
/// RFC 4180 CSV reader: handles UTF-8 BOM, CRLF/LF/CR line endings, quoted fields, embedded commas/newlines,
/// doubled quotes (<c>""</c>), and Unicode (including Bulgarian Cyrillic).
/// </summary>
public static class CsvReader
{
    public static IReadOnlyList<CsvRecord> Read(string? text, char delimiter = ',')
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var start = text[0] == '\uFEFF' ? 1 : 0;
        var records = new List<CsvRecord>();
        var fields = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        var atFieldStart = true;
        var rowNumber = 1;

        for (var i = start; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    current.Append(c);
                }

                continue;
            }

            if (atFieldStart && c == '"')
            {
                inQuotes = true;
                atFieldStart = false;
                continue;
            }

            if (c == delimiter)
            {
                fields.Add(current.ToString());
                current.Clear();
                atFieldStart = true;
                continue;
            }

            if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                FlushRow(records, fields, current, ref rowNumber);
                atFieldStart = true;
                continue;
            }

            current.Append(c);
            atFieldStart = false;
        }

        if (fields.Count > 0 || current.Length > 0)
        {
            FlushRow(records, fields, current, ref rowNumber);
        }

        return records;
    }

    private static void FlushRow(List<CsvRecord> records, List<string> fields, StringBuilder current, ref int rowNumber)
    {
        // Skip completely blank lines outside quotes.
        if (fields.Count == 0 && current.Length == 0)
        {
            return;
        }

        fields.Add(current.ToString());
        current.Clear();
        records.Add(new CsvRecord(rowNumber++, fields.ToArray()));
        fields.Clear();
    }
}

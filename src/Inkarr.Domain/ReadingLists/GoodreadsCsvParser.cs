using System.Text;
using ErrorOr;

namespace Inkarr.Domain.ReadingLists;

public static class GoodreadsCsvParser
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxRows = 5000;

    public static ErrorOr<IReadOnlyList<GoodreadsRow>> Parse(string csvContent, bool toReadOnly)
    {
        if (string.IsNullOrWhiteSpace(csvContent))
        {
            return Error.Validation("goodreads.empty_csv", "CSV content is empty.");
        }

        if (Encoding.UTF8.GetByteCount(csvContent) > MaxBytes)
        {
            return Error.Validation("goodreads.too_large", "Goodreads CSV exceeds the 2 MB limit.");
        }

        var lines = SplitCsvRecords(csvContent);
        if (lines.Count < 2)
        {
            return Error.Validation("goodreads.no_rows", "CSV must include a header row and at least one book.");
        }

        var headers = ParseLine(lines[0]);
        var idxId = FindHeader(headers, "Book Id");
        var idxTitle = FindHeader(headers, "Title");
        var idxAuthor = FindHeader(headers, "Author");
        var idxIsbn13 = FindHeader(headers, "ISBN13");
        var idxShelf = FindHeader(headers, "Exclusive Shelf");
        if (idxTitle < 0)
        {
            return Error.Validation("goodreads.missing_title_column", "CSV does not look like a Goodreads export (missing Title column).");
        }

        var rows = new List<GoodreadsRow>();
        var limit = Math.Min(lines.Count, MaxRows + 1);
        for (var i = 1; i < limit; i++)
        {
            var cols = ParseLine(lines[i]);
            var title = SanitizeField(ReadCell(cols, idxTitle));
            if (title.Length == 0)
            {
                continue;
            }

            var shelf = SanitizeField(ReadCell(cols, idxShelf));
            if (toReadOnly && shelf.Length > 0 && !string.Equals(shelf, "to-read", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var author = SanitizeField(ReadCell(cols, idxAuthor));
            var isbn13 = CleanIsbn13(ReadCell(cols, idxIsbn13));
            var extId = SanitizeField(ReadCell(cols, idxId));
            if (extId.Length == 0)
            {
                extId = $"{title}:{author}";
            }

            rows.Add(new GoodreadsRow(extId, title, author, isbn13, shelf));
        }

        return rows;
    }

    private static List<string> SplitCsvRecords(string csv)
    {
        var records = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        foreach (var ch in csv)
        {
            if (ch == '"')
            {
                inQuotes = !inQuotes;
                current.Append(ch);
            }
            else if ((ch is '\n' or '\r') && !inQuotes)
            {
                if (current.Length > 0)
                {
                    records.Add(current.ToString());
                    current.Clear();
                }
            }
            else
            {
                current.Append(ch);
            }
        }

        if (current.Length > 0)
        {
            records.Add(current.ToString());
        }

        return records;
    }

    private static List<string> ParseLine(string line)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (inQuotes)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (ch == '"')
                {
                    inQuotes = false;
                }
                else
                {
                    cell.Append(ch);
                }
            }
            else if (ch == '"')
            {
                inQuotes = true;
            }
            else if (ch == ',')
            {
                cells.Add(cell.ToString());
                cell.Clear();
            }
            else
            {
                cell.Append(ch);
            }
        }

        cells.Add(cell.ToString());
        return cells;
    }

    private static int FindHeader(List<string> headers, string name)
    {
        for (var i = 0; i < headers.Count; i++)
        {
            if (string.Equals(headers[i].Trim().TrimStart('\uFEFF'), name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private static string ReadCell(List<string> cols, int index) =>
        index >= 0 && index < cols.Count ? cols[index] : string.Empty;

    private static string SanitizeField(string raw)
    {
        var clean = raw.Trim();
        while (clean.Length > 0 && clean[0] is '=' or '+' or '@' or '\t' or '\r')
        {
            clean = clean[1..].TrimStart();
        }

        return clean.Length > 280 ? clean[..280] : clean;
    }

    private static string? CleanIsbn13(string raw)
    {
        var digits = new string([.. raw.Where(char.IsDigit)]);
        return digits.Length == 13 ? digits : null;
    }
}

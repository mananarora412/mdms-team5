using System.Text;

namespace MDMS.Infrastructure.Services;

internal static class CsvUtility
{
    public const long MaxCsvFileBytes = 2 * 1024 * 1024; // 2 MB
    public const int MaxCsvDataRows = 1000;

    private static readonly char[] FormulaPrefixes = ['=', '+', '-', '@', '\t', '\r'];

    public static bool IsValidCsvUpload(string? fileName, string? contentType, long fileLength, out string? errorMessage)
    {
        if (fileLength <= 0)
        {
            errorMessage = "Uploaded CSV file is empty.";
            return false;
        }

        if (fileLength > MaxCsvFileBytes)
        {
            errorMessage = $"CSV file size exceeds the maximum allowed limit of {MaxCsvFileBytes / (1024 * 1024)} MB.";
            return false;
        }

        var ext = Path.GetExtension(fileName ?? string.Empty);
        if (!string.Equals(ext, ".csv", StringComparison.OrdinalIgnoreCase))
        {
            errorMessage = "Only .csv files are supported.";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(contentType))
        {
            var normalizedType = contentType.Split(';')[0].Trim();
            var allowed = string.Equals(normalizedType, "text/csv", StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalizedType, "application/csv", StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalizedType, "application/vnd.ms-excel", StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalizedType, "text/plain", StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalizedType, "application/octet-stream", StringComparison.OrdinalIgnoreCase);

            if (!allowed)
            {
                errorMessage = $"Unsupported file content type '{normalizedType}'. Upload a CSV file.";
                return false;
            }
        }

        errorMessage = null;
        return true;
    }

    public static List<List<string>> Parse(string text)
    {
        var rows = new List<List<string>>();
        if (string.IsNullOrEmpty(text))
        {
            return rows;
        }

        // Strip UTF-8 BOM if present
        if (text[0] == '\uFEFF')
        {
            text = text[1..];
        }

        var currentRow = new List<string>();
        var currentField = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];

            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        currentField.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    currentField.Append(ch);
                }

                continue;
            }

            if (ch == '"' && currentField.Length == 0)
            {
                inQuotes = true;
            }
            else if (ch == ',')
            {
                currentRow.Add(currentField.ToString());
                currentField.Clear();
            }
            else if (ch == '\r' || ch == '\n')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                currentRow.Add(currentField.ToString());
                currentField.Clear();

                if (currentRow.Any(cell => !string.IsNullOrWhiteSpace(cell)))
                {
                    rows.Add(currentRow);
                }

                currentRow = [];
            }
            else
            {
                currentField.Append(ch);
            }
        }

        if (inQuotes)
        {
            throw new FormatException("Malformed CSV: unterminated quoted field.");
        }

        if (currentField.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(currentField.ToString());
            if (currentRow.Any(cell => !string.IsNullOrWhiteSpace(cell)))
            {
                rows.Add(currentRow);
            }
        }

        return rows;
    }

    public static string EscapeCell(string? value, bool protectFormulaInjection = true)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var sanitized = value;
        if (protectFormulaInjection)
        {
            var trimmedStart = sanitized.TrimStart(' ');
            if (sanitized.Length > 0 &&
                (FormulaPrefixes.Contains(sanitized[0]) ||
                 (trimmedStart.Length > 0 && FormulaPrefixes.Contains(trimmedStart[0]))))
            {
                sanitized = "'" + sanitized;
            }
        }

        if (sanitized.Contains(',') || sanitized.Contains('"') || sanitized.Contains('\n') || sanitized.Contains('\r'))
        {
            return $"\"{sanitized.Replace("\"", "\"\"")}\"";
        }

        return sanitized;
    }

    public static string WriteCsv(IEnumerable<string> headers, IEnumerable<IEnumerable<string?>> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", headers.Select(h => EscapeCell(h, protectFormulaInjection: false))));

        foreach (var row in rows)
        {
            sb.AppendLine(string.Join(",", row.Select(cell => EscapeCell(cell, protectFormulaInjection: true))));
        }

        return sb.ToString();
    }
}

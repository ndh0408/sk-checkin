namespace SKCheckin.Application.Common;

public static class SeatAssignmentHelper
{
    public static IReadOnlyList<string> ParseSeatLabels(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return Array.Empty<string>();

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var labels = new List<string>();

        foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var normalized = NormalizeLabel(part);
            if (string.IsNullOrWhiteSpace(normalized))
                continue;

            if (seen.Add(normalized))
                labels.Add(normalized);
        }

        return labels;
    }

    public static string? NormalizeSeatString(IEnumerable<string> labels)
    {
        var normalized = labels
            .Select(NormalizeLabel)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return normalized.Count == 0 ? null : string.Join(", ", normalized);
    }

    public static string NormalizeLabel(string? label)
        => string.IsNullOrWhiteSpace(label)
            ? string.Empty
            : label.Trim().ToUpperInvariant();
}

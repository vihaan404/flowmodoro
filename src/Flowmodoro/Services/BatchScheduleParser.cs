using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Flowmodoro.Services;

public class ParsedBatchItem
{
    public int LineNumber { get; set; }
    public int DayNumber { get; set; }
    public string Title { get; set; } = string.Empty;
    public string TestUrl { get; set; } = string.Empty;
    public string PortalUrl { get; set; } = string.Empty;
    public TimeSpan? CustomTime { get; set; }
    public DateTime ScheduledDateTime { get; set; }
    public bool IsValid { get; set; }
    public string? ErrorMessage { get; set; }
    public string RawLine { get; set; } = string.Empty;

    public string FormattedDayLabel => DayNumber > 0 ? $"Day {DayNumber}" : "—";
    public string FormattedDate => IsValid ? ScheduledDateTime.ToString("ddd, MMM dd") : "—";
    public string FormattedTime => IsValid ? ScheduledDateTime.ToString("hh:mm tt") : "—";
    public string UrlDisplay => string.IsNullOrWhiteSpace(TestUrl) ? "Offline / Self-Study" : TestUrl;

    public string StatusBadgeText => IsValid ? "✓ Ready" : "⚠️ Error";
    public string StatusBadgeBg => IsValid ? "#ECFDF5" : "#FEF2F2";
    public string StatusBadgeFg => IsValid ? "#047857" : "#B91C1C";
    public string RowBackground => IsValid ? "Transparent" : "#FFF5F5";
}

public class BatchParseResult
{
    public List<ParsedBatchItem> Items { get; } = new();
    public int ValidCount => Items.Count(i => i.IsValid);
    public int InvalidCount => Items.Count(i => !i.IsValid);
    public int TotalLines => Items.Count;

    public DateTime? MinDate => ValidCount > 0 ? Items.Where(i => i.IsValid).Min(i => i.ScheduledDateTime) : null;
    public DateTime? MaxDate => ValidCount > 0 ? Items.Where(i => i.IsValid).Max(i => i.ScheduledDateTime) : null;

    public string SummaryText
    {
        get
        {
            if (ValidCount == 0 && InvalidCount == 0)
                return "Paste or type your test campaign above.";

            if (ValidCount == 0 && InvalidCount > 0)
                return $"⚠️ {InvalidCount} line{(InvalidCount == 1 ? "" : "s")} could not be parsed. Check syntax.";

            var spanDays = (MaxDate!.Value.Date - MinDate!.Value.Date).Days + 1;
            var rangeStr = $"{MinDate.Value:MMM dd} – {MaxDate.Value:MMM dd}";

            if (InvalidCount == 0)
            {
                return $"✅ {ValidCount} test{(ValidCount == 1 ? "" : "s")} ready to schedule ({rangeStr} · {spanDays} day span)";
            }
            else
            {
                string verb = InvalidCount == 1 ? "has errors" : "have errors";
                return $"⚠️ {ValidCount} test{(ValidCount == 1 ? "" : "s")} ready ({rangeStr}), but {InvalidCount} line{(InvalidCount == 1 ? "" : "s")} {verb}";
            }
        }
    }
}

public static class BatchScheduleParser
{
    private static readonly Regex DayPrefixRegex = new(
        @"^\s*(?:Day\s*(\d+)|D(\d+))(?:\s*[:\-\t|]\s*|\s+)(.*)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex UrlRegex = new(
        @"^(?:https?:\/\/|www\.)[^\s]+$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex GateOverflowExamRegex = new(
        @"^https?:\/\/(?:www\.)?gateoverflow\.in\/exam\/(\d+)(?:\/.*)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static (string DirectUrl, string? PortalUrl) NormalizeGateOverflowUrl(string rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return (string.Empty, null);

        var match = GateOverflowExamRegex.Match(rawUrl.Trim());
        if (match.Success)
        {
            string examId = match.Groups[1].Value;
            return ($"https://gateoverflow.in/quiz/?exam_id={examId}", rawUrl.Trim());
        }

        return (rawUrl.Trim(), null);
    }

    public static BatchParseResult Parse(string? rawText, DateTime anchorDate, TimeSpan defaultTime, bool optimizeGateOverflowUrls = true)
    {
        var result = new BatchParseResult();
        if (string.IsNullOrWhiteSpace(rawText))
            return result;

        var lines = rawText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

        for (int i = 0; i < lines.Length; i++)
        {
            var rawLine = lines[i];
            var trimmed = rawLine.Trim();

            // Ignore blank lines and comments
            if (string.IsNullOrWhiteSpace(trimmed) || trimmed.StartsWith("#") || trimmed.StartsWith("//"))
            {
                continue;
            }

            var item = ParseLine(trimmed, i + 1, anchorDate, defaultTime, optimizeGateOverflowUrls);
            item.RawLine = rawLine;
            result.Items.Add(item);
        }

        return result;
    }

    private static ParsedBatchItem ParseLine(string line, int lineNumber, DateTime anchorDate, TimeSpan defaultTime, bool optimizeGateOverflowUrls)
    {
        var item = new ParsedBatchItem
        {
            LineNumber = lineNumber
        };

        var match = DayPrefixRegex.Match(line);
        if (!match.Success)
        {
            item.IsValid = false;
            item.ErrorMessage = "Missing 'Day N' prefix (e.g. 'Day 1: Title | URL | Time').";
            return item;
        }

        string dayNumStr = !string.IsNullOrEmpty(match.Groups[1].Value)
            ? match.Groups[1].Value
            : match.Groups[2].Value;

        if (!int.TryParse(dayNumStr, out int dayNumber) || dayNumber < 1)
        {
            item.IsValid = false;
            item.ErrorMessage = $"Invalid day number '{dayNumStr}'. Day must be 1 or greater.";
            return item;
        }

        item.DayNumber = dayNumber;
        string remainder = match.Groups[3].Value.Trim();

        if (string.IsNullOrWhiteSpace(remainder))
        {
            item.IsValid = false;
            item.ErrorMessage = "Line contains day number but no test title.";
            return item;
        }

        // Split remainder by pipe '|' or tab '\t'
        char delimiter = remainder.Contains('\t') ? '\t' : '|';
        var tokens = remainder.Split(new[] { delimiter }, StringSplitOptions.None)
                              .Select(t => t.Trim())
                              .Where(t => !string.IsNullOrEmpty(t))
                              .ToList();

        // If neither pipe nor tab was used, check if " - " separates title and URL/time
        if (tokens.Count <= 1 && remainder.Contains(" - "))
        {
            tokens = remainder.Split(new[] { " - " }, StringSplitOptions.None)
                              .Select(t => t.Trim())
                              .Where(t => !string.IsNullOrEmpty(t))
                              .ToList();
        }

        if (tokens.Count == 0)
        {
            item.IsValid = false;
            item.ErrorMessage = "No test title found.";
            return item;
        }

        // Token 0 is always Title
        item.Title = tokens[0];

        // Tokens 1..N can be URL or Time
        for (int t = 1; t < tokens.Count; t++)
        {
            var token = tokens[t];

            if (TryParseTime(token, out var timeVal))
            {
                item.CustomTime = timeVal;
            }
            else if (IsUrl(token))
            {
                item.TestUrl = token.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                    ? "https://" + token
                    : token;
            }
            else if (string.IsNullOrEmpty(item.TestUrl) && (token.Contains(".in") || token.Contains(".com") || token.Contains(".org") || token.Contains("/")))
            {
                // Likely a url without scheme
                item.TestUrl = token.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? token : "https://" + token;
            }
            else if (string.IsNullOrEmpty(item.TestUrl))
            {
                // Append or treat as subtitle/note
                item.Title += " - " + token;
            }
        }

        // GateOverflow URL optimization
        if (optimizeGateOverflowUrls && !string.IsNullOrEmpty(item.TestUrl))
        {
            var (direct, portal) = NormalizeGateOverflowUrl(item.TestUrl);
            item.TestUrl = direct;
            if (!string.IsNullOrEmpty(portal))
            {
                item.PortalUrl = portal;
            }
        }

        // Calculate ScheduledDateTime: anchorDate (Day 1) + (dayNumber - 1) days
        TimeSpan effectiveTime = item.CustomTime ?? defaultTime;
        DateTime scheduledDate = anchorDate.Date.AddDays(dayNumber - 1).Add(effectiveTime);

        item.ScheduledDateTime = scheduledDate;
        item.IsValid = true;
        return item;
    }

    private static bool IsUrl(string token)
    {
        return UrlRegex.IsMatch(token) || Uri.TryCreate(token, UriKind.Absolute, out var uriResult) && (uriResult.Scheme == Uri.UriSchemeHttp || uriResult.Scheme == Uri.UriSchemeHttps);
    }

    private static bool TryParseTime(string token, out TimeSpan time)
    {
        time = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(token))
            return false;

        string[] formats = {
            "h:mm tt", "hh:mm tt", "h:mmtt", "hh:mmtt",
            "h tt", "hh tt", "htt", "hhtt",
            "H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss"
        };

        if (DateTime.TryParseExact(token.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            time = dt.TimeOfDay;
            return true;
        }

        if (DateTime.TryParse(token.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out dt))
        {
            time = dt.TimeOfDay;
            return true;
        }

        return false;
    }
}

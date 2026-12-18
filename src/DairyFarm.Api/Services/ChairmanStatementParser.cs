using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DairyFarm.Api.Dtos;

namespace DairyFarm.Api.Services;

public record OcrWord(string Text, double X, double Y, double Width, double Height)
{
    public double CenterX => X + Width / 2.0;
    public double CenterY => Y + Height / 2.0;
    public double Right => X + Width;
}

public static partial class ChairmanStatementParser
{
    private enum TableColumnRole
    {
        Date,
        MorningLitres,
        MorningFat,
        MorningSnf,
        MorningRate,
        MorningAmount,
        EveningLitres,
        EveningFat,
        EveningSnf,
        EveningRate,
        EveningAmount,
        TotalLitres,
        TotalAmount
    }

    private sealed class Token
    {
        public required string Text { get; init; }
        public double X { get; init; }
        public double Y { get; init; }
        public double Right { get; init; }
        public double Height { get; init; }
        public bool IsDate { get; init; }
        public int? ParsedDay { get; init; }
        public decimal? NumericValue { get; init; }
    }

    public static (ParsedMilkStatementDto Parsed, string ReadableText) Parse(
        IReadOnlyList<OcrWord> rawWords,
        double imageWidth,
        double imageHeight,
        DateOnly startDate,
        DateOnly endDate)
    {
        var expectedDays = Math.Max(1, endDate.DayNumber - startDate.DayNumber + 1);
        var entries = Enumerable.Range(0, expectedDays)
            .Select(i => new ReviewEntryDto { CollectionDate = startDate.AddDays(i) })
            .ToList();

        var parsed = new ParsedMilkStatementDto
        {
            Entries = entries,
            TotalCells = expectedDays * 10
        };

        if (rawWords.Count == 0 || imageWidth <= 0 || imageHeight <= 0)
        {
            parsed.Warnings.Add("OCR मधून कोणतेही शब्द वाचता आले नाहीत.");
            return (parsed, "");
        }

        var merged = MergeAdjacentTokens(rawWords);
        var tokens = merged
            .Select(ClassifyToken)
            .Where(t => t is not null)
            .Cast<Token>()
            .ToList();

        // Cluster tokens into X-columns inside the main body area (ignoring top header banner).
        var columns = ClusterColumns(tokens, imageWidth);
        var denseColumns = columns
            .Where(c => c.Tokens.Count >= Math.Max(3, expectedDays / 2))
            .ToList();

        if (denseColumns.Count < 4)
        {
            parsed.Warnings.Add("विवरणपत्रातील रकाने स्पष्ट ओळखता आले नाहीत. कृपया खालील आकडे हाताने भरा किंवा तपासा.");
            return (parsed, BuildFallbackText(rawWords));
        }

        // Separate the leading Date column (if present) from numeric columns.
        var hasDateCol = denseColumns[0].Tokens.Count(t => t.IsDate) >= Math.Max(2, denseColumns[0].Tokens.Count / 2);
        var dateCol = hasDateCol ? denseColumns[0] : null;
        var numericCols = hasDateCol ? denseColumns.Skip(1).ToList() : denseColumns;

        // Estimate row Y interpolation lines (top row & bottom data row) across full numeric columns.
        var (a0, b0, a1, b1, rowStep, okGrid) = FitRowGrid(numericCols, expectedDays);
        if (!okGrid)
        {
            parsed.Warnings.Add("दैनिक ओळींचे अंतर स्पष्ट जुळले नाही. कृपया सर्व आकडे काळजीपूर्वक तपासा.");
            return (parsed, BuildFallbackText(rawWords));
        }

        // Assign each numeric column to its role in the 10-day chairman bill layout.
        var roleAssignments = AssignColumnRoles(numericCols, a0, b0, a1, b1, expectedDays);

        // If Date column is present, calibrate exact row index offsets if needed (e.g. missing 01/11).
        var filled = 0;
        foreach (var (col, role) in roleAssignments)
        {
            if (role is TableColumnRole.Date or TableColumnRole.TotalLitres or TableColumnRole.TotalAmount)
                continue;

            var colX = col.CenterX;
            var yTop = a0 + b0 * colX;
            var yBottom = a1 + b1 * colX;

            foreach (var token in col.Tokens)
            {
                if (token.NumericValue is null) continue;
                var rowIdx = MapTokenToRowIndex(token.Y, yTop, yBottom, rowStep, expectedDays);
                if (rowIdx < 0 || rowIdx >= expectedDays) continue;

                // Guard against totals row leaking into last row if it's an extreme outlier for litres/amount.
                if (rowIdx == expectedDays - 1 && IsTotalsRowOutlier(token.Y, yBottom, rowStep))
                    continue;

                var val = token.NumericValue.Value;
                if (AssignValue(entries[rowIdx], role, val))
                    filled++;
            }
        }

        // Extract bottom-right summary totals (PrintedGrossAmount, PrintedTotalDeduction, PrintedNetAmount).
        var (gross, deduction, net) = ExtractSummaryTotals(tokens, numericCols, a1, b1, rowStep, imageWidth);
        parsed.PrintedGrossAmount = gross;
        parsed.PrintedTotalDeduction = deduction;
        parsed.PrintedNetAmount = net;
        parsed.FilledCells = filled;

        AddRowSanityWarnings(entries, parsed.Warnings);
        if (filled < parsed.TotalCells)
            parsed.Warnings.Add($"OCR ने {parsed.TotalCells} पैकी {filled} रकाने भरले आहेत. रिकामे किंवा अस्पष्ट आकडे जतन करण्यापूर्वी भरा/तपासा.");

        return (parsed, BuildReadableTableText(entries, parsed));
    }

    private static List<OcrWord> MergeAdjacentTokens(IReadOnlyList<OcrWord> rawWords)
    {
        var sorted = rawWords.OrderBy(w => w.CenterY).ThenBy(w => w.X).ToList();
        var result = new List<OcrWord>(sorted.Count);

        foreach (var w in sorted)
        {
            if (result.Count > 0)
            {
                var prev = result[^1];
                var sameLine = Math.Abs(w.CenterY - prev.CenterY) <= Math.Max(w.Height, prev.Height) * 0.65;
                var closeX = w.X - prev.Right >= -prev.Height * 0.3 && w.X - prev.Right <= Math.Max(prev.Height, w.Height) * 2.2;
                var shouldMergeDecimal = (prev.Text.EndsWith('.') || prev.Text.EndsWith(',')) &&
                                         prev.Text.Any(char.IsDigit) &&
                                         w.Text.All(char.IsDigit);
                if (sameLine && closeX && shouldMergeDecimal)
                {
                    var normalizedLeft = prev.Text[..^1] + ".";
                    var newWidth = Math.Max(prev.Right, w.Right) - prev.X;
                    result[^1] = new OcrWord(
                        normalizedLeft + w.Text,
                        prev.X,
                        Math.Min(prev.Y, w.Y),
                        newWidth,
                        Math.Max(prev.Height, w.Height));
                    continue;
                }
            }
            result.Add(w);
        }

        return result;
    }

    private static Token? ClassifyToken(OcrWord w)
    {
        var text = w.Text.Trim();
        if (string.IsNullOrEmpty(text)) return null;

        // Check date tokens like 01/11, 02|11, 02111, 04[11
        var dateMatch = DateTokenRegex().Match(text);
        if (dateMatch.Success &&
            int.TryParse(dateMatch.Groups[1].Value, out var day) &&
            int.TryParse(dateMatch.Groups[2].Value, out var month) &&
            day is >= 1 and <= 31 && month is >= 1 and <= 12)
        {
            return new Token
            {
                Text = text,
                X = w.CenterX,
                Y = w.CenterY,
                Right = w.Right,
                Height = w.Height,
                IsDate = true,
                ParsedDay = day
            };
        }

        var num = TryParseCleanDecimal(text);
        if (num.HasValue)
        {
            return new Token
            {
                Text = text,
                X = w.CenterX,
                Y = w.CenterY,
                Right = w.Right,
                Height = w.Height,
                NumericValue = num.Value
            };
        }

        return null;
    }

    internal static decimal? TryParseCleanDecimal(string raw)
    {
        var s = raw.Trim().Trim(',', ';', ':', ')', '(', ']', '[', '|', '!');
        if (string.IsNullOrEmpty(s) || !s.Any(char.IsDigit)) return null;

        // Handle double-dot artifacts like "9009.42.1" -> reject or strip trailing garbage only if unambiguous?
        // Only accept well-formed numeric strings with at most one decimal separator.
        if (s.Count(c => c == '.') == 0 && CommaDecimalRegex().IsMatch(s))
        {
            s = s.Replace(',', '.');
        }
        else
        {
            s = s.Replace(",", "");
        }

        if (s.Count(c => c == '.') > 1) return null;
        if (!CleanNumberRegex().IsMatch(s)) return null;

        return decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    private sealed class ColumnCluster
    {
        public List<Token> Tokens { get; } = new();
        public double CenterX => Tokens.Average(t => t.X);
    }

    private static List<ColumnCluster> ClusterColumns(List<Token> tokens, double imageWidth)
    {
        var gapThreshold = Math.Max(30.0, imageWidth * 0.028);
        var sorted = tokens.OrderBy(t => t.X).ToList();
        var clusters = new List<ColumnCluster>();

        foreach (var t in sorted)
        {
            if (clusters.Count == 0 || t.X - clusters[^1].CenterX > gapThreshold)
            {
                var c = new ColumnCluster();
                c.Tokens.Add(t);
                clusters.Add(c);
            }
            else
            {
                clusters[^1].Tokens.Add(t);
            }
        }

        foreach (var c in clusters)
            c.Tokens.Sort((a, b) => a.Y.CompareTo(b.Y));

        return clusters;
    }

    private static (double a0, double b0, double a1, double b1, double rowStep, bool ok) FitRowGrid(
        List<ColumnCluster> numericCols,
        int expectedDays)
    {
        // Identify the contiguous sequence of data rows in each column.
        var fullCols = new List<(double X, double YTop, double YBottom, double Step)>();

        foreach (var col in numericCols)
        {
            var decTokens = col.Tokens.Where(t => t.NumericValue.HasValue).OrderBy(t => t.Y).ToList();
            if (decTokens.Count < expectedDays) continue;

            // Compute step from consecutive gaps in the upper portion of the column.
            var gaps = new List<double>();
            for (var i = 1; i < Math.Min(decTokens.Count, expectedDays + 1); i++)
            {
                var g = decTokens[i].Y - decTokens[i - 1].Y;
                if (g > 10) gaps.Add(g);
            }
            if (gaps.Count < Math.Max(2, expectedDays / 2)) continue;
            gaps.Sort();
            var medianStep = gaps[gaps.Count / 2];

            // Find the best contiguous window of `expectedDays` tokens with steady ~medianStep spacing.
            var bestStart = -1;
            var bestScore = double.MaxValue;
            for (var start = 0; start <= decTokens.Count - expectedDays; start++)
            {
                var okWindow = true;
                var errorSum = 0.0;
                for (var k = 1; k < expectedDays; k++)
                {
                    var g = decTokens[start + k].Y - decTokens[start + k - 1].Y;
                    if (g < medianStep * 0.6 || g > medianStep * 1.4)
                    {
                        okWindow = false;
                        break;
                    }
                    errorSum += Math.Abs(g - medianStep);
                }

                // Prefer windows that start near the upper half of the table (data rows come before totals/footer).
                if (okWindow)
                {
                    var score = errorSum + start * medianStep * 0.25;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestStart = start;
                    }
                }
            }

            if (bestStart >= 0)
            {
                var yTop = decTokens[bestStart].Y;
                var yBottom = decTokens[bestStart + expectedDays - 1].Y;
                var step = expectedDays > 1 ? (yBottom - yTop) / (expectedDays - 1.0) : medianStep;
                fullCols.Add((col.CenterX, yTop, yBottom, step));
            }
        }

        if (fullCols.Count < 2)
            return (0, 0, 0, 0, 0, false);

        // Filter out any outlier column whose YTop deviates widely from the linear trend (e.g. shifted footer cluster).
        var medianTop = fullCols.OrderBy(c => c.YTop).ElementAt(fullCols.Count / 2).YTop;
        var medianStepAll = fullCols.OrderBy(c => c.Step).ElementAt(fullCols.Count / 2).Step;
        var cleanCols = fullCols.Where(c => Math.Abs(c.YTop - medianTop) < medianStepAll * 1.5).ToList();
        if (cleanCols.Count < 2) cleanCols = fullCols;

        var (a0, b0) = LinearFit(cleanCols.Select(c => (c.X, c.YTop)).ToList());
        var (a1, b1) = LinearFit(cleanCols.Select(c => (c.X, c.YBottom)).ToList());
        var avgStep = cleanCols.Average(c => c.Step);

        return (a0, b0, a1, b1, avgStep, avgStep > 10);
    }

    private static (double intercept, double slope) LinearFit(List<(double X, double Y)> pts)
    {
        var meanX = pts.Average(p => p.X);
        var meanY = pts.Average(p => p.Y);
        var denom = pts.Sum(p => (p.X - meanX) * (p.X - meanX));
        if (denom < 1e-6) return (meanY, 0);
        var slope = pts.Sum(p => (p.X - meanX) * (p.Y - meanY)) / denom;
        var intercept = meanY - slope * meanX;
        return (intercept, slope);
    }

    private static List<(ColumnCluster Col, TableColumnRole Role)> AssignColumnRoles(
        List<ColumnCluster> numericCols,
        double a0,
        double b0,
        double a1,
        double b1,
        int expectedDays)
    {
        // Keep only columns that actually have tokens inside the table's vertical band [yTop - 0.5*step, yBottom + 0.5*step].
        var validCols = numericCols.Where(col =>
        {
            var x = col.CenterX;
            var yTop = a0 + b0 * x;
            var yBot = a1 + b1 * x;
            var span = Math.Max(40, (yBot - yTop) / Math.Max(1, expectedDays - 1));
            var inBand = col.Tokens.Count(t => t.NumericValue.HasValue && t.Y >= yTop - span * 0.6 && t.Y <= yBot + span * 0.6);
            return inBand >= Math.Max(3, expectedDays / 2);
        }).ToList();

        var orderedRoles = new[]
        {
            TableColumnRole.MorningLitres,
            TableColumnRole.MorningFat,
            TableColumnRole.MorningSnf,
            TableColumnRole.MorningRate,
            TableColumnRole.MorningAmount,
            TableColumnRole.EveningLitres,
            TableColumnRole.EveningFat,
            TableColumnRole.EveningSnf,
            TableColumnRole.EveningRate,
            TableColumnRole.EveningAmount,
            TableColumnRole.TotalLitres,
            TableColumnRole.TotalAmount
        };

        var assignments = new List<(ColumnCluster, TableColumnRole)>();
        for (var i = 0; i < validCols.Count && i < orderedRoles.Length; i++)
            assignments.Add((validCols[i], orderedRoles[i]));

        return assignments;
    }

    private static int MapTokenToRowIndex(double y, double yTop, double yBottom, double rowStep, int expectedDays)
    {
        if (y < yTop - rowStep * 0.45 || y > yBottom + rowStep * 0.45)
            return -1;
        if (expectedDays == 1) return 0;

        var step = (yBottom - yTop) / (expectedDays - 1.0);
        if (step <= 1) return -1;
        var idx = (int)Math.Round((y - yTop) / step);
        if (idx < 0 || idx >= expectedDays) return -1;

        var expectedY = yTop + idx * step;
        return Math.Abs(y - expectedY) <= step * 0.48 ? idx : -1;
    }

    private static bool IsTotalsRowOutlier(double y, double yBottom, double rowStep)
        => y > yBottom + rowStep * 0.45;

    private static bool AssignValue(ReviewEntryDto entry, TableColumnRole role, decimal val)
    {
        switch (role)
        {
            case TableColumnRole.MorningLitres: entry.MorningLitres = val; return true;
            case TableColumnRole.MorningFat: entry.MorningFat = val; return true;
            case TableColumnRole.MorningSnf: entry.MorningSnf = val; return true;
            case TableColumnRole.MorningRate: entry.MorningRate = val; return true;
            case TableColumnRole.MorningAmount: entry.MorningAmount = val; return true;
            case TableColumnRole.EveningLitres: entry.EveningLitres = val; return true;
            case TableColumnRole.EveningFat: entry.EveningFat = val; return true;
            case TableColumnRole.EveningSnf: entry.EveningSnf = val; return true;
            case TableColumnRole.EveningRate: entry.EveningRate = val; return true;
            case TableColumnRole.EveningAmount: entry.EveningAmount = val; return true;
            default: return false;
        }
    }

    private static (decimal? Gross, decimal? Deduction, decimal? Net) ExtractSummaryTotals(
        List<Token> tokens,
        List<ColumnCluster> numericCols,
        double a1,
        double b1,
        double rowStep,
        double imageWidth)
    {
        var rightThresholdX = numericCols.Count > 0
            ? Math.Max(imageWidth * 0.70, numericCols[^1].CenterX - imageWidth * 0.08)
            : imageWidth * 0.72;

        var footerBoundaryY = (a1 + b1 * rightThresholdX) + rowStep * 0.4;

        var rightFooterNums = tokens
            .Where(t => t.NumericValue.HasValue && t.X >= rightThresholdX && t.Y > footerBoundaryY)
            .OrderBy(t => t.Y)
            .Select(t => t.NumericValue!.Value)
            .ToList();

        if (rightFooterNums.Count >= 3)
        {
            // Look from the bottom up for (Gross, Deduction, Net) where Gross - Deduction ~= Net.
            for (var i = rightFooterNums.Count - 3; i >= 0; i--)
            {
                var g = rightFooterNums[i];
                var d = rightFooterNums[i + 1];
                var n = rightFooterNums[i + 2];
                if (g > 0 && n > 0 && Math.Abs((g - d) - n) <= 5m)
                    return (g, d, n);
            }

            // Fallback: last 3 numbers on bottom-right (skip duplicate totals row if 4 items exist).
            var tail = rightFooterNums.TakeLast(3).ToList();
            return (tail[0], tail[1], tail[2]);
        }

        return (null, null, null);
    }

    private static void AddRowSanityWarnings(List<ReviewEntryDto> entries, List<string> warnings)
    {
        foreach (var e in entries)
        {
            if (e.MorningLitres is > 0 && e.MorningRate is > 0 && e.MorningAmount is > 0)
            {
                var expected = e.MorningLitres.Value * e.MorningRate.Value;
                if (Math.Abs(expected - e.MorningAmount.Value) > 2m)
                    warnings.Add($"{e.CollectionDate:dd/MM} सकाळ रक्कम ({e.MorningAmount:0.00}) आणि लिटर×दर ({expected:0.00}) यामध्ये फरक आहे — कृपया तपासा.");
            }
            if (e.EveningLitres is > 0 && e.EveningRate is > 0 && e.EveningAmount is > 0)
            {
                var expected = e.EveningLitres.Value * e.EveningRate.Value;
                if (Math.Abs(expected - e.EveningAmount.Value) > 2m)
                    warnings.Add($"{e.CollectionDate:dd/MM} संध्याकाळ रक्कम ({e.EveningAmount:0.00}) आणि लिटर×दर ({expected:0.00}) यामध्ये फरक आहे — कृपया तपासा.");
            }
        }
    }

    private static string BuildReadableTableText(List<ReviewEntryDto> entries, ParsedMilkStatementDto parsed)
    {
        var sb = new StringBuilder();
        sb.AppendLine("तारीख | सकाळ (लिटर / फॅट / SNF / दर / रक्कम) | संध्याकाळ (लिटर / फॅट / SNF / दर / रक्कम)");
        foreach (var e in entries)
        {
            sb.AppendLine(
                $"{e.CollectionDate:dd/MM} | " +
                $"{F(e.MorningLitres)} / {F(e.MorningFat)} / {F(e.MorningSnf)} / {F(e.MorningRate)} / {F(e.MorningAmount)} | " +
                $"{F(e.EveningLitres)} / {F(e.EveningFat)} / {F(e.EveningSnf)} / {F(e.EveningRate)} / {F(e.EveningAmount)}");
        }
        sb.AppendLine($"एकूण बिल: {F(parsed.PrintedGrossAmount)} | एकूण कपात: {F(parsed.PrintedTotalDeduction)} | निव्वळ अदा: {F(parsed.PrintedNetAmount)}");
        return sb.ToString();

        static string F(decimal? v) => v.HasValue ? v.Value.ToString("0.##", CultureInfo.InvariantCulture) : "—";
    }

    private static string BuildFallbackText(IReadOnlyList<OcrWord> words)
    {
        return string.Join(" ", words.OrderBy(w => w.CenterY).ThenBy(w => w.X).Select(w => w.Text));
    }

    [GeneratedRegex(@"^(\d{1,2})[|/\\\[\]\-1lI](\d{2})$")]
    private static partial Regex DateTokenRegex();

    [GeneratedRegex(@"^\d{1,3},\d{2}$")]
    private static partial Regex CommaDecimalRegex();

    [GeneratedRegex(@"^\d+(\.\d+)?$")]
    private static partial Regex CleanNumberRegex();
}

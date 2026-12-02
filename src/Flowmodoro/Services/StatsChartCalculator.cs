using System;
using System.Collections.Generic;

namespace Flowmodoro.Services;

public record TrendScaleInfo(
    long MaxFocusMs,
    int Divisions,
    long StepMs
);

/// <summary>
/// Scales and positions points for the focus trend chart.
/// Pure C# mathematical calculations with 0% UI dependencies.
/// </summary>
public static class StatsChartCalculator
{
    public static TrendScaleInfo CalculateTrendScale(long maxRecordedFocusMs, int divisions = 4)
    {
        if (divisions <= 0) divisions = 4;
        long maxFocus = maxRecordedFocusMs;
        if (maxFocus < 3_600_000) maxFocus = 3_600_000;
        maxFocus = ((maxFocus / 3_600_000) + 1) * 3_600_000;

        long stepMs = maxFocus / divisions;
        return new TrendScaleInfo(maxFocus, divisions, stepMs);
    }

    public static List<(double X, double Y)> NormalizeTrendPoints(
        IReadOnlyList<long> focusValues,
        double canvasWidth,
        double canvasHeight,
        long maxScaleMs)
    {
        var points = new List<(double X, double Y)>();
        if (focusValues == null || focusValues.Count == 0 || maxScaleMs <= 0)
        {
            return points;
        }

        int count = focusValues.Count;
        for (int i = 0; i < count; i++)
        {
            double x = count > 1 ? (i / (double)(count - 1)) * canvasWidth : 0;
            double y = canvasHeight - ((focusValues[i] / (double)maxScaleMs) * canvasHeight);
            y = Math.Clamp(y, 0, canvasHeight);
            points.Add((x, y));
        }

        return points;
    }
}

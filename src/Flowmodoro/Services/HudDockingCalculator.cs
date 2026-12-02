using System;

namespace Flowmodoro.Services;

public enum HudHorizontalAnchor
{
    Left,
    Center,
    Right
}

public enum HudVerticalAnchor
{
    Top,
    Middle,
    Bottom
}

public readonly record struct HudWorkArea(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
}

public readonly record struct HudWindowMargins(double Left, double Top, double Right, double Bottom)
{
    public double Horizontal => Left + Right;
    public double Vertical => Top + Bottom;
}

public readonly record struct HudDockAnchor(
    HudHorizontalAnchor Horizontal,
    HudVerticalAnchor Vertical,
    double AnchorX,
    double AnchorY);

public readonly record struct HudSnapResult(
    double WindowLeft,
    double WindowTop,
    HudDockAnchor Anchor,
    bool SnappedHorizontal,
    bool SnappedVertical);

public static class HudDockingCalculator
{
    public const double DefaultEdgePadding = 14.0;
    public const double HorizontalAnchorEdgeZoneRatio = 0.32;
    public const double VerticalAnchorEdgeZoneRatio = 0.36;
    public const double CenterMagnetThreshold = 48.0;

    public static HudSnapResult SnapAfterDrag(
        double windowLeft,
        double windowTop,
        double expandedWindowWidth,
        double windowHeight,
        HudWindowMargins margins,
        HudWorkArea workArea,
        double edgePadding = DefaultEdgePadding)
    {
        double cardWidth = Math.Max(1.0, expandedWindowWidth - margins.Horizontal);
        double cardHeight = Math.Max(1.0, windowHeight - margins.Vertical);

        double cardLeft = windowLeft + margins.Left;
        double cardRight = cardLeft + cardWidth;
        double cardTop = windowTop + margins.Top;
        double cardBottom = cardTop + cardHeight;

        double distLeft = cardLeft - workArea.Left;
        double distRight = workArea.Right - cardRight;
        double distTop = cardTop - workArea.Top;
        double distBottom = workArea.Bottom - cardBottom;

        bool nearestLeft = distLeft <= distRight;
        bool nearestTop = distTop <= distBottom;
        double minDistH = Math.Min(distLeft, distRight);
        double minDistV = Math.Min(distTop, distBottom);

        double availX = Math.Max(0.0, workArea.Width - cardWidth - (edgePadding * 2.0));
        double availY = Math.Max(0.0, workArea.Height - cardHeight - (edgePadding * 2.0));

        double horizontalEdgeSnap = Math.Clamp(workArea.Width * 0.08, 72.0, 120.0);
        double verticalEdgeSnap = Math.Clamp(workArea.Height * 0.11, 64.0, 110.0);

        // Generous corner gravity when dragged moderately close to both a horizontal and vertical edge,
        // capped relative to available travel so tall cards still retain a comfortable center zone.
        double cornerHorizontalSnap = Math.Min(
            Math.Clamp(workArea.Width * 0.18, 140.0, 260.0),
            Math.Max(horizontalEdgeSnap, availX * 0.38));
        double cornerVerticalSnap = Math.Min(
            Math.Clamp(workArea.Height * 0.22, 120.0, 210.0),
            Math.Max(verticalEdgeSnap, availY * 0.38));

        bool inCornerZone = minDistH <= cornerHorizontalSnap && minDistV <= cornerVerticalSnap;
        bool snapH = inCornerZone || minDistH <= horizontalEdgeSnap;
        bool snapV = inCornerZone || minDistV <= verticalEdgeSnap;

        if (snapH)
        {
            cardLeft = nearestLeft
                ? workArea.Left + edgePadding
                : workArea.Right - edgePadding - cardWidth;
        }
        else if (snapV && availX >= 200.0)
        {
            double workCenterX = workArea.Left + (workArea.Width / 2.0);
            double cardCenterX = cardLeft + (cardWidth / 2.0);
            if (Math.Abs(cardCenterX - workCenterX) <= CenterMagnetThreshold)
            {
                cardLeft = workCenterX - (cardWidth / 2.0);
            }
        }

        if (snapV)
        {
            cardTop = nearestTop
                ? workArea.Top + edgePadding
                : workArea.Bottom - edgePadding - cardHeight;
        }

        // Guarantee full visibility inside the current monitor's work area.
        double minCardLeft = workArea.Left + edgePadding;
        double maxCardLeft = Math.Max(minCardLeft, workArea.Right - edgePadding - cardWidth);
        cardLeft = Math.Clamp(cardLeft, minCardLeft, maxCardLeft);

        double minCardTop = workArea.Top + edgePadding;
        double maxCardTop = workArea.Bottom - edgePadding - cardHeight;
        cardTop = maxCardTop < minCardTop
            ? minCardTop
            : Math.Clamp(cardTop, minCardTop, maxCardTop);

        double snappedWindowLeft = cardLeft - margins.Left;
        double snappedWindowTop = cardTop - margins.Top;

        double finalCardCenterX = cardLeft + (cardWidth / 2.0);
        double finalCardBottom = cardTop + cardHeight;

        HudHorizontalAnchor hAnchor = snapH
            ? (nearestLeft ? HudHorizontalAnchor.Left : HudHorizontalAnchor.Right)
            : DetermineHorizontalAnchor(finalCardCenterX, workArea);

        HudVerticalAnchor vAnchor = snapV
            ? (nearestTop ? HudVerticalAnchor.Top : HudVerticalAnchor.Bottom)
            : DetermineVerticalAnchor(cardTop, finalCardBottom, workArea, edgePadding);

        double anchorX = snappedWindowLeft + (expandedWindowWidth / 2.0);
        double anchorY = vAnchor switch
        {
            HudVerticalAnchor.Top => cardTop,
            HudVerticalAnchor.Bottom => finalCardBottom,
            _ => cardTop + (cardHeight / 2.0)
        };

        var anchor = new HudDockAnchor(hAnchor, vAnchor, anchorX, anchorY);
        return new HudSnapResult(snappedWindowLeft, snappedWindowTop, anchor, snapH, snapV);
    }

    public static (double WindowLeft, double WindowTop) ComputePositionForSize(
        HudDockAnchor anchor,
        double expandedWindowWidth,
        double windowHeight,
        HudWindowMargins margins,
        HudWorkArea workArea,
        bool clampToWorkArea = true,
        double edgePadding = DefaultEdgePadding)
    {
        double cardHeight = Math.Max(1.0, windowHeight - margins.Vertical);
        double windowLeft = anchor.AnchorX - (expandedWindowWidth / 2.0);

        double windowTop = anchor.Vertical switch
        {
            HudVerticalAnchor.Top => anchor.AnchorY - margins.Top,
            HudVerticalAnchor.Bottom => anchor.AnchorY - windowHeight + margins.Bottom,
            _ => anchor.AnchorY - margins.Top - (cardHeight / 2.0)
        };

        if (clampToWorkArea)
        {
            double minWindowLeft = workArea.Left + edgePadding - margins.Left;
            double maxWindowLeft = Math.Max(
                minWindowLeft,
                workArea.Right - edgePadding - expandedWindowWidth + margins.Right);
            windowLeft = Math.Clamp(windowLeft, minWindowLeft, maxWindowLeft);

            double minWindowTop = workArea.Top + edgePadding - margins.Top;
            double maxWindowTop = workArea.Bottom - edgePadding - windowHeight + margins.Bottom;
            windowTop = maxWindowTop < minWindowTop
                ? minWindowTop
                : Math.Clamp(windowTop, minWindowTop, maxWindowTop);
        }

        return (windowLeft, windowTop);
    }

    public static HudDockAnchor InferAnchorFromWindowBounds(
        double windowLeft,
        double windowTop,
        double expandedWindowWidth,
        double windowHeight,
        HudWindowMargins margins,
        HudWorkArea workArea,
        double? savedCenterX = null,
        double edgePadding = DefaultEdgePadding)
    {
        double anchorX = savedCenterX ?? (windowLeft + (expandedWindowWidth / 2.0));
        double cardTop = windowTop + margins.Top;
        double cardHeight = Math.Max(1.0, windowHeight - margins.Vertical);
        double cardBottom = cardTop + cardHeight;

        HudHorizontalAnchor hAnchor = DetermineHorizontalAnchor(anchorX, workArea);
        HudVerticalAnchor vAnchor = DetermineVerticalAnchor(cardTop, cardBottom, workArea, edgePadding);

        double anchorY = vAnchor switch
        {
            HudVerticalAnchor.Top => cardTop,
            HudVerticalAnchor.Bottom => cardBottom,
            _ => cardTop + (cardHeight / 2.0)
        };

        return new HudDockAnchor(hAnchor, vAnchor, anchorX, anchorY);
    }

    public static HudHorizontalAnchor DetermineHorizontalAnchor(double centerX, HudWorkArea workArea)
    {
        double width = Math.Max(400.0, workArea.Width);
        if (centerX <= workArea.Left + (width * HorizontalAnchorEdgeZoneRatio))
        {
            return HudHorizontalAnchor.Left;
        }
        if (centerX >= workArea.Right - (width * HorizontalAnchorEdgeZoneRatio))
        {
            return HudHorizontalAnchor.Right;
        }
        return HudHorizontalAnchor.Center;
    }

    public static HudVerticalAnchor DetermineVerticalAnchor(
        double cardTop,
        double cardBottom,
        HudWorkArea workArea,
        double edgePadding = DefaultEdgePadding)
    {
        if (cardTop - workArea.Top <= edgePadding + 10.0)
        {
            return HudVerticalAnchor.Top;
        }
        if (workArea.Bottom - cardBottom <= edgePadding + 10.0)
        {
            return HudVerticalAnchor.Bottom;
        }

        double height = Math.Max(300.0, workArea.Height);
        double centerY = (cardTop + cardBottom) / 2.0;
        if (centerY <= workArea.Top + (height * VerticalAnchorEdgeZoneRatio))
        {
            return HudVerticalAnchor.Top;
        }
        if (centerY >= workArea.Bottom - (height * VerticalAnchorEdgeZoneRatio))
        {
            return HudVerticalAnchor.Bottom;
        }
        return HudVerticalAnchor.Middle;
    }

    public static (double OriginX, double OriginY) GetRenderTransformOrigin(
        HudHorizontalAnchor horizontal,
        HudVerticalAnchor vertical)
    {
        double originX = horizontal switch
        {
            HudHorizontalAnchor.Left => 0.0,
            HudHorizontalAnchor.Right => 1.0,
            _ => 0.5
        };
        double originY = vertical switch
        {
            HudVerticalAnchor.Top => 0.0,
            HudVerticalAnchor.Bottom => 1.0,
            _ => 0.5
        };
        return (originX, originY);
    }
}

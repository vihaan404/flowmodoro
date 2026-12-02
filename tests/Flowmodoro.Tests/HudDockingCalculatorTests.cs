using Flowmodoro.Services;
using Xunit;

namespace Flowmodoro.Tests;

public class HudDockingCalculatorTests
{
    private static readonly HudWindowMargins StandardMargins = new(28.0, 20.0, 28.0, 32.0);
    private const double ExpandedWindowWidth = 460.0; // 404 card + 28 left + 28 right
    private const double ExpandedCardWidth = 404.0;
    private const double ExpandedWindowHeight = 232.0; // 180 card + 20 top + 32 bottom
    private const double CompactWindowHeight = 110.0;  // 58 pill + 20 top + 32 bottom
    private const double TaskDrawerWindowHeight = 520.0; // 468 card+drawer + 20 top + 32 bottom

    // 1080p @ 125% DPI typical work area (taskbar excluded)
    private static readonly HudWorkArea LaptopWorkArea = new(0.0, 0.0, 1536.0, 816.0);

    [Fact]
    public void SnapAfterDrag_ModeratelyCloseToBottomRight_HugsBottomRightCorner()
    {
        // Card dropped ~140px from right edge and ~130px from bottom edge (moderately close to corner)
        double cardLeft = LaptopWorkArea.Right - ExpandedCardWidth - 140.0;
        double cardTop = LaptopWorkArea.Bottom - 180.0 - 130.0;

        var snap = HudDockingCalculator.SnapAfterDrag(
            cardLeft - StandardMargins.Left,
            cardTop - StandardMargins.Top,
            ExpandedWindowWidth,
            ExpandedWindowHeight,
            StandardMargins,
            LaptopWorkArea);

        Assert.True(snap.SnappedHorizontal);
        Assert.True(snap.SnappedVertical);
        Assert.Equal(HudHorizontalAnchor.Right, snap.Anchor.Horizontal);
        Assert.Equal(HudVerticalAnchor.Bottom, snap.Anchor.Vertical);

        double snappedCardRight = snap.WindowLeft + ExpandedWindowWidth - StandardMargins.Right;
        double snappedCardBottom = snap.WindowTop + ExpandedWindowHeight - StandardMargins.Bottom;
        Assert.Equal(LaptopWorkArea.Right - HudDockingCalculator.DefaultEdgePadding, snappedCardRight, 3);
        Assert.Equal(LaptopWorkArea.Bottom - HudDockingCalculator.DefaultEdgePadding, snappedCardBottom, 3);
    }

    [Fact]
    public void SnapAfterDrag_ModeratelyCloseToTopLeft_HugsTopLeftCorner()
    {
        double cardLeft = 175.0;
        double cardTop = 125.0;

        var snap = HudDockingCalculator.SnapAfterDrag(
            cardLeft - StandardMargins.Left,
            cardTop - StandardMargins.Top,
            ExpandedWindowWidth,
            ExpandedWindowHeight,
            StandardMargins,
            LaptopWorkArea);

        Assert.True(snap.SnappedHorizontal);
        Assert.True(snap.SnappedVertical);
        Assert.Equal(HudHorizontalAnchor.Left, snap.Anchor.Horizontal);
        Assert.Equal(HudVerticalAnchor.Top, snap.Anchor.Vertical);

        double snappedCardLeft = snap.WindowLeft + StandardMargins.Left;
        double snappedCardTop = snap.WindowTop + StandardMargins.Top;
        Assert.Equal(HudDockingCalculator.DefaultEdgePadding, snappedCardLeft, 3);
        Assert.Equal(HudDockingCalculator.DefaultEdgePadding, snappedCardTop, 3);
    }

    [Fact]
    public void SnapAfterDrag_ModeratelyCloseToBottomLeftAndTopRight_HugsThoseCorners()
    {
        // Bottom-Left
        var bl = HudDockingCalculator.SnapAfterDrag(
            150.0 - StandardMargins.Left,
            (LaptopWorkArea.Bottom - 180.0 - 120.0) - StandardMargins.Top,
            ExpandedWindowWidth,
            ExpandedWindowHeight,
            StandardMargins,
            LaptopWorkArea);

        Assert.Equal(HudHorizontalAnchor.Left, bl.Anchor.Horizontal);
        Assert.Equal(HudVerticalAnchor.Bottom, bl.Anchor.Vertical);
        Assert.Equal(HudDockingCalculator.DefaultEdgePadding, bl.WindowLeft + StandardMargins.Left, 3);
        Assert.Equal(LaptopWorkArea.Bottom - HudDockingCalculator.DefaultEdgePadding, bl.WindowTop + ExpandedWindowHeight - StandardMargins.Bottom, 3);

        // Top-Right
        var tr = HudDockingCalculator.SnapAfterDrag(
            (LaptopWorkArea.Right - ExpandedCardWidth - 160.0) - StandardMargins.Left,
            135.0 - StandardMargins.Top,
            ExpandedWindowWidth,
            ExpandedWindowHeight,
            StandardMargins,
            LaptopWorkArea);

        Assert.Equal(HudHorizontalAnchor.Right, tr.Anchor.Horizontal);
        Assert.Equal(HudVerticalAnchor.Top, tr.Anchor.Vertical);
        Assert.Equal(LaptopWorkArea.Right - HudDockingCalculator.DefaultEdgePadding, tr.WindowLeft + ExpandedWindowWidth - StandardMargins.Right, 3);
        Assert.Equal(HudDockingCalculator.DefaultEdgePadding, tr.WindowTop + StandardMargins.Top, 3);
    }

    [Fact]
    public void SnapAfterDrag_TopCenterAndBottomCenter_SnapVerticallyWithoutPullingToCorner()
    {
        // Near top edge, slightly off horizontal center (within 48px center magnet -> centers cleanly)
        double nearCenterCardLeft = (LaptopWorkArea.Width / 2.0) - (ExpandedCardWidth / 2.0) + 22.0;
        var topCenter = HudDockingCalculator.SnapAfterDrag(
            nearCenterCardLeft - StandardMargins.Left,
            45.0 - StandardMargins.Top,
            ExpandedWindowWidth,
            ExpandedWindowHeight,
            StandardMargins,
            LaptopWorkArea);

        Assert.False(topCenter.SnappedHorizontal);
        Assert.True(topCenter.SnappedVertical);
        Assert.Equal(HudHorizontalAnchor.Center, topCenter.Anchor.Horizontal);
        Assert.Equal(HudVerticalAnchor.Top, topCenter.Anchor.Vertical);
        Assert.Equal(LaptopWorkArea.Width / 2.0, topCenter.Anchor.AnchorX, 3);
        Assert.Equal(HudDockingCalculator.DefaultEdgePadding, topCenter.WindowTop + StandardMargins.Top, 3);

        // Near bottom edge, centered
        var bottomCenter = HudDockingCalculator.SnapAfterDrag(
            nearCenterCardLeft - StandardMargins.Left,
            (LaptopWorkArea.Bottom - 180.0 - 50.0) - StandardMargins.Top,
            ExpandedWindowWidth,
            ExpandedWindowHeight,
            StandardMargins,
            LaptopWorkArea);

        Assert.False(bottomCenter.SnappedHorizontal);
        Assert.True(bottomCenter.SnappedVertical);
        Assert.Equal(HudHorizontalAnchor.Center, bottomCenter.Anchor.Horizontal);
        Assert.Equal(HudVerticalAnchor.Bottom, bottomCenter.Anchor.Vertical);
        Assert.Equal(LaptopWorkArea.Bottom - HudDockingCalculator.DefaultEdgePadding, bottomCenter.WindowTop + ExpandedWindowHeight - StandardMargins.Bottom, 3);
    }

    [Fact]
    public void SnapAfterDrag_MiddleRight_HugsRightEdgeWithoutPullingToCorner()
    {
        double cardLeft = LaptopWorkArea.Right - ExpandedCardWidth - 55.0;
        double cardTop = 320.0; // Middle vertically (distTop=320, distBottom=316)

        var snap = HudDockingCalculator.SnapAfterDrag(
            cardLeft - StandardMargins.Left,
            cardTop - StandardMargins.Top,
            ExpandedWindowWidth,
            ExpandedWindowHeight,
            StandardMargins,
            LaptopWorkArea);

        Assert.True(snap.SnappedHorizontal);
        Assert.False(snap.SnappedVertical);
        Assert.Equal(HudHorizontalAnchor.Right, snap.Anchor.Horizontal);
        Assert.Equal(HudVerticalAnchor.Middle, snap.Anchor.Vertical);
        Assert.Equal(LaptopWorkArea.Right - HudDockingCalculator.DefaultEdgePadding, snap.WindowLeft + ExpandedWindowWidth - StandardMargins.Right, 3);
        Assert.Equal(cardTop, snap.WindowTop + StandardMargins.Top, 3);
    }

    [Fact]
    public void SnapAfterDrag_DeadCenter_StaysFreeFloating()
    {
        double cardLeft = (LaptopWorkArea.Width - ExpandedCardWidth) / 2.0;
        double cardTop = (LaptopWorkArea.Height - 180.0) / 2.0;

        var snap = HudDockingCalculator.SnapAfterDrag(
            cardLeft - StandardMargins.Left,
            cardTop - StandardMargins.Top,
            ExpandedWindowWidth,
            ExpandedWindowHeight,
            StandardMargins,
            LaptopWorkArea);

        Assert.False(snap.SnappedHorizontal);
        Assert.False(snap.SnappedVertical);
        Assert.Equal(HudHorizontalAnchor.Center, snap.Anchor.Horizontal);
        Assert.Equal(HudVerticalAnchor.Middle, snap.Anchor.Vertical);
        Assert.Equal(cardLeft, snap.WindowLeft + StandardMargins.Left, 3);
        Assert.Equal(cardTop, snap.WindowTop + StandardMargins.Top, 3);
    }

    [Fact]
    public void BottomRightAnchor_FoldsDownwardIntoCorner_AndUnfoldsUpwardFullyVisible()
    {
        // Dock to bottom-right
        var snap = HudDockingCalculator.SnapAfterDrag(
            (LaptopWorkArea.Right - ExpandedCardWidth - 90.0) - StandardMargins.Left,
            (LaptopWorkArea.Bottom - 180.0 - 90.0) - StandardMargins.Top,
            ExpandedWindowWidth,
            ExpandedWindowHeight,
            StandardMargins,
            LaptopWorkArea);

        double expectedBottom = LaptopWorkArea.Bottom - HudDockingCalculator.DefaultEdgePadding;
        double expectedRight = LaptopWorkArea.Right - HudDockingCalculator.DefaultEdgePadding;

        // 1. Fold to compact Ghost Pill: bottom edge stays pinned in bottom-right corner
        var (pillLeft, pillTop) = HudDockingCalculator.ComputePositionForSize(
            snap.Anchor, ExpandedWindowWidth, CompactWindowHeight, StandardMargins, LaptopWorkArea);
        Assert.Equal(expectedRight, pillLeft + ExpandedWindowWidth - StandardMargins.Right, 3);
        Assert.Equal(expectedBottom, pillTop + CompactWindowHeight - StandardMargins.Bottom, 3);
        Assert.True(pillTop > snap.WindowTop, "Folding at bottom edge should move window downward into corner");

        // 2. Unfold to tall Tasks Drawer: grows upward, bottom stays pinned, top stays on screen
        var (drawerLeft, drawerTop) = HudDockingCalculator.ComputePositionForSize(
            snap.Anchor, ExpandedWindowWidth, TaskDrawerWindowHeight, StandardMargins, LaptopWorkArea);
        double drawerCardTop = drawerTop + StandardMargins.Top;
        double drawerCardBottom = drawerTop + TaskDrawerWindowHeight - StandardMargins.Bottom;
        Assert.Equal(expectedRight, drawerLeft + ExpandedWindowWidth - StandardMargins.Right, 3);
        Assert.Equal(expectedBottom, drawerCardBottom, 3);
        Assert.True(drawerCardTop >= LaptopWorkArea.Top + HudDockingCalculator.DefaultEdgePadding);
    }

    [Fact]
    public void MiddleAnchor_UnfoldingTallDrawerNearLowerHalf_SmartlyClampsToStayFullyVisible_ThenRestores()
    {
        // Place free-floating in middle (anchorY = 480)
        var anchor = new HudDockAnchor(HudHorizontalAnchor.Center, HudVerticalAnchor.Middle, 768.0, 480.0);

        // Open a very tall drawer (card height = 680 -> window height = 732)
        // Centered around 480 would push bottom to 820 > 802 (off-screen!)
        double tallWindowHeight = 732.0;
        var (_, tallTop) = HudDockingCalculator.ComputePositionForSize(
            anchor, ExpandedWindowWidth, tallWindowHeight, StandardMargins, LaptopWorkArea, clampToWorkArea: true);

        double tallCardTop = tallTop + StandardMargins.Top;
        double tallCardBottom = tallTop + tallWindowHeight - StandardMargins.Bottom;
        Assert.True(tallCardTop >= LaptopWorkArea.Top + HudDockingCalculator.DefaultEdgePadding);
        Assert.True(tallCardBottom <= LaptopWorkArea.Bottom - HudDockingCalculator.DefaultEdgePadding);
        Assert.Equal(LaptopWorkArea.Bottom - HudDockingCalculator.DefaultEdgePadding, tallCardBottom, 3);

        // Closing the drawer restores the exact original middle anchor
        var (_, restoredTop) = HudDockingCalculator.ComputePositionForSize(
            anchor, ExpandedWindowWidth, ExpandedWindowHeight, StandardMargins, LaptopWorkArea, clampToWorkArea: true);
        double restoredCenterY = restoredTop + StandardMargins.Top + ((ExpandedWindowHeight - StandardMargins.Vertical) / 2.0);
        Assert.Equal(480.0, restoredCenterY, 3);
    }

    [Fact]
    public void SecondaryMonitor_NegativeAndPositiveOffsets_SnapAndClampToTargetMonitor()
    {
        var rightMonitor = new HudWorkArea(1920.0, 0.0, 1920.0, 1040.0);

        var snap = HudDockingCalculator.SnapAfterDrag(
            (rightMonitor.Right - ExpandedCardWidth - 110.0) - StandardMargins.Left,
            (rightMonitor.Bottom - 180.0 - 110.0) - StandardMargins.Top,
            ExpandedWindowWidth,
            ExpandedWindowHeight,
            StandardMargins,
            rightMonitor);

        Assert.Equal(HudHorizontalAnchor.Right, snap.Anchor.Horizontal);
        Assert.Equal(HudVerticalAnchor.Bottom, snap.Anchor.Vertical);
        Assert.Equal(rightMonitor.Right - HudDockingCalculator.DefaultEdgePadding, snap.WindowLeft + ExpandedWindowWidth - StandardMargins.Right, 3);
        Assert.Equal(rightMonitor.Bottom - HudDockingCalculator.DefaultEdgePadding, snap.WindowTop + ExpandedWindowHeight - StandardMargins.Bottom, 3);
    }

    [Fact]
    public void DraggedOffScreen_ClampsCleanlyInsideWorkArea()
    {
        // Dragged way past bottom-right corner
        var snap = HudDockingCalculator.SnapAfterDrag(
            LaptopWorkArea.Right + 200.0,
            LaptopWorkArea.Bottom + 200.0,
            ExpandedWindowWidth,
            ExpandedWindowHeight,
            StandardMargins,
            LaptopWorkArea);

        Assert.Equal(HudHorizontalAnchor.Right, snap.Anchor.Horizontal);
        Assert.Equal(HudVerticalAnchor.Bottom, snap.Anchor.Vertical);
        Assert.Equal(LaptopWorkArea.Right - HudDockingCalculator.DefaultEdgePadding, snap.WindowLeft + ExpandedWindowWidth - StandardMargins.Right, 3);
        Assert.Equal(LaptopWorkArea.Bottom - HudDockingCalculator.DefaultEdgePadding, snap.WindowTop + ExpandedWindowHeight - StandardMargins.Bottom, 3);
    }

    [Fact]
    public void RenderTransformOrigin_MatchesAllNineDockPositions()
    {
        Assert.Equal((0.0, 0.0), HudDockingCalculator.GetRenderTransformOrigin(HudHorizontalAnchor.Left, HudVerticalAnchor.Top));
        Assert.Equal((1.0, 0.0), HudDockingCalculator.GetRenderTransformOrigin(HudHorizontalAnchor.Right, HudVerticalAnchor.Top));
        Assert.Equal((0.0, 1.0), HudDockingCalculator.GetRenderTransformOrigin(HudHorizontalAnchor.Left, HudVerticalAnchor.Bottom));
        Assert.Equal((1.0, 1.0), HudDockingCalculator.GetRenderTransformOrigin(HudHorizontalAnchor.Right, HudVerticalAnchor.Bottom));
        Assert.Equal((0.5, 0.0), HudDockingCalculator.GetRenderTransformOrigin(HudHorizontalAnchor.Center, HudVerticalAnchor.Top));
        Assert.Equal((0.5, 1.0), HudDockingCalculator.GetRenderTransformOrigin(HudHorizontalAnchor.Center, HudVerticalAnchor.Bottom));
        Assert.Equal((0.0, 0.5), HudDockingCalculator.GetRenderTransformOrigin(HudHorizontalAnchor.Left, HudVerticalAnchor.Middle));
        Assert.Equal((1.0, 0.5), HudDockingCalculator.GetRenderTransformOrigin(HudHorizontalAnchor.Right, HudVerticalAnchor.Middle));
        Assert.Equal((0.5, 0.5), HudDockingCalculator.GetRenderTransformOrigin(HudHorizontalAnchor.Center, HudVerticalAnchor.Middle));
    }
}

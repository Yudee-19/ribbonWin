using RibbonWin.Core;
using Xunit;

namespace RibbonWin.Core.Tests;

public class DragClassifierTests
{
    private static readonly Rect Start = new(100, 8, 900, 500);

    [Fact]
    public void SameSize_Elsewhere_IsMove() =>
        Assert.Equal(DragKind.Move, DragClassifier.Classify(Start, Start with { X = 700, Y = 300 }));

    [Fact]
    public void SizeWithinTolerance_IsMove() =>
        Assert.Equal(DragKind.Move, DragClassifier.Classify(Start, new Rect(400, 12, 903, 498)));

    [Fact]
    public void RightEdgeResize_IsResize() =>
        Assert.Equal(DragKind.Resize, DragClassifier.Classify(Start, Start with { Width = 1200 }));

    [Fact]
    public void LeftEdgeResize_KeepsRightEdge_IsResize() =>
        Assert.Equal(DragKind.Resize, DragClassifier.Classify(Start, new Rect(400, 8, 600, 500)));

    [Fact]
    public void HeightOnlyResize_IsResize() =>
        Assert.Equal(DragKind.Resize, DragClassifier.Classify(Start, Start with { Height = 700 }));

    [Fact]
    public void TopLeftCornerResize_KeepsBottomRight_IsResize() =>
        Assert.Equal(DragKind.Resize, DragClassifier.Classify(Start, new Rect(50, 0, 950, 508)));

    [Fact]
    public void EdgeSnapDuringCaptionDrag_EveryEdgeMoved_IsMove() =>
        // Dragged by the caption to the screen edge: Windows snaps it to the left half (every edge moves).
        Assert.Equal(DragKind.Move, DragClassifier.Classify(Start, new Rect(0, 0, 960, 1040)));
}

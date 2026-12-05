using RibbonWin.Core.Ui;
using Xunit;

namespace RibbonWin.Core.Tests;

public sealed class BrandMarkTests
{
    [Fact]
    public void Fit_ExactBox_MatchesTheWebsiteGeometry()
    {
        // 220 x 200 is the 22 x 20 mark at 10 px a unit.
        var m = BrandMark.Fit(0, 0, 220, 200);
        Assert.Equal(new MarkColumn(0, 20, 60, 160, 20), m.Left);
        Assert.Equal(new MarkColumn(80, 0, 80, 200, 20), m.Focus);
        Assert.Equal(new MarkColumn(180, 20, 40, 160, 20), m.Right);
    }

    [Fact]
    public void Fit_KeepsAspectAndCentres_InAWideBox()
    {
        var m = BrandMark.Fit(10, 0, 400, 100);   // height-bound: 5 px a unit, 110 wide
        Assert.Equal(100, m.Focus.Height);
        Assert.Equal(110, m.Right.Right - m.Left.X, 6);
        Assert.Equal(10 + (400 - 110) / 2.0, m.Left.X, 6);
        Assert.Equal(0, m.Focus.Y);
    }

    [Fact]
    public void Fit_KeepsAspectAndCentres_InATallBox()
    {
        var m = BrandMark.Fit(0, 0, 22, 100);     // width-bound: 1 px a unit, 20 tall
        Assert.Equal(20, m.Focus.Height, 6);
        Assert.Equal(40, m.Focus.Y, 6);
        Assert.Equal(0, m.Left.X, 6);
        Assert.Equal(22, m.Right.Right, 6);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(32)]
    [InlineData(256)]
    public void Snapped_ColumnsAndGapsAreWholePixelsAndAtLeastOne(int size)
    {
        var m = BrandMark.Snapped(0, 0, size, size);
        foreach (var c in m.Columns)
        {
            Assert.Equal(Math.Floor(c.X), c.X);
            Assert.Equal(Math.Floor(c.Y), c.Y);
            Assert.True(c.Width >= 1 && c.Height >= 1, $"{c}");
            Assert.True(c.Radius <= c.Width / 2 && c.Radius <= c.Height / 2, $"{c}");
            Assert.True(c.X >= 0 && c.Right <= size && c.Y >= 0 && c.Bottom <= size, $"{c} outside {size}");
        }
        Assert.True(m.Focus.X - m.Left.Right >= 1);
        Assert.True(m.Right.X - m.Focus.Right >= 1);
    }

    [Fact]
    public void Snapped_At16_KeepsTheShape()
    {
        var m = BrandMark.Snapped(0, 0, 16, 16);
        Assert.True(m.Focus.Width > m.Left.Width && m.Left.Width > m.Right.Width);
        Assert.True(m.Focus.Height > m.Left.Height);
        Assert.Equal(m.Left.Y, m.Right.Y);
        Assert.Equal(m.Left.Height, m.Right.Height);
    }

    [Fact]
    public void Snapped_TinyBox_StillHasThreeColumnsAndTwoGaps()
    {
        var m = BrandMark.Snapped(0, 0, 5, 5);
        Assert.Equal([0.0, 2, 4], m.Columns.Select(c => c.X));
        Assert.All(m.Columns, c => Assert.Equal(1, c.Width));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(32)]
    [InlineData(44)]
    [InlineData(256)]
    public void OnPlate_IsCentredWithinAPixel(int size)
    {
        var m = BrandMark.OnPlate(size);
        double left = m.Left.X, right = size - m.Right.Right;
        double top = m.Focus.Y, bottom = size - m.Focus.Bottom;
        Assert.InRange(Math.Abs(left - right), 0, 1);
        Assert.InRange(Math.Abs(top - bottom), 0, 1);
        Assert.InRange(m.Focus.Height / size, BrandMark.PlateMarkFraction - 1.0 / size, BrandMark.PlateMarkFraction + 1.0 / size);
    }

    [Fact]
    public void Centered_UsesTheRequestedHeight()
    {
        var m = BrandMark.Centered(310, 150, 150);
        Assert.Equal(150, m.Focus.Height);
        Assert.Equal(75, m.Focus.Y);
        Assert.InRange(m.Left.X + (m.Right.Right - m.Left.X) / 2, 309.5, 310.5);
    }

    [Fact]
    public void SurfaceColors_LightUsesDeeperYellowAndNavySides()
    {
        Assert.Equal((BrandMark.YellowOnLight, BrandMark.SideOnLight), BrandMark.SurfaceColors(lightSurface: true));
        Assert.Equal((BrandMark.Yellow, BrandMark.SideOnDark), BrandMark.SurfaceColors(lightSurface: false));
        Assert.Equal(0xFFFFC233u, BrandMark.Yellow);
        Assert.Equal(150u, BrandMark.SideOnNavy >> 24);
    }

    [Fact]
    public void PlateRadius_Is22PercentOfTheSize() => Assert.Equal(22, BrandMark.PlateRadius(100), 6);
}

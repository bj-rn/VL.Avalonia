using Avalonia;
using Avalonia.Headless.XUnit;
using SkiaSharp;
using VL.Avalonia.Skia;
using VL.Skia;

namespace VL.Avalonia.Tests;

// "Screen" for the embedded top level is the host's pixel space, the one notifications arrive in.
public class GammaTopLevelScreenPointTests
{
    private static GammaTopLevelImpl RenderedAt(float x, float y, float scaling)
    {
        var topLevel = new GammaTopLevelImpl(null!);
        topLevel.SetScaling(scaling);
        topLevel.Render(CallerInfo.Default with { ViewportBounds = SKRect.Create(x, y, 400, 300) });
        return topLevel;
    }

    [AvaloniaFact]
    public void Screen_points_include_the_render_offset()
    {
        var topLevel = RenderedAt(100, 50, 2);

        Assert.Equal(new PixelPoint(120, 70), topLevel.PointToScreen(new Point(10, 10)));
        Assert.Equal(new Point(10, 10), topLevel.PointToClient(new PixelPoint(120, 70)));
    }

    [AvaloniaFact]
    public void Without_offset_compensation_screen_points_ignore_the_render_offset()
    {
        var topLevel = RenderedAt(100, 50, 2);
        topLevel.CompensateRenderOffset = false;

        Assert.Equal(new PixelPoint(20, 20), topLevel.PointToScreen(new Point(10, 10)));
        Assert.Equal(new Point(10, 10), topLevel.PointToClient(new PixelPoint(20, 20)));
    }
}

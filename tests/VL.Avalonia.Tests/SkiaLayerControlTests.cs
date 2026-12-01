using System.Numerics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Themes.Fluent;
using SkiaSharp;
using VL.Avalonia.Controls;
using VL.Avalonia.Skia;
using VL.Core;
using VL.Lib.IO.Notifications;
using VL.Lib.Mathematics;
using VL.Skia;
using Keys = VL.Lib.IO.Keys;
using MouseButtons = VL.Lib.IO.MouseButtons;
using RectangleF = Stride.Core.Mathematics.RectangleF;

namespace VL.Avalonia.Tests;

// VL.Skia contract: CallerInfo.Transformation maps layer space to device pixels and ViewportBounds is in
// device pixels, so a layer finds its area as inverse(Transformation).MapRect(ViewportBounds) and maps
// notification positions with the same inverse.
public class SkiaLayerControlTests
{
    private const int Precision = 3;
    private static readonly NodeContext NoContext = null!;
    private static readonly Rect Control = new(0, 0, 200, 100);

    // Layer bounds (x, y, width, height), then the control's position and the render scaling.
    public static TheoryData<float, float, float, float, float, float, float> LayerBoundsCases => new()
    {
        // Control at the origin, unscaled, layer bounds in pixels: already right before the fix.
        { 0, 0, 200, 100, 0, 0, 1 },
        { 0, 0, 2, 1, 0, 0, 1 },
        { 10, 20, 4, 2, 0, 0, 1 },
        { 0, 0, 200, 100, 50, 30, 1 },
        { 0, 0, 2, 1, 50, 30, 2 },
    };

    [Theory]
    [MemberData(nameof(LayerBoundsCases))]
    public void Layer_sees_its_layer_bounds_and_the_control_centre_at_their_centre(
        float lx, float ly, float lw, float lh, float x, float y, float scaling)
    {
        var layerBounds = new RectangleF(lx, ly, lw, lh);
        var layer = new RecordingLayer();

        Render(new SkiaLayerDrawingOperation(layer, layerBounds, Control, SizeMode.FitIn, RectangleAnchor.Center, scaling), x, y, scaling);

        var caller = Assert.Single(layer.Rendered);
        AssertRect(SKRect.Create(lx, ly, lw, lh), AreaOf(caller));
        Assert.Equal(scaling, caller.Scaling);
        AssertPoint(new SKPoint(lx + lw / 2, ly + lh / 2), Map(caller, scaling * (x + 100), scaling * (y + 50)));
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(50, 30, 1)]
    [InlineData(50, 30, 2)]
    public void Layer_without_bounds_sees_the_control_area(float x, float y, float scaling)
    {
        var layer = new RecordingLayer();

        Render(new SkiaLayerDrawingOperation(layer, null, Control, SizeMode.FitIn, RectangleAnchor.Center, scaling), x, y, scaling);

        var caller = Assert.Single(layer.Rendered);
        AssertRect(SKRect.Create(0, 0, 200, 100), AreaOf(caller));
        Assert.Equal(scaling, caller.Scaling);
    }

    [Fact]
    public void Layer_operation_publishes_the_geometry_it_renders_with()
    {
        var layer = new RecordingLayer();
        SkiaLayerRenderInfo? published = null;

        Render(new SkiaLayerDrawingOperation(layer, new RectangleF(0, 0, 2, 1), Control, SizeMode.FitIn, RectangleAnchor.Center, 2, i => published = i), 50, 30, 2);

        var caller = Assert.Single(layer.Rendered);
        Assert.NotNull(published);
        Assert.Equal(caller.Transformation, published.Transformation);
        Assert.Equal(caller.ViewportBounds, published.ViewportBounds);
        Assert.Equal(caller.Scaling, published.Scaling);
    }

    public static TheoryData<string> Kinds => new() { "image", "picture", "layer", "layer without bounds" };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Drawing_is_clipped_to_the_control(string kind)
    {
        // AutoWidth on content 4x wider than the 32x32 control draws far past its left and right edges.
        var control = new Rect(0, 0, 32, 32);
        using var bitmap = new SKBitmap(64, 64);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        using var source = new SKBitmap(8, 2);
        source.Erase(SKColors.Red);
        using var image = SKImage.FromBitmap(source);
        using var recorder = new SKPictureRecorder();
        recorder.BeginRecording(new SKRect(0, 0, 8, 2)).DrawColor(SKColors.Red);
        using var picture = recorder.EndRecording();

        ICustomDrawOperation op = kind switch
        {
            "image" => new SkiaImageDrawingOperation(image, control, SizeMode.AutoWidth, RectangleAnchor.Center),
            "picture" => new SkiaPictureDrawingOperation(picture, control, SizeMode.AutoWidth, RectangleAnchor.Center),
            "layer" => new SkiaLayerDrawingOperation(new FillLayer(new SKRect(0, 0, 8, 2)), new RectangleF(0, 0, 8, 2), control, SizeMode.AutoWidth, RectangleAnchor.Center, 1),
            _ => new SkiaLayerDrawingOperation(new FillLayer(new SKRect(-100, -100, 100, 100)), null, control, SizeMode.AutoWidth, RectangleAnchor.Center, 1),
        };
        op.Render(SkiaDrawingOperationTests.CreateContext(canvas));

        Assert.Equal(SKColors.Red, bitmap.GetPixel(16, 16));
        Assert.Equal(0, bitmap.GetPixel(40, 16).Alpha);
    }

    [AvaloniaFact]
    public void Controls_draw_at_their_own_origin_not_at_their_parent_offset()
    {
        var layer = new RecordingLayer();
        var node = new SkiaLayerControlWrapper(NoContext);
        node.SetLayer(new Optional<ILayer>(layer));
        node.SetLayerBounds(new RectangleF(0, 0, 10, 5));
        node.SetSizeMode(SizeMode.FitIn);
        var window = Host(node.Output, 50, 30, 100, 50);

        RenderControl(node.Output, 50, 30);

        // The drawing context is already at the control's origin, so the layer covers 50,30 - 150,80.
        AssertRect(SKRect.Create(50, 30, 100, 50), Assert.Single(layer.Rendered).ViewportBounds);

        window.Close();
        node.Dispose();
    }

    [AvaloniaFact]
    public void Notifications_reach_the_layer_in_the_space_it_was_rendered_in()
    {
        var layer = new RecordingLayer();
        var node = new SkiaLayerControlWrapper(NoContext);
        node.SetLayer(new Optional<ILayer>(layer));
        node.SetLayerBounds(new RectangleF(0, 0, 10, 5));
        node.SetSizeMode(SizeMode.FitIn);
        var window = Host(node.Output, 50, 30, 100, 50);
        RenderControl(node.Output, 50, 30);

        node.NotifyLayer(new MouseDownNotification(new Vector2(100, 55), new Vector2(400, 300), MouseButtons.Left, Keys.None, null!));

        var (_, caller) = Assert.Single(layer.Notified);
        AssertPoint(new SKPoint(5, 2.5f), Map(caller, 100, 55));
        AssertRect(SKRect.Create(0, 0, 10, 5), AreaOf(caller));

        window.Close();
        node.Dispose();
    }

    [AvaloniaFact]
    public void Before_the_first_render_only_notifications_without_position_are_forwarded()
    {
        var layer = new RecordingLayer();
        var node = new SkiaLayerControlWrapper(NoContext);
        node.SetLayer(new Optional<ILayer>(layer));

        node.NotifyLayer(new MouseDownNotification(new Vector2(100, 55), new Vector2(400, 300), MouseButtons.Left, Keys.None, null!));
        node.NotifyLayer(new KeyDownNotification(Keys.A, Keys.None, null!));

        Assert.IsType<KeyDownNotification>(Assert.Single(layer.Notified).Notification);

        node.Dispose();
    }

    [AvaloniaFact]
    public void Detaching_the_control_forgets_the_rendered_geometry()
    {
        var node = new SkiaLayerControlWrapper(NoContext);
        node.SetLayer(new Optional<ILayer>(new RecordingLayer()));
        var window = Host(node.Output, 50, 30, 100, 50);
        RenderControl(node.Output, 50, 30);
        Assert.NotNull(node.Output.RenderInfo);

        ((Canvas)window.Content!).Children.Clear();

        Assert.Null(node.Output.RenderInfo);

        window.Close();
        node.Dispose();
    }

    [Fact]
    public void Render_info_translates_into_the_host_pixel_space()
    {
        var info = SkiaLayerRenderInfo.Create(SKMatrix.CreateScale(2, 2), SKRect.Create(0, 0, 10, 5), 2)
            .Translate(100, 50);

        Assert.Equal(SKRect.Create(100, 50, 20, 10), info.ViewportBounds);
        Assert.Equal(new SKPoint(110, 55), info.Transformation.MapPoint(5, 2.5f));
        Assert.Equal(2, info.Scaling);
    }

    private static void Render(ICustomDrawOperation op, float x, float y, float scaling)
    {
        using var bitmap = new SKBitmap(8, 8);
        using var canvas = new SKCanvas(bitmap);
        canvas.Scale(scaling);
        canvas.Translate(x, y);
        op.Render(SkiaDrawingOperationTests.CreateContext(canvas));
    }

    // Runs the control's Render the way Avalonia's compositor would: on a canvas already translated to
    // the control's position.
    private static void RenderControl(Visual control, float x, float y)
    {
        using var bitmap = new SKBitmap(8, 8);
        using var canvas = new SKCanvas(bitmap);
        canvas.Translate(x, y);

        var impl = DispatchProxy.Create<IDrawingContextImpl, SkiaDrawingOperationTests.DrawingContextProxy>();
        ((SkiaDrawingOperationTests.DrawingContextProxy)(object)impl).Feature = new SkiaDrawingOperationTests.FakeLease(canvas);
        using var context = (DrawingContext)Activator.CreateInstance(
            typeof(DrawingContext).Assembly.GetType("Avalonia.Media.PlatformDrawingContext")!,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new object[] { impl, false },
            null
        )!;
        control.Render(context);
    }

    private static Window Host(Control control, double x, double y, double width, double height)
    {
        control.Width = width;
        control.Height = height;
        Canvas.SetLeft(control, x);
        Canvas.SetTop(control, y);
        // A window is a root: its content is styled when set, so the theme has to come first.
        var window = new Window { Width = 400, Height = 300 };
        window.Styles.Add(new FluentTheme());
        window.Content = new Canvas { Children = { control } };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private static SKRect AreaOf(CallerInfo caller)
    {
        Assert.True(caller.Transformation.TryInvert(out var inverse));
        return inverse.MapRect(caller.ViewportBounds);
    }

    private static SKPoint Map(CallerInfo caller, float x, float y)
    {
        Assert.True(caller.Transformation.TryInvert(out var inverse));
        return inverse.MapPoint(x, y);
    }

    private static void AssertRect(SKRect expected, SKRect actual)
    {
        Assert.Equal(expected.Left, actual.Left, Precision);
        Assert.Equal(expected.Top, actual.Top, Precision);
        Assert.Equal(expected.Right, actual.Right, Precision);
        Assert.Equal(expected.Bottom, actual.Bottom, Precision);
    }

    private static void AssertPoint(SKPoint expected, SKPoint actual)
    {
        Assert.Equal(expected.X, actual.X, Precision);
        Assert.Equal(expected.Y, actual.Y, Precision);
    }

    private sealed class RecordingLayer : ILayer
    {
        public readonly List<CallerInfo> Rendered = new();
        public readonly List<(INotification Notification, CallerInfo Caller)> Notified = new();

        public Stride.Core.Mathematics.RectangleF? Bounds => null;

        public void Render(CallerInfo caller) => Rendered.Add(caller);

        public bool Notify(INotification notification, CallerInfo caller)
        {
            Notified.Add((notification, caller));
            return false;
        }
    }

    private sealed class FillLayer(SKRect rect) : ILayer
    {
        public Stride.Core.Mathematics.RectangleF? Bounds => null;

        public void Render(CallerInfo caller)
        {
            using var paint = new SKPaint { Color = SKColors.Red };
            caller.Canvas.DrawRect(rect, paint);
        }

        public bool Notify(INotification notification, CallerInfo caller) => false;
    }
}

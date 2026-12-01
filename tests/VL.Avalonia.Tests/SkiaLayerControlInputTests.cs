using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media;
using Avalonia.Threading;
using SkiaSharp;
using VL.Avalonia.Controls;
using VL.Avalonia.Skia;
using VL.Core;
using VL.Lib.IO.Notifications;
using VL.Lib.Mathematics;
using VL.Skia;
using static VL.Avalonia.Tests.SkiaLayerControlTests;
using Keys = VL.Lib.IO.Keys;
using MouseButtons = VL.Lib.IO.MouseButtons;
using RectangleF = Stride.Core.Mathematics.RectangleF;

namespace VL.Avalonia.Tests;

// SkiaLayerControl sends its own Avalonia input to the layer, in surface pixels, with the geometry the
// layer was rendered with. The control is at 50,30 (100x50) and shows layer space 0,0 - 10,5, so the
// window point 100,55 is the layer point 5,2.5.
public class SkiaLayerControlInputTests
{
    private static readonly NodeContext NoContext = null!;
    private static readonly Point Centre = new(100, 55);

    private sealed class Fixture : IDisposable
    {
        public readonly RecordingLayer Layer = new();
        public readonly SkiaLayerControlWrapper Node = new(NoContext);
        public readonly Window Window;
        // Per test: a contact left held on a shared device would leak into the next test.
        public readonly TouchDevice TouchDevice = new();

        public Fixture(bool render = true)
        {
            Node.SetLayer(new Optional<ILayer>(Layer));
            Node.SetLayerBounds(new RectangleF(0, 0, 10, 5));
            Node.SetSizeMode(SizeMode.FitIn);
            Window = Host(Node.Output, 50, 30, 100, 50);
            if (render)
                RenderControl(Node.Output, 50, 30);
        }

        public SkiaLayerControl Control => Node.Output;

        public void Dispose()
        {
            Window.Close();
            Node.Dispose();
        }
    }

    private static List<T> Received<T>(RecordingLayer layer) => layer.Notified.Select(n => n.Notification).OfType<T>().ToList();

    private static List<string> Mouse(RecordingLayer layer) => Received<MouseNotification>(layer)
        .Select(n => n switch
        {
            MouseDownNotification d => $"Down {d.Buttons}",
            MouseUpNotification u => $"Up {u.Buttons}",
            MouseMoveNotification => "Move",
            _ => n.GetType().Name,
        })
        .ToList();

    private static SKPoint InLayer(RecordingLayer layer, INotification notification)
    {
        var (n, caller) = layer.Notified.Single(x => ReferenceEquals(x.Notification, notification));
        var position = ((NotificationWithPosition)n).Position;
        return Map(caller, position.X, position.Y);
    }

    private static void Touch(Fixture f, RawPointerEventType type, Point position, long id = 1)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        f.Window.PlatformImpl!.Input!(new RawTouchEventArgs(f.TouchDevice, 0, f.Window, type, position, RawInputModifiers.None, id));
    }

    [AvaloniaFact]
    public void Mouse_down_move_and_up_reach_the_layer_in_its_own_space()
    {
        using var f = new Fixture();

        f.Window.MouseDown(Centre, MouseButton.Left);
        f.Window.MouseMove(new Point(110, 55), RawInputModifiers.LeftMouseButton);
        f.Window.MouseUp(new Point(110, 55), MouseButton.Left);

        Assert.Equal(["Down Left", "Move", "Up Left"], Mouse(f.Layer));
        var down = Received<MouseDownNotification>(f.Layer).Single();
        var up = Received<MouseUpNotification>(f.Layer).Single();
        AssertPoint(new SKPoint(5, 2.5f), InLayer(f.Layer, down));
        AssertPoint(new SKPoint(6, 2.5f), InLayer(f.Layer, up));
        AssertRect(SKRect.Create(0, 0, 10, 5), AreaOf(f.Layer.Notified.Single(n => n.Notification == down).Caller));
        Assert.Equal(new Stride.Core.Mathematics.Vector2(400, 300), down.ClientArea);
        Assert.Same(f.Control, Assert.IsType<SkiaLayerControl.LayerSpaceSender>(down.Sender).Control);
    }

    private static void AssertWorld(SKPoint expected, INotificationWithSpacePositions notification)
        => AssertPoint(expected, new SKPoint(notification.PositionInWorldSpace.X, notification.PositionInWorldSpace.Y));

    // VL's Mouse/Touch nodes read PositionInWorldSpace, which VL derives from the notification's sender.
    [AvaloniaFact]
    public void World_positions_are_in_the_layer_space()
    {
        using var f = new Fixture();

        f.Window.MouseDown(Centre, MouseButton.Left);
        f.Window.MouseUp(new Point(110, 40), MouseButton.Left);
        f.Window.MouseWheel(new Point(60, 70), new Vector(0, 1));
        Touch(f, RawPointerEventType.TouchBegin, new Point(140, 35));

        AssertWorld(new SKPoint(5, 2.5f), Received<MouseDownNotification>(f.Layer).Single());
        AssertWorld(new SKPoint(6, 1), Received<MouseUpNotification>(f.Layer).Single());
        AssertWorld(new SKPoint(1, 4), Received<MouseWheelNotification>(f.Layer).Single());
        AssertWorld(new SKPoint(9, 0.5f), Received<TouchNotification>(f.Layer).Single());
    }

    // Guard: a VL.Skia transform inside the layer replaces the sender and still maps into its own space.
    [AvaloniaFact]
    public void A_transform_inside_the_layer_maps_world_positions_into_its_own_space()
    {
        using var f = new Fixture();
        var inner = new RecordingLayer();
        var transform = new TransformUpstream();
        transform.Update(inner, SKMatrix.CreateScale(2, 2), out var layer);
        f.Node.SetLayer(new Optional<ILayer>(layer));
        RenderControl(f.Control, 50, 30);

        f.Window.MouseDown(Centre, MouseButton.Left);

        AssertWorld(new SKPoint(2.5f, 1.25f), Received<MouseDownNotification>(inner).Single());
    }

    [AvaloniaFact]
    public void Clicks_outside_the_control_dont_reach_the_layer()
    {
        using var f = new Fixture();

        f.Window.MouseDown(new Point(10, 10), MouseButton.Left);
        f.Window.MouseUp(new Point(10, 10), MouseButton.Left);

        Assert.Empty(Received<MouseNotification>(f.Layer));
    }

    [AvaloniaFact]
    public void Clicks_on_a_control_on_top_dont_reach_the_layer()
    {
        using var f = new Fixture();
        var cover = new Border { Background = Brushes.Red, Width = 100, Height = 50 };
        Canvas.SetLeft(cover, 50);
        Canvas.SetTop(cover, 30);
        ((Canvas)f.Window.Content!).Children.Add(cover);
        f.Window.UpdateLayout();

        f.Window.MouseDown(Centre, MouseButton.Left);
        f.Window.MouseUp(Centre, MouseButton.Left);

        Assert.Empty(Received<MouseNotification>(f.Layer));
    }

    [AvaloniaFact]
    public void A_second_button_pressed_while_one_is_held_reaches_the_layer()
    {
        using var f = new Fixture();

        f.Window.MouseDown(Centre, MouseButton.Left);
        f.Window.MouseDown(Centre, MouseButton.Right, RawInputModifiers.LeftMouseButton);
        f.Window.MouseUp(Centre, MouseButton.Right, RawInputModifiers.LeftMouseButton);
        f.Window.MouseUp(Centre, MouseButton.Left);

        Assert.Equal(["Down Left", "Down Right", "Up Right", "Up Left"], Mouse(f.Layer).Where(m => m != "Move"));
    }

    [AvaloniaFact]
    public void Losing_the_pointer_capture_releases_held_buttons()
    {
        using var f = new Fixture();
        IPointer? pointer = null;
        f.Control.PointerPressed += (_, e) => pointer = e.Pointer;

        f.Window.MouseDown(Centre, MouseButton.Left);
        pointer!.Capture(null);

        Assert.Equal(["Down Left", "Up Left"], Mouse(f.Layer).Where(m => m != "Move"));
    }

    [AvaloniaTheory]
    [InlineData(0, 1, 100, 0)]
    [InlineData(0, -1.2, -120, 0)]
    [InlineData(1, 0, 0, -100)]
    public void Wheel_deltas_reach_the_layer_as_the_host_would_send_them(double x, double y, int vertical, int horizontal)
    {
        using var f = new Fixture();

        f.Window.MouseWheel(Centre, new Vector(x, y));

        var wheels = Received<MouseNotification>(f.Layer)
            .Where(n => n is MouseWheelNotification or MouseHorizontalWheelNotification)
            .ToList();
        var expected = new List<(bool, int)>();
        if (vertical != 0)
            expected.Add((false, vertical));
        if (horizontal != 0)
            expected.Add((true, horizontal));
        Assert.Equal(expected, wheels.Select(w => w switch
        {
            MouseHorizontalWheelNotification h => (true, h.WheelDelta),
            MouseWheelNotification v => (false, v.WheelDelta),
            _ => throw new InvalidOperationException(),
        }));
        AssertPoint(new SKPoint(5, 2.5f), InLayer(f.Layer, wheels[0]));
    }

    [AvaloniaFact]
    public void Clicking_the_control_gives_it_keyboard_focus()
    {
        using var f = new Fixture();

        f.Window.MouseDown(Centre, MouseButton.Left);

        Assert.True(f.Control.IsFocused);
    }

    [AvaloniaFact]
    public void Keys_reach_the_layer_only_while_the_control_has_focus()
    {
        using var f = new Fixture();
        f.Window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
        Assert.Empty(Received<KeyNotification>(f.Layer));

        f.Control.Focus();
        f.Window.KeyPress(Key.A, RawInputModifiers.Shift, PhysicalKey.A, "A");
        f.Window.KeyRelease(Key.A, RawInputModifiers.Shift, PhysicalKey.A, "A");

        var keys = Received<KeyNotification>(f.Layer);
        Assert.Collection(
            keys,
            n => Assert.Equal((Keys.A, Keys.Shift), (Assert.IsType<KeyDownNotification>(n).KeyCode, n.ModifierKeys)),
            n => Assert.Equal((Keys.A, Keys.Shift), (Assert.IsType<KeyUpNotification>(n).KeyCode, n.ModifierKeys)));
    }

    [AvaloniaTheory]
    [InlineData(Key.Back, '\b')]
    [InlineData(Key.Enter, '\r')]
    [InlineData(Key.Escape, '\u001b')]
    public void Keys_without_text_also_reach_the_layer_as_key_presses(Key key, char expected)
    {
        using var f = new Fixture();
        f.Control.Focus();

        f.Window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);

        Assert.Equal([expected], Received<KeyPressNotification>(f.Layer).Select(n => n.KeyChar));
    }

    [AvaloniaFact]
    public void Text_input_reaches_the_layer_as_key_presses()
    {
        using var f = new Fixture();
        f.Control.Focus();

        f.Window.KeyTextInput("hé");

        Assert.Equal(['h', 'é'], Received<KeyPressNotification>(f.Layer).Select(n => n.KeyChar));
    }

    public static TheoryData<Keys> HostKeys()
    {
        var data = new TheoryData<Keys>();
        foreach (var key in Enum.GetValues<Keys>().Where(k => (k & Keys.Modifiers) == 0).Distinct().Order())
        {
            if (key != Keys.None && KeyUtils.ToKey(key) != Key.None)
                data.Add(key);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(HostKeys))]
    public void Host_keys_come_back_unchanged_after_the_trip_through_Avalonia(Keys key)
    {
        var expected = key switch
        {
            // Avalonia only knows left and right modifier keys; WinForms reports the generic one.
            Keys.LShiftKey or Keys.RShiftKey => Keys.ShiftKey,
            Keys.LControlKey or Keys.RControlKey => Keys.ControlKey,
            Keys.LMenu or Keys.RMenu => Keys.Menu,
            _ => key,
        };

        Assert.Equal(expected, SkiaLayerInput.ToVL(KeyUtils.ToKey(key)));
    }

    [AvaloniaFact]
    public void Touch_contacts_reach_the_layer_in_its_own_space()
    {
        using var f = new Fixture();

        Touch(f, RawPointerEventType.TouchBegin, Centre);
        Touch(f, RawPointerEventType.TouchUpdate, new Point(110, 55));
        Touch(f, RawPointerEventType.TouchEnd, new Point(110, 55));

        var touches = Received<TouchNotification>(f.Layer);
        Assert.Equal(
            [TouchNotificationKind.TouchDown, TouchNotificationKind.TouchMove, TouchNotificationKind.TouchUp],
            touches.Select(t => t.Kind));
        Assert.Single(touches.Select(t => t.Id).Distinct());
        AssertPoint(new SKPoint(5, 2.5f), InLayer(f.Layer, touches[0]));
        AssertPoint(new SKPoint(6, 2.5f), InLayer(f.Layer, touches[2]));
        // Touch isn't promoted to mouse input.
        Assert.Empty(Received<MouseNotification>(f.Layer));
    }

    [AvaloniaFact]
    public void A_cancelled_touch_ends_the_contact()
    {
        using var f = new Fixture();

        Touch(f, RawPointerEventType.TouchBegin, Centre);
        Touch(f, RawPointerEventType.TouchCancel, Centre);

        Assert.Equal(
            [TouchNotificationKind.TouchDown, TouchNotificationKind.TouchUp],
            Received<TouchNotification>(f.Layer).Select(t => t.Kind));
    }

    [AvaloniaFact]
    public void Hiding_the_control_releases_held_input()
    {
        using var f = new Fixture();
        f.Window.MouseDown(Centre, MouseButton.Left);
        Touch(f, RawPointerEventType.TouchBegin, Centre, 7);

        f.Control.IsVisible = false;
        f.Window.MouseMove(new Point(110, 55), RawInputModifiers.LeftMouseButton);
        Touch(f, RawPointerEventType.TouchUpdate, new Point(110, 55), 7);

        Assert.Equal(["Down Left", "Up Left"], Mouse(f.Layer).Where(m => m != "Move"));
        Assert.Equal(
            [TouchNotificationKind.TouchDown, TouchNotificationKind.TouchUp],
            Received<TouchNotification>(f.Layer).Select(t => t.Kind));
    }

    [AvaloniaFact]
    public void Hiding_a_parent_releases_held_input()
    {
        using var f = new Fixture();
        f.Window.MouseDown(Centre, MouseButton.Left);

        // Avalonia keeps the capture and there's no visibility change on the control itself, so the
        // input ends with the next captured event instead of going on.
        ((Canvas)f.Window.Content!).IsVisible = false;
        f.Window.MouseMove(new Point(110, 55), RawInputModifiers.LeftMouseButton);

        Assert.Equal(["Down Left", "Up Left"], Mouse(f.Layer));
    }

    [AvaloniaFact]
    public void A_hidden_control_gets_no_keys()
    {
        using var f = new Fixture();
        f.Control.Focus();
        f.Control.IsVisible = false;

        f.Window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
        f.Window.KeyTextInput("a");

        Assert.Empty(Received<KeyNotification>(f.Layer));
    }

    [AvaloniaFact]
    public void Replacing_the_layer_releases_held_input_on_the_old_layer()
    {
        using var f = new Fixture();
        f.Window.MouseDown(Centre, MouseButton.Left);
        var next = new RecordingLayer();

        f.Node.SetLayer(new Optional<ILayer>(next));
        f.Window.MouseUp(Centre, MouseButton.Left);

        Assert.Equal(["Down Left", "Up Left"], Mouse(f.Layer).Where(m => m != "Move"));
        Assert.Empty(Received<MouseDownNotification>(next).Concat<MouseNotification>(Received<MouseUpNotification>(next)));
    }

    [AvaloniaFact]
    public void Disconnecting_the_layer_releases_held_input()
    {
        using var f = new Fixture();
        f.Window.MouseDown(Centre, MouseButton.Left);

        f.Node.SetLayer(default);

        Assert.Equal(["Down Left", "Up Left"], Mouse(f.Layer).Where(m => m != "Move"));
    }

    [AvaloniaFact]
    public void Detaching_the_control_releases_held_input()
    {
        using var f = new Fixture();
        f.Window.MouseDown(Centre, MouseButton.Left);

        ((Canvas)f.Window.Content!).Children.Clear();

        Assert.Equal(["Down Left", "Up Left"], Mouse(f.Layer).Where(m => m != "Move"));
    }

    [AvaloniaFact]
    public void Before_the_first_render_only_input_without_position_reaches_the_layer()
    {
        using var f = new Fixture(render: false);

        f.Window.MouseDown(Centre, MouseButton.Left);
        f.Window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");

        Assert.Empty(Received<NotificationWithPosition>(f.Layer));
        Assert.Single(Received<KeyDownNotification>(f.Layer));
    }

    [AvaloniaFact]
    public void The_mouse_entering_and_leaving_the_control_reaches_the_layer_as_focus()
    {
        using var f = new Fixture();

        f.Window.MouseMove(Centre);
        f.Window.MouseMove(new Point(10, 10));

        Assert.Equal(
            [typeof(GotFocusNotification), typeof(LostFocusNotification)],
            f.Layer.Notified.Select(n => n.Notification).Where(n => n is GotFocusNotification or LostFocusNotification).Select(n => n.GetType()));
    }
}

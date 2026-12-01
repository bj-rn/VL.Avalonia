using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SkiaSharp;
using VL.Lib.IO;
using VL.Lib.IO.Notifications;
using VL.Skia;
using Keys = VL.Lib.IO.Keys;
using MouseButtons = VL.Lib.IO.MouseButtons;
using Vector2 = Stride.Core.Mathematics.Vector2;

namespace VL.Avalonia.Skia
{
    // Sends the control's own Avalonia input to the layer, the way a VL.Skia renderer would: positions in
    // device pixels of the surface, together with the geometry the layer was last rendered with.
    public partial class SkiaLayerControl
    {
        private readonly record struct HeldTouch(Vector2 Position, bool Primary);

        private static readonly MouseButtons[] allButtons =
        [
            MouseButtons.Left,
            MouseButtons.Right,
            MouseButtons.Middle,
            MouseButtons.XButton1,
            MouseButtons.XButton2,
        ];

        private readonly Dictionary<int, HeldTouch> heldTouches = new();
        private MouseButtons pressedButtons;
        private Vector2 pointerPosition;
        private Vector2 clientArea;
        private float pointerScaling = 1f;
        private Keys modifiers;

        private bool Notify(INotification notification) => Notify(Layer, notification);

        private bool Notify(ILayer? target, INotification notification)
        {
            if (target is null)
                return false;

            var info = RenderInfo;
            if (notification is NotificationWithPosition)
            {
                // Without a render there's no geometry to map positions into the layer's space.
                if (info is null || !info.Transformation.TryInvert(out var inverse))
                    return false;

                notification = notification.WithSender(new LayerSpaceSender(this, inverse));
            }

            var caller = info?.ApplyTo(CallerInfo.Default) ?? CallerInfo.Default;
            return target.Notify(notification, caller) || notification.Handled;
        }

        /// <summary>
        /// The sender of positional notifications. VL derives <see cref="INotificationWithSpacePositions.PositionInWorldSpace"/>
        /// from it, so it maps device pixels into the layer's space, like VL.Skia's SetSpace does.
        /// </summary>
        internal sealed class LayerSpaceSender(SkiaLayerControl control, SKMatrix inverse) : IProjectionSpace, IWorldSpace2d
        {
            public SkiaLayerControl Control => control;

            public Vector2 MapFromPixels(INotificationWithPosition notification)
            {
                var p = inverse.MapPoint(notification.Position.X, notification.Position.Y);
                return new Vector2(p.X, p.Y);
            }

            public void MapFromPixels(INotificationWithPosition notification, out Vector2 inNormalizedProjection, out Vector2 inProjection)
                => SpaceHelpers.DoMapFromPixels(notification.Position, notification.ClientArea, out inNormalizedProjection, out inProjection);
        }

        private bool TryAccept(PointerEventArgs e)
        {
            if (!IsEffectivelyVisible)
            {
                EndInput(Layer);
                return false;
            }

            if (Layer is null || RenderInfo is null || TopLevel.GetTopLevel(this) is not { } topLevel)
                return false;

            pointerScaling = (float)topLevel.RenderScaling;
            var position = e.GetPosition(topLevel);
            pointerPosition = new Vector2((float)position.X, (float)position.Y) * pointerScaling;
            clientArea = new Vector2((float)topLevel.ClientSize.Width, (float)topLevel.ClientSize.Height) * pointerScaling;
            modifiers = e.KeyModifiers.ToVL();
            return true;
        }

        /// <summary>
        /// Releases held buttons and touches on <paramref name="target"/>, e.g. when the layer is replaced
        /// or the control stops receiving input.
        /// </summary>
        private void EndInput(ILayer? target)
        {
            ReleaseButtons(target);

            if (heldTouches.Count == 0)
                return;

            var touches = heldTouches.ToArray();
            heldTouches.Clear();
            foreach (var (id, touch) in touches)
                Notify(target, Touch(TouchNotificationKind.TouchUp, id, touch));
        }

        private bool ReleaseButtons(ILayer? target)
        {
            var released = pressedButtons;
            pressedButtons = MouseButtons.None;

            var handled = false;
            foreach (var button in allButtons)
            {
                if (released.HasFlag(button))
                    handled |= Notify(target, new MouseUpNotification(pointerPosition, clientArea, button, modifiers, this));
            }
            return handled;
        }

        private bool UpdateButtons(MouseButtons buttons)
        {
            var previous = pressedButtons;
            pressedButtons = buttons;

            var handled = false;
            foreach (var button in allButtons)
            {
                if (previous.HasFlag(button) && !buttons.HasFlag(button))
                    handled |= Notify(new MouseUpNotification(pointerPosition, clientArea, button, modifiers, this));
            }
            foreach (var button in allButtons)
            {
                if (!previous.HasFlag(button) && buttons.HasFlag(button))
                    handled |= Notify(new MouseDownNotification(pointerPosition, clientArea, button, modifiers, this));
            }
            return handled;
        }

        private TouchNotification Touch(TouchNotificationKind kind, int id, HeldTouch touch)
            => new(kind, touch.Position, clientArea, id, touch.Primary, Vector2.Zero, 0, modifiers, this);

        private static bool IsTouch(PointerEventArgs e) => e.Pointer.Type == PointerType.Touch;

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!TryAccept(e))
                return;

            if (IsTouch(e))
            {
                var touch = new HeldTouch(pointerPosition, e.Pointer.IsPrimary);
                heldTouches[e.Pointer.Id] = touch;
                e.Handled |= Notify(Touch(TouchNotificationKind.TouchDown, e.Pointer.Id, touch));
            }
            else
            {
                e.Handled |= UpdateButtons(e.GetCurrentPoint(this).Properties.PressedButtons());
            }
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!TryAccept(e))
                return;

            if (IsTouch(e))
            {
                if (heldTouches.TryGetValue(e.Pointer.Id, out var touch))
                {
                    touch = touch with { Position = pointerPosition };
                    heldTouches[e.Pointer.Id] = touch;
                    e.Handled |= Notify(Touch(TouchNotificationKind.TouchMove, e.Pointer.Id, touch));
                }
            }
            else
            {
                var handled = Notify(new MouseMoveNotification(pointerPosition, clientArea, modifiers, this));
                // Avalonia reports a button pressed while another one is held as a move.
                handled |= UpdateButtons(e.GetCurrentPoint(this).Properties.PressedButtons());
                e.Handled |= handled;
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (!TryAccept(e))
                return;

            if (IsTouch(e))
            {
                if (heldTouches.Remove(e.Pointer.Id, out var touch))
                {
                    touch = touch with { Position = pointerPosition };
                    e.Handled |= Notify(Touch(TouchNotificationKind.TouchUp, e.Pointer.Id, touch));
                }
            }
            else
            {
                e.Handled |= UpdateButtons(e.GetCurrentPoint(this).Properties.PressedButtons());
            }
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            if (!TryAccept(e))
                return;

            // The inverse of GammaTopLevelImpl's mapping, so host wheel deltas round-trip unchanged.
            // Avalonia's horizontal delta has the opposite sign of WM_MOUSEHWHEEL.
            var handled = false;
            if (e.Delta.Y != 0)
                handled |= Notify(new MouseWheelNotification(pointerPosition, clientArea, WheelDelta(e.Delta.Y), modifiers, this));
            if (e.Delta.X != 0)
                handled |= Notify(new MouseHorizontalWheelNotification(pointerPosition, clientArea, WheelDelta(-e.Delta.X), modifiers, this));
            e.Handled |= handled;
        }

        private int WheelDelta(double delta) => (int)Math.Round(delta * 100 * pointerScaling);

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);

            if (e.Pointer.Type == PointerType.Touch)
            {
                if (heldTouches.Remove(e.Pointer.Id, out var touch))
                    Notify(Touch(TouchNotificationKind.TouchUp, e.Pointer.Id, touch));
            }
            else
            {
                ReleaseButtons(Layer);
            }
        }

        protected override void OnPointerEntered(PointerEventArgs e)
        {
            base.OnPointerEntered(e);
            if (!IsTouch(e) && IsEffectivelyVisible)
                Notify(new GotFocusNotification(this, e.KeyModifiers.ToVL()));
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            if (!IsTouch(e))
                Notify(new LostFocusNotification(this, e.KeyModifiers.ToVL()));
        }

        protected override void OnGotFocus(GotFocusEventArgs e)
        {
            base.OnGotFocus(e);
            if (IsEffectivelyVisible)
                Notify(new GotFocusNotification(this, modifiers));
        }

        protected override void OnLostFocus(global::Avalonia.Interactivity.RoutedEventArgs e)
        {
            base.OnLostFocus(e);
            Notify(new LostFocusNotification(this, modifiers));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            modifiers = e.KeyModifiers.ToVL();
            var key = e.Key.ToVL();
            if (!IsEffectivelyVisible || key == Keys.None)
                return;

            var handled = Notify(new KeyDownNotification(key, modifiers, this));
            if (e.Key.ControlChar() is { } c)
                handled |= Notify(new KeyPressNotification(c, modifiers, this));
            e.Handled |= handled;
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            modifiers = e.KeyModifiers.ToVL();
            var key = e.Key.ToVL();
            if (!IsEffectivelyVisible || key == Keys.None)
                return;

            e.Handled |= Notify(new KeyUpNotification(key, modifiers, this));
        }

        protected override void OnTextInput(TextInputEventArgs e)
        {
            base.OnTextInput(e);
            if (!IsEffectivelyVisible || string.IsNullOrEmpty(e.Text))
                return;

            // Control characters come from OnKeyDown, as WinForms reports them.
            var handled = false;
            foreach (var c in e.Text)
            {
                if (!char.IsControl(c))
                    handled |= Notify(new KeyPressNotification(c, modifiers, this));
            }
            e.Handled |= handled;
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == IsVisibleProperty && !IsVisible)
                EndInput(Layer);
        }
    }
}

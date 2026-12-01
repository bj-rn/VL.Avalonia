using Avalonia.Input;
using Keys = VL.Lib.IO.Keys;
using MouseButtons = VL.Lib.IO.MouseButtons;

namespace VL.Avalonia.Skia
{
    /// <summary>
    /// Converts Avalonia input to what a VL.Skia renderer (WinForms) would report.
    /// </summary>
    internal static class SkiaLayerInput
    {
        private static readonly Dictionary<Key, Keys> keys = CreateKeyMap();

        private static Dictionary<Key, Keys> CreateKeyMap()
        {
            var map = new Dictionary<Key, Keys>();

            // WinForms reports the generic key for both sides.
            map[Key.LeftShift] = map[Key.RightShift] = Keys.ShiftKey;
            map[Key.LeftCtrl] = map[Key.RightCtrl] = Keys.ControlKey;
            map[Key.LeftAlt] = map[Key.RightAlt] = Keys.Menu;
            map[Key.System] = Keys.Menu;
            map[Key.ImeProcessed] = Keys.ProcessKey;

            // The other keys share their names (and their aliases' names) with WinForms.
            foreach (var name in Enum.GetNames<Key>())
            {
                if (Enum.TryParse<Keys>(name, ignoreCase: true, out var vlKey))
                    map.TryAdd(Enum.Parse<Key>(name), vlKey);
            }

            map.Remove(Key.None);
            return map;
        }

        public static Keys ToVL(this Key key) => keys.GetValueOrDefault(key, Keys.None);

        public static Keys ToVL(this KeyModifiers modifiers)
        {
            var result = Keys.None;
            if (modifiers.HasFlag(KeyModifiers.Shift))
                result |= Keys.Shift;
            if (modifiers.HasFlag(KeyModifiers.Control))
                result |= Keys.Control;
            if (modifiers.HasFlag(KeyModifiers.Alt))
                result |= Keys.Alt;
            return result;
        }

        public static MouseButtons PressedButtons(this PointerPointProperties properties)
        {
            var result = MouseButtons.None;
            if (properties.IsLeftButtonPressed)
                result |= MouseButtons.Left;
            if (properties.IsRightButtonPressed)
                result |= MouseButtons.Right;
            if (properties.IsMiddleButtonPressed)
                result |= MouseButtons.Middle;
            if (properties.IsXButton1Pressed)
                result |= MouseButtons.XButton1;
            if (properties.IsXButton2Pressed)
                result |= MouseButtons.XButton2;
            return result;
        }

        /// <summary>
        /// The character WinForms reports as a key press for a key that produces no text input.
        /// </summary>
        public static char? ControlChar(this Key key) => key switch
        {
            Key.Back => '\b',
            Key.Enter => '\r',
            Key.Escape => '\u001b',
            _ => null,
        };
    }
}

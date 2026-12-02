using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace VL.Avalonia.Controls
{
    /// <summary>
    /// Extension methods for <see cref="ToggleSwitch"/>.
    /// </summary>
    public static class ToggleSwitchExtensions
    {
        /// <inheritdoc cref="ToggleSwitch.OnContent"/>
        public static object? OnContent(this ToggleSwitch toggleSwitch) =>
            toggleSwitch != null ? toggleSwitch.OnContent : null;

        /// <inheritdoc cref="ToggleSwitch.OnContent"/>
        public static void SetOnContent(this ToggleSwitch toggleSwitch, object? onContent)
        {
            if (toggleSwitch is not null)
                toggleSwitch.OnContent = onContent;
        }

        /// <inheritdoc cref="ToggleSwitch.OffContent"/>
        public static object? OffContent(this ToggleSwitch toggleSwitch) =>
            toggleSwitch != null ? toggleSwitch.OffContent : null;

        /// <inheritdoc cref="ToggleSwitch.OffContent"/>
        public static void SetOffContent(this ToggleSwitch toggleSwitch, object? offContent)
        {
            if (toggleSwitch is not null)
                toggleSwitch.OffContent = offContent;
        }

        /// <inheritdoc cref="ToggleSwitch.OnContentTemplate"/>
        public static IDataTemplate? OnContentTemplate(this ToggleSwitch toggleSwitch) =>
            toggleSwitch != null ? toggleSwitch.OnContentTemplate : null;

        /// <inheritdoc cref="ToggleSwitch.OnContentTemplate"/>
        public static void SetOnContentTemplate(this ToggleSwitch toggleSwitch, IDataTemplate? template)
        {
            if (toggleSwitch is not null)
                toggleSwitch.OnContentTemplate = template;
        }

        /// <inheritdoc cref="ToggleSwitch.OffContentTemplate"/>
        public static IDataTemplate? OffContentTemplate(this ToggleSwitch toggleSwitch) =>
            toggleSwitch != null ? toggleSwitch.OffContentTemplate : null;

        /// <inheritdoc cref="ToggleSwitch.OffContentTemplate"/>
        public static void SetOffContentTemplate(this ToggleSwitch toggleSwitch, IDataTemplate? template)
        {
            if (toggleSwitch is not null)
                toggleSwitch.OffContentTemplate = template;
        }
    }
}

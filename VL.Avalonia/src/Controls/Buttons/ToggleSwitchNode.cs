using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using VL.Avalonia.Attributes;
using VL.Avalonia.Helpers;
using VL.Core;
using VL.Core.Import;
using VL.Model;

namespace VL.Avalonia.Controls
{
    /// <summary>
    /// Base wrapper for <see cref="ToggleSwitch"/>
    /// </summary>
    [ProcessNode]
    public abstract partial class ToggleSwitchNodeBase<T> : ToggleButtonNodeBase<T>
        where T : ToggleSwitch, new()
    {
        [Fragment]
        public ToggleSwitchNodeBase([Pin(Visibility = VL.Model.PinVisibility.Hidden)] NodeContext nodeContext) : base(nodeContext) { }

        private Optional<object> _onContent;
        private Optional<object> _offContent;

        /// <summary>Sets the content displayed when the switch is on. Defaults to "On".</summary>
        [Fragment(Order = PinOrder.Secondary)]
        public void SetOnContent([Pin(Visibility = PinVisibility.Optional)] Optional<object> onContent) =>
            SetSwitchContent(ToggleSwitch.OnContentProperty, ref _onContent, onContent);

        /// <summary>Sets the content displayed when the switch is off. Defaults to "Off".</summary>
        [Fragment(Order = PinOrder.Secondary)]
        public void SetOffContent([Pin(Visibility = PinVisibility.Optional)] Optional<object> offContent) =>
            SetSwitchContent(ToggleSwitch.OffContentProperty, ref _offContent, offContent);

        /// <summary>Sets the data template used to display the on content.</summary>
        [ImplementProperty(
            typeof(ToggleSwitch),
            nameof(ToggleSwitch.OnContentTemplateProperty),
            Order = PinOrder.Secondary,
            PinVisibility = PinVisibility.Optional
        )]
        private Optional<IDataTemplate> _onContentTemplate;

        /// <summary>Sets the data template used to display the off content.</summary>
        [ImplementProperty(
            typeof(ToggleSwitch),
            nameof(ToggleSwitch.OffContentTemplateProperty),
            Order = PinOrder.Secondary,
            PinVisibility = PinVisibility.Optional
        )]
        private Optional<IDataTemplate> _offContentTemplate;

        private void SetSwitchContent(
            StyledProperty<object?> property,
            ref Optional<object> field,
            Optional<object> content
        )
        {
            if (field == content)
                return;

            field = content;

            if (content.HasValue)
            {
                if (content.Value is Control control)
                {
                    ReparentingHelper.DetachFromParent(NodeContext, control);
                }

                _output.SetValue(property, content.Value);
            }
            else
            {
                _output.ClearValue(property);
            }
        }
    }

    /// <summary>
    /// Wrapper for <see cref="ToggleSwitch"/>
    /// </summary>
    [ProcessNode(Name = "ToggleSwitch")]
    public class ToggleSwitchNode : ToggleSwitchNodeBase<ToggleSwitch>
    {
        [Fragment]
        public ToggleSwitchNode([Pin(Visibility = VL.Model.PinVisibility.Hidden)] NodeContext nodeContext) : base(nodeContext) { }
    }
}

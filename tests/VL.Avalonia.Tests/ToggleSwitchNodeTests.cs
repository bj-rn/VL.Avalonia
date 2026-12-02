using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless.XUnit;
using VL.Avalonia.Controls;
using VL.Core;
using VL.Lib.Reactive;

namespace VL.Avalonia.Tests;

public class ToggleSwitchNodeTests
{
    private static readonly NodeContext NoContext = null!;

    [AvaloniaFact]
    public void Disconnecting_the_content_pins_restores_the_default_on_and_off_content()
    {
        var node = new ToggleSwitchNode(NoContext);
        var defaultOn = node.Output.OnContent;
        var defaultOff = node.Output.OffContent;

        node.SetOnContent("Yes");
        node.SetOffContent("No");
        Assert.Equal("Yes", node.Output.OnContent);
        Assert.Equal("No", node.Output.OffContent);

        node.SetOnContent(default);
        node.SetOffContent(default);
        Assert.Equal(defaultOn, node.Output.OnContent);
        Assert.Equal(defaultOff, node.Output.OffContent);

        node.Dispose();
    }

    [AvaloniaFact]
    public void A_second_different_content_is_applied()
    {
        var node = new ToggleSwitchNode(NoContext);

        node.SetOnContent("A");
        node.SetOnContent("B");
        node.SetOffContent("C");
        node.SetOffContent("D");

        Assert.Equal("B", node.Output.OnContent);
        Assert.Equal("D", node.Output.OffContent);

        node.Dispose();
    }

    [AvaloniaFact]
    public void A_null_content_is_set_while_no_value_restores_the_default()
    {
        var node = new ToggleSwitchNode(NoContext);

        node.SetOnContent(new Optional<object>(null!));
        Assert.Null(node.Output.OnContent);
        Assert.True(node.Output.IsSet(ToggleSwitch.OnContentProperty));

        node.SetOnContent(default);
        Assert.False(node.Output.IsSet(ToggleSwitch.OnContentProperty));

        node.Dispose();
    }

    [AvaloniaFact]
    public void A_control_as_content_becomes_a_child_of_the_switch()
    {
        var node = new ToggleSwitchNode(NoContext);
        var on = new TextBlock();
        var off = new TextBlock();

        node.SetOnContent(on);
        node.SetOffContent(off);

        Assert.Same(on, node.Output.OnContent);
        Assert.Same(off, node.Output.OffContent);
        Assert.Same(node.Output, on.Parent);
        Assert.Same(node.Output, off.Parent);

        node.Dispose();
    }

    [AvaloniaFact]
    public void Disconnecting_the_template_pins_clears_the_templates()
    {
        var node = new ToggleSwitchNode(NoContext);
        var onTemplate = new FuncDataTemplate<object>((_, _) => new TextBlock());
        var offTemplate = new FuncDataTemplate<object>((_, _) => new TextBlock());

        node.SetOnContentTemplate(onTemplate);
        node.SetOffContentTemplate(offTemplate);
        Assert.Same(onTemplate, node.Output.OnContentTemplate);
        Assert.Same(offTemplate, node.Output.OffContentTemplate);

        node.SetOnContentTemplate(default);
        node.SetOffContentTemplate(default);
        Assert.False(node.Output.IsSet(ToggleSwitch.OnContentTemplateProperty));
        Assert.False(node.Output.IsSet(ToggleSwitch.OffContentTemplateProperty));

        node.Dispose();
    }

    // Guard: the switch keeps the IsChecked binding it inherits from the toggle button node.
    [AvaloniaFact]
    public void The_is_checked_channel_drives_the_switch_both_ways()
    {
        var node = new ToggleSwitchNode(NoContext);
        var channel = (Channel<bool>)ChannelHelpers.CreateChannelOfType<bool>();
        node.SetIsCheckedChannel(channel);

        channel.Value = true;
        Assert.True(node.Output.IsChecked);

        node.Output.IsChecked = false;
        Assert.False(channel.Value);

        node.Dispose();
    }

    [AvaloniaFact]
    public void Disposing_the_node_stops_the_is_checked_binding()
    {
        var node = new ToggleSwitchNode(NoContext);
        var channel = (Channel<bool>)ChannelHelpers.CreateChannelOfType<bool>();
        node.SetIsCheckedChannel(channel);

        node.Dispose();
        channel.Value = true;

        Assert.NotEqual(true, node.Output.IsChecked);
    }
}

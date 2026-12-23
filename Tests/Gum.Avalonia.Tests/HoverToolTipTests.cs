using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Gum.Avalonia.Tests.Harness;
using Shouldly;

namespace Gum.Avalonia.Tests;

public class HoverToolTipTests
{
    // At the bottom of the window there is no room below the pointer, so a tooltip would be drawn over the control.
    [AvaloniaFact]
    public void ClickingAControlWithAToolTip_ReachesTheControl()
    {
        int presses = 0;
        Border control = new Border { Height = 30, VerticalAlignment = VerticalAlignment.Bottom, Background = Brushes.Gray };
        control.PointerPressed += (_, _) => presses++;
        ToolTip.SetTip(control, "First line\nSecond line\nThird line");
        ToolTip.SetShowDelay(control, 0);
        using HeadlessWindowDriver driver = new HeadlessWindowDriver(control, 300, 300, "HoverToolTipTests");

        driver.Click(control);

        presses.ShouldBe(1);
        ToolTip.GetIsOpen(control).ShouldBeFalse();
    }
}

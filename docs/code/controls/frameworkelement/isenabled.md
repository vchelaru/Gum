# IsEnabled

### Introduction

IsEnabled controls whether the framework element responds to input from the user. Many controls reflect whether they are enabled visually, so a disabled element (such as a Button) appears differently than an enabled button.

### Code Example - Disabling a Control

Set `IsEnabled` to `false` to prevent a control from responding to user input. The control immediately transitions to its **Disabled** visual state.

```csharp
// Initialize
var button = new Button();
button.AddToRoot();
button.Text = "Purchase";
button.Width = 150;
button.Height = 40;
button.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;

// Disable the button so it cannot be clicked
button.IsEnabled = false;
```
[Try on XnaFiddle.NET](https://xnafiddle.net/#snippet=H4sIAAAAAAAAE2XPT0vDQBAF8Hsg3-GxJwVJFfTSsIeWSO1NJOJlL5tkNEOTWcnO-he_u6SiFXqc3-PxmM88A8w2btJoltAp0dleWFjZD_xBZgnz4ic0STUILIResd4fJ6elkx8vVl1Xh7sQ9D_W9KawcOY2TW3vIzlzCB-40x4WF1fnB7whfurnzuUR3gtrhMUmjUXl1dfvzxSLikeSyEHmeKZi1cQwJKXSiZPFAhVH3wwE7en3iRjAitaLBEVDaAdud9T9DW7jtcydDhaPfohUmjz7yrNv1T4srS4BAAA)

### Cascading to Child Controls

Disabling a parent control also prevents all of its children from responding to input. Gum checks `IsEnabledRecursively` when processing cursor events, so a child whose own `IsEnabled` is `true` still ignores input when any ancestor is disabled. You do not need to disable each child individually.

```csharp
// Initialize
var panel = new StackPanel();
panel.AddToRoot();
panel.Width = 200;
panel.Height = 120;

var button1 = new Button();
button1.Text = "Button 1";
button1.Width = 180;
button1.Height = 40;
button1.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
panel.AddChild(button1);

var button2 = new Button();
button2.Text = "Button 2";
button2.Width = 180;
button2.Height = 40;
button2.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
panel.AddChild(button2);

// Disabling the parent panel disables all child controls
panel.IsEnabled = false;
```
[Try on XnaFiddle.NET](https://xnafiddle.net/#snippet=H4sIAAAAAAAAE62RPWvDMBCGd4P_w6EpgeLEokNJ8JA2Jc1W2pQuXmT7GovKJ2Od-0n_e5HjBJOkW0c9r-49Hu47DADE2q3aSsyAmxYvOqJJs1ZGf6GYgXhTDdSK0EAChO_wyCp_vfdgNJ6n1EXRoig29sFaHrBnXXAJCcjp9MDuUG9LhgRi6WFKvj1rmS3Fff919-p6-iDa4IefScUugzgVg3S_J76aDuhh0-UpfSLNDhJYtVW0VKw2nzW6aKkrJKct-dijaJE5a1rGoeZNqU0x6vvGRw7yLwd54iAHDvKsgzzrsKf_5SB3DpMJLLVTmdG0BS4RatUgcX_5oovQgTIGcj8NuSVurHH72rW7Jf-ngARelHE4F2HwEwa_F5Xpl2UCAAA)

### Visual State Change

When `IsEnabled` is set to `false`, the control transitions to its **Disabled** state category, which is defined in the Gum component's state machine. Most default controls (such as `Button`, `CheckBox`, and `ComboBox`) include a **Disabled** state that visually distinguishes them from their enabled counterparts — typically by reducing opacity or changing color. Setting `IsEnabled` back to `true` returns the control to its normal enabled state and triggers a full state update.

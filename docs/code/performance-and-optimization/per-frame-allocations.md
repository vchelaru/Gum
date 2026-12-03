# Per-Frame Allocations

## Introduction

Memory allocated every frame makes the .NET garbage collector run more often, and each run can cause a visible hitch on low-power devices. Gum's MonoGame runtime keeps the per-frame cost of Forms input at zero bytes in the common cases, and automated tests hold it there.

{% hint style="info" %}
The interaction rows below are available in January 2027, or now if building Gum from source.
{% endhint %}

## MonoGame Forms Input

The table lists the bytes `GumUI.Update` allocates while the cursor or keyboard acts on a control every frame.

| Case | Bytes allocated |
| --- | ---: |
| Idle frame (focused control, hovered control, held press, open `ComboBox`, keyboard or gamepad navigation) | 0 |
| Idle frame including `GumUI.Draw` | 0 |
| Cursor moving over a `Button` | 0 |
| Cursor entering or leaving a `Button` | 0 |
| Pressing and releasing a `Button` | 0 |
| Typing or deleting in a `TextBox` | Only the new text strings |
| Opening or closing a `ComboBox` | About 1.4 KB each time |

A `TextBox` edit makes a new string because `Text` is a string. The event arguments and notifications around the edit allocate nothing.

Gum reuses the event arguments passed to cursor events such as `Click`, so they are valid only while the handler runs. Copy any value you need, such as `InputDevice`, instead of storing the arguments.

Data binding costs nothing when unused. A bound property allocates only when its value changes.

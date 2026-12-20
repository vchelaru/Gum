# Native AOT and Trimming

Gum supports publishing with `PublishTrimmed` and `PublishAot`. Two things are required:

1. Convert your Gum project to the JSON file format.
2. Avoid the string-based binding overloads in code that must survive trimming.

Everything else works without extra configuration. You do not need `TrimmerRootAssembly` entries for Gum or for your own generated runtime types.

## Convert your project to JSON

`XmlSerializer` relies on runtime code generation, which Native AOT does not allow, so loading an XML project (`.gumx`) throws an error naming the file. The JSON format exists for this reason, and conversion is explicit and non-destructive, leaving your XML files untouched.

From the command line:

```
gumcli convert-to-json MyProject.gumx
```

Or in the Gum tool, use **Content** and then **Convert to JSON**.

This writes a `.gumj` project plus a JSON sibling for every screen, component, standard element, behavior, and animation file the project references. Point your game at the new extension by changing the path it passes when [loading the Gum project](../getting-started/setup/loading-a-gum-project-.gumx.md), such as `"GumProject/MyProject.gumj"`.

See [Project Files](../../gum-tool/project-files/README.md) for the full list of JSON extensions.

## Publish settings

A typical Native AOT game project needs only the standard .NET properties:

```xml
<PropertyGroup>
  <PublishAot>true</PublishAot>
  <SelfContained>true</SelfContained>
  <RuntimeIdentifier>win-x64</RuntimeIdentifier>
</PropertyGroup>
```

Publish with `dotnet publish -c Release -r win-x64 --self-contained`.

{% hint style="info" %}
The Native AOT link step shells out to `vswhere.exe` to find the MSVC linker. If publishing fails with `link.exe exited with code 123`, add the Visual Studio Installer folder to your `PATH`, or publish from a Developer Command Prompt.
{% endhint %}

## Bindings and trimming

Trimming removes members nothing references. A binding that names its view model property with a string is resolved by reflection at runtime, so the trimmer cannot see the reference and may remove the property. The binding then silently stops updating rather than throwing.

Use the lambda overloads instead, which give the compiler a direct reference to the property:

```csharp
// Initialize
textBox.SetBinding<MyViewModel>(
    nameof(TextBox.Text),
    vm => vm.PlayerName);
```

Visuals (`GraphicalUiElement`) have the same lambda overload, so bindings on visuals can be converted too. See [Binding Visual Properties Directly](../binding-viewmodels/binding-deep-dive.md#binding-visual-properties-directly).

```csharp
// Initialize
scoreText.SetBinding<HudViewModel>(
    nameof(scoreText.Text),
    vm => vm.Score);
```

The string overloads still compile and still work in a non-trimmed build, but each one produces an `IL2026` warning on publish naming the exact call site. Treat those warnings as a to-do list. See [Lambda Binding](../binding-viewmodels/advanced-binding-options.md) for the full comparison.

String and lambda bindings run the same code after `SetBinding`. Under Native AOT that code reads the view model through an interpreted expression tree, which is slow. A [compiled binding](../binding-viewmodels/advanced-binding-options.md#compiled-binding) reads it through your getter instead:

```csharp
// Initialize
scoreText.SetCompiledBinding(nameof(scoreText.X), nameof(HudViewModel.Score),
    (HudViewModel vm) => (float)vm.Score);
```

Gum still looks up the named property (`Score` here) to watch its `PropertyChanged`, so this form keeps the `IL2026` warning: under trimming, the getter or other code must reference that property. The short form, `SetCompiledBinding(nameof(nameText.Text), (PlayerViewModel vm) => vm.PlayerName)`, reads the name from the getter, which references it, so it has no warning.

Measured cost of one view model change, a `TextRuntime` bound to an `int` property:

| Binding | JIT bytes | JIT time | Native AOT bytes | Native AOT time |
|---|---|---|---|---|
| String to `Text` | 64 | 250 to 255 ns | 311 | 1,097 ns |
| Compiled to `Text`, getter `vm.Score.ToString()` | 40 | 186 to 191 ns | 40 | 431 ns |
| String to `X` | 48 | 110 to 113 ns | 280 | 797 ns |
| Compiled to `X`, getter returns `int` | 48 | 105 to 112 ns | 128 | 478 ns |
| Compiled to `X`, getter returns `float` | 0 | 47 to 49 ns | 0 | 117 ns |

The 40 bytes on `Text` is the new string. A getter that returns a different type than the target property still converts through a boxed value, so return the property's type for zero allocations. Setting up one binding costs about the same for every form, 1.3 to 2 KB (up to 3.5 KB for the short form that reads the name from the getter).

## Other reflection-based APIs

A few APIs beyond binding also resolve a member by name at runtime. Each produces an `IL2026` warning at your call site, and each has a reflection-free alternative:

| API | Alternative |
|---|---|
| `ListBox.DisplayMemberPath`, `ComboBox.DisplayMemberPath` | Assign a `VisualTemplate` whose content reads the property directly. |
| `FrameworkElement.RegisterRuntimeProperty(object, string)` | Use the `GraphicalUiElement` overload, or the getter/setter overload. |

Gum's own runtime types, generated runtime types, and view models are annotated so the trimmer keeps the members Gum resolves by name, so you do not have to root them yourself.

## Fonts

Use text-format `.fnt` files. Bitmap fonts generated by the Gum tool are already in this format, so this only matters if you supply a font file produced elsewhere. The XML `.fnt` variant goes through `XmlSerializer` and fails the same way an XML project does. Binary `.fnt` files are not supported in any configuration.

## Generic components

A generic Gum component needs its closed type built at runtime, which Native AOT can only supply when that exact instantiation is already reachable from your code. If Gum cannot construct one, it throws an error naming the type. Replace the generic component with a concrete one.

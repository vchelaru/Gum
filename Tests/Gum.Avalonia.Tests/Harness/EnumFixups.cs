using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Startup;

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// The enum fix-up the tool wires at startup, which promotes a saved int back to the enum on
/// load. The test app does not run the startup sequence.
/// </summary>
internal sealed class EnumFixups : IDisposable
{
    private readonly Func<VariableSave, bool>? _original = VariableSaveExtensionMethods.CustomFixEnumerations;

    public EnumFixups() => GumStartupSequence.WireEnumFixups();

    public void Dispose() => VariableSaveExtensionMethods.CustomFixEnumerations = _original;
}

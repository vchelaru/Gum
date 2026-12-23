using Gum.DataTypes;
using System;
using System.Collections.Generic;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// One run's <see cref="CodeGenerationRunOptions.Gate"/>, asked once per element however many ways the run reaches it
/// (named, referenced, derived), so its errors are printed and counted once.
/// </summary>
internal class ElementRunGate
{
    private readonly Func<ElementSave, bool>? _gate;
    private readonly Dictionary<ElementSave, bool> _results = new Dictionary<ElementSave, bool>();

    public ElementRunGate(Func<ElementSave, bool>? gate)
    {
        _gate = gate;
    }

    /// <summary>The number of elements the gate rejected.</summary>
    public int BlockedCount { get; private set; }

    public bool Passes(ElementSave element)
    {
        if (_gate == null)
        {
            return true;
        }

        if (!_results.TryGetValue(element, out bool passes))
        {
            passes = _gate(element);
            _results[element] = passes;
            if (!passes)
            {
                BlockedCount++;
            }
        }
        return passes;
    }
}

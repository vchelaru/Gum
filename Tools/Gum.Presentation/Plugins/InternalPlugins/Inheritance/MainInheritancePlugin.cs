using Gum.DataTypes;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins.BaseClasses;
using Gum.Plugins.InternalPlugins.VariableGrid;
using System.ComponentModel.Composition;

namespace Gum.Plugins.Inheritance;

[Export(typeof(PluginBase))]
public class MainInheritancePlugin : CorePriorityPlugin
{
    private readonly InheritanceLogic _inheritanceLogic;
    private readonly IVariableReferenceLogic _variableReferenceLogic;

    [ImportingConstructor]
    public MainInheritancePlugin(InheritanceLogic inheritanceLogic, IVariableReferenceLogic variableReferenceLogic)
    {
        _variableReferenceLogic = variableReferenceLogic;
        _inheritanceLogic = inheritanceLogic;
    }

    public override void StartUp()
    {
        this.InstanceAdd += HandleInstanceAdded;
        this.InstanceDelete += HandleInstanceDeleted;
        this.InstanceRename += HandleInstanceRenamed;
        this.InstanceReordered += HandleInstanceReordered;
        this.VariableSet += HandleVariableSet;
    }

    // What depends on an instance's place goes stale in the container and in the elements inheriting from it, so it is
    // re-applied here, once those have followed the container.
    private void HandleInstanceAdded(ElementSave container, InstanceSave instance)
    {
        _inheritanceLogic.HandleInstanceAdded(container, instance);
        _variableReferenceLogic.ReapplySiblingDependentReferences(container);
    }

    private void HandleInstanceDeleted(ElementSave? container, InstanceSave instance)
    {
        _inheritanceLogic.HandleInstanceDeleted(container, instance);
        if (container != null)
        {
            _variableReferenceLogic.ReapplySiblingDependentReferences(container);
        }
    }

    private void HandleInstanceRenamed(ElementSave? container, InstanceSave instance, string oldName) =>
        _inheritanceLogic.HandleInstanceRenamed(container, instance, oldName);

    private void HandleInstanceReordered(InstanceSave instance)
    {
        _inheritanceLogic.HandleInstanceReordered(instance);
        if (instance.ParentContainer is { } container)
        {
            _variableReferenceLogic.ReapplySiblingDependentReferences(container);
        }
    }

    private void HandleVariableSet(ElementSave? container, InstanceSave? instance,
        string variableName, object? oldValue, bool isFullCommit)
    {
        // A refused base type was already put back, so there is nothing to follow.
        if (variableName == "BaseType" && container != null
            && (instance?.BaseType ?? container.BaseType ?? "") != (oldValue as string ?? ""))
        {
            if (instance != null)
            {
                _inheritanceLogic.HandleInstanceVariableBaseTypeSet(container, instance);
            }
            else
            {
                _inheritanceLogic.HandleElementBaseType(container, oldValue as string);
            }
            // The new type can bring tabs of its own.
            _variableReferenceLogic.ReapplySiblingDependentReferences(container);
        }
    }
}

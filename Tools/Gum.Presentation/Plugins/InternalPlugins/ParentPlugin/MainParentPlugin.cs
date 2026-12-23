using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins.BaseClasses;
using Gum.ProjectServices.Editing;
using Gum.ToolStates;
using System.ComponentModel.Composition;

namespace Gum.Plugins.ParentPlugin
{
    [Export(typeof(PluginBase))]
    public class MainParentPlugin : CorePriorityPlugin
    {
        private readonly ISelectedState _selectedState;
        private readonly ContainedTypeRule _containedTypeRule;
        private readonly ExposedParentRule _exposedParentRule;

        [ImportingConstructor]
        public MainParentPlugin(ISelectedState selectedState)
        {
            _selectedState = selectedState;
            _containedTypeRule = new ContainedTypeRule();
            _exposedParentRule = new ExposedParentRule();
        }
        
        public override void StartUp()
        {
            this.VariableSet += HandleVariableSet;
        }

        private void HandleVariableSet(ElementSave? container, InstanceSave? instance, string variableName, object? oldValue,
            bool isFullCommit)
        {
            ///////////////////////Early Out//////////////////
            if (instance == null || container == null)
            {
                return;
            }
            VariableBehindName? exposed = _exposedParentRule.Find(variableName, instance);
            if (variableName != "Parent" && exposed == null)
            {
                return;
            }
            /////////////////////End Early Out////////////////

            var currentState = _selectedState.GetStateFor(container) ??
                // Only a category is selected, so no state is:
                container.GetDefaultStateOrThrow();
            string parentVariable = $"{instance.Name}.{variableName}";
            string? newParentName = currentState.GetValueRecursive(parentVariable) as string;

            string? whyNot = exposed != null
                ? _exposedParentRule.GetWhyCannotContain(exposed, newParentName)
                : _containedTypeRule.GetWhyCannotContain(container, currentState, newParentName, instance.Name, instance.BaseType);
            if (whyNot != null)
            {
                // Parent is often written in the default state while another state is selected.
                StateSave stateWithParent = currentState.GetVariableSave(parentVariable) != null
                    ? currentState
                    : container.GetDefaultStateOrThrow();
                stateWithParent.SetValue(parentVariable, oldValue, "string");

                _guiCommands.PrintOutput(whyNot);
            }
        }
    }
}

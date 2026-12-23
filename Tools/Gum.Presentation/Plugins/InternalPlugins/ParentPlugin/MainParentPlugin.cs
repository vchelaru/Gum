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
        private readonly ParentRule _parentRule;

        [ImportingConstructor]
        public MainParentPlugin(ISelectedState selectedState)
        {
            _selectedState = selectedState;
            _parentRule = new ParentRule();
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
            if (new VariableBehindName(variableName, instance).RootName != "Parent")
            {
                return;
            }
            /////////////////////End Early Out////////////////

            var currentState = _selectedState.GetStateFor(container) ??
                // Only a category is selected, so no state is:
                container.GetDefaultStateOrThrow();
            string parentVariable = $"{instance.Name}.{variableName}";
            string? newParentName = currentState.GetValueRecursive(parentVariable) as string;

            string? whyNot = _parentRule.GetWhyCannotContain(instance, variableName, currentState, newParentName);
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

using Gum.DataTypes;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Wireframe
{
    /// <summary>
    /// Represents an element with state and optional instance which can be used in a list to define the instance 
    /// path from a screen down to the instance used to get variables recursively.
    /// </summary>
    /// <example>
    /// A stack of elements may be as follows:
    /// * MainPage.MainMenuInstance
    /// * MainMenu.CancelButtonInstance
    /// * StandardButton.TextInstance
    /// * Text
    /// </example>
    public class ElementWithState
    {
        public ElementSave Element
        {
            get;
            set;
        }

        // Set through StateSave; null when only a name was given.
        private DataTypes.Variables.StateSave? _stateSave;
        private string? _stateName;

        /// <summary>
        /// The name of the state. Two categories can share a state name, so set <see cref="StateSave"/> when the state is known.
        /// </summary>
        public string? StateName
        {
            get => _stateName;
            set
            {
                _stateName = value;
                _stateSave = null;
            }
        }

        public Dictionary<string, string> CategorizedStates
        {
            get;
            set;
        }



        public string? InstanceName
        {
            get;
            set;
        }

        public ElementWithState(ElementSave elementSave)
        {
            CategorizedStates = new Dictionary<string, string>();
            Element = elementSave;
        }

        public override string ToString()
        {
            if (Element != null)
            {
                var toReturn = Element.Name;
                if(InstanceName != null)
                {
                    toReturn += $".{InstanceName}";
                }

                var effectiveStateName = StateName ?? "Default";

                toReturn += $" ({effectiveStateName})";
                return toReturn;
            }
            else
            {
                return "NO ELEMENT";
            }
        }

        /// <summary>
        /// The state that was set if the element has it, otherwise the element's first state named
        /// <see cref="StateName"/>, otherwise its default state.
        /// </summary>
        public DataTypes.Variables.StateSave StateSave
        {
            get
            {
                if (_stateSave != null && Element.AllStates.Contains(_stateSave))
                {
                    return _stateSave;
                }
                var toReturn = Element.AllStates.FirstOrDefault(item => item.Name == StateName);
                if (toReturn == null)
                {
                    // Elements in a stack come from a loaded project, which gives every element a default state.
                    toReturn = Element.DefaultState!;
                }
                return toReturn;
            }
            set
            {
                StateName = value.Name;
                _stateSave = value;
            }
        }

        public IEnumerable<DataTypes.Variables.StateSave> AllStates
        {
            get
            {
                var regular = StateSave;
                if (regular != null)
                {
                    yield return regular;
                }

                foreach (var kvp in CategorizedStates)
                {
                    if (!string.IsNullOrEmpty(kvp.Value))
                    {
                        var foundCategory = Element.Categories.FirstOrDefault(item => item.Name == kvp.Key);

                        if (foundCategory != null)
                        {
                            var state = foundCategory.States.FirstOrDefault(item => item.Name == kvp.Value);
                            if (state != null)
                            {
                                yield return state;
                            }
                        }
                    }
                }
            }
        }
    }

    #region Extension Methods

    public static class ElementWithStateExtensionMethods
    {
        public static void Add(this List<ElementWithState> toAddTo, ElementSave elementSave)
        {
            toAddTo.Add(new ElementWithState(elementSave));
        }

        public static void Remove(this List<ElementWithState> toAddTo, ElementSave elementSave)
        {
            var toRemove = toAddTo.FirstOrDefault(item => item.Element == elementSave);
            if (toRemove != null)
            {
                toAddTo.Remove(toRemove);
            }
        }
    }

    #endregion
}

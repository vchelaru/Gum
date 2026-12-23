using Gum.Content.AnimationChain;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Services;
using Gum.ToolStates;
using System.Collections.Generic;
using System.ComponentModel;
using ToolsUtilities;

namespace Gum.PropertyGridHelpers.Converters
{
    internal class AvailableAnimationNamesConverter : TypeConverter
    {
        ElementSave container;

        /// <summary>The instance the row edits; null for an element's own row.</summary>
        public InstanceSave? InstanceSave { get; set; }

        /// <summary>The name the instance, or the element for its own row, has for the Source File next to the edited chain name.</summary>
        public string SourceFileName { get; set; } = "SourceFile";

        /// <summary>The state the row reads, which belongs to the element that owns the row.</summary>
        public StateSave? StateSave { get; set; }

        public AvailableAnimationNamesConverter(ElementSave container)
        {
            this.container = container;
        }
        
        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context)
        {
            return true;
        }

        public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context)
        {
            return true;
        }

        public override TypeConverter.StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        {
            if (StateSave == null)
            {
                return new StandardValuesCollection(new List<string>());
            }
            List<string> values = GetAvailableValues(container, InstanceSave, StateSave, SourceFileName);

            return new StandardValuesCollection(values);
        }

        public static List<string> GetAvailableValues(ElementSave container, InstanceSave? instance, StateSave stateSave,
            string sourceFileName = "SourceFile")
        {
            List<string> toReturn = new List<string>();

            string sourceFileVariableName = sourceFileName;

            if(instance != null)
            {
                sourceFileVariableName = instance.Name + "." + sourceFileVariableName;
            }

            var rfv = new RecursiveVariableFinder(stateSave);

            var sourceFile = rfv.GetValue<string>(sourceFileVariableName);

            if(sourceFile?.EndsWith(".achx") == true || sourceFile?.EndsWith(".achj") == true)
            {
                if(FileManager.IsRelative(sourceFile))
                {
                    var projectState = Locator.GetRequiredService<IProjectState>();
                    sourceFile = projectState.ProjectDirectory + sourceFile;
                }
                // FilePath converts a Windows-saved backslash, a file-name character on macOS/Linux.
                sourceFile = new FilePath(sourceFile).FullPath;

                if(System.IO.File.Exists(sourceFile))
                {
                    // cache?
                    var animationChainListSave = AnimationChainListSave.FromFile(sourceFile);

                    foreach(var animation in animationChainListSave.AnimationChains)
                    {
                        toReturn.Add(animation.Name);
                    }
                }
            }

            
            return toReturn;
        }
    }
}

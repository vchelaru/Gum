using System.Collections.Generic;
using System.Linq;
using System.Xml.Serialization;
using System.Collections;
#if NET5_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
#endif
using ToolsUtilities;
using Vector2 = System.Numerics.Vector2;
using Matrix = System.Numerics.Matrix4x4;
using System;

namespace Gum.DataTypes.Variables
{
    [XmlInclude(typeof(VariableListSave<string>))]
    [XmlInclude(typeof(VariableListSave<float>))]
    [XmlInclude(typeof(VariableListSave<int>))]
    [XmlInclude(typeof(VariableListSave<long>))]
    [XmlInclude(typeof(VariableListSave<double>))]
    [XmlInclude(typeof(VariableListSave<bool>))]
    [XmlInclude(typeof(VariableListSave<Vector2>))]
    public abstract class VariableListSave
    {
        /// <summary>
        ///  The type of each individual item in the list. For example, this should be "int" rather than a list of int
        /// </summary>
        public string Type
        {
            get;
            set;
        } = string.Empty;

        // The split is stored when the name is set, as VariableSave does: ApplyState reads it on every
        // state change (#8218).
        string name = string.Empty;
        string rootName = string.Empty;
        string? sourceObject;
        public string Name
        {
            get => name;
            set
            {
                name = value;
                sourceObject = value == null ? null : VariableSave.GetSourceObject(value);
                rootName = string.IsNullOrEmpty(sourceObject) ? value! : value!.Substring(1 + value.IndexOf('.'));
            }
        }

        [XmlIgnore]
        public string? SourceObject => sourceObject;

        public string Category
        {
            get;
            set;
        } = string.Empty;
        public bool ShouldSerializeCategory() => !string.IsNullOrEmpty(Category);

        public bool IsFile
        {
            get;
            set;
        }


        [XmlIgnore]
        public Type? PreferredDisplayer { get; set; }

        [XmlIgnore]
        public string DetailText { get; set; } = string.Empty;

        public string GetRootName() => rootName;

        public bool IsHiddenInPropertyGrid
        {
            get;
            set;
        }



        [XmlIgnore]
        public abstract IList ValueAsIList
        {
            get;
            set;
        }

        public abstract void CreateNewList();

        // Never changed once assigned, so clones share it.
        private VariableListSave[]? _conflictingEntries;

        /// <summary>
        /// Other lists the file holds under this name in the same state, as <see cref="VariableSave.ConflictingEntries"/>.
        /// </summary>
        [XmlIgnore]
        public IReadOnlyList<VariableListSave> ConflictingEntries => _conflictingEntries == null
            ? Array.Empty<VariableListSave>()
            : _conflictingEntries.Where(entry => !HoldsSameAs(entry)).ToArray();

        internal void AddConflictingEntries(IEnumerable<VariableListSave> entries)
        {
            List<VariableListSave> all = new List<VariableListSave>();
            foreach (VariableListSave entry in entries.SelectMany(entry => entry.GetEntriesInFile()).Concat(ConflictingEntries))
            {
                if (!HoldsSameAs(entry) && !all.Any(entry.HoldsSameAs))
                {
                    all.Add(entry);
                }
            }
            _conflictingEntries = all.Count == 0 ? null : all.ToArray();
        }

        // This list goes last: the last one in a file is the one in use.
        internal IEnumerable<VariableListSave> GetEntriesInFile()
        {
            foreach (VariableListSave entry in ConflictingEntries)
            {
                VariableListSave copy = entry.Clone();
                copy._conflictingEntries = null;
                copy.Name = Name;
                yield return copy;
            }
            yield return this;
        }

        private bool HoldsSameAs(VariableListSave other) =>
            (ValueAsIList ?? Array.Empty<object>()).Cast<object>().SequenceEqual((other.ValueAsIList ?? Array.Empty<object>()).Cast<object>());

        public VariableListSave Clone()
        {
            VariableListSave toReturn = (VariableListSave)this.MemberwiseClone();

            if (ValueAsIList != null)
            {
                toReturn.CreateNewList();
                foreach (object value in this.ValueAsIList)
                {
                    toReturn.ValueAsIList.Add(value);
                }
            }
            return toReturn;
        }
    }


    public class VariableListSave<T> : VariableListSave
    {
        [XmlIgnore]
        public override IList ValueAsIList
        {
            get
            {
                return Value;
            }
            set
            {
                Value = (List<T>)value;
            }
        }

        public List<T> Value
        {
            get;
            set;
        } = new List<T>();

        // Gated because this file also compiles into GumDataTypesNet6.csproj (netstandard2.0),
        // which has no trim attributes.
#if NET5_0_OR_GREATER
        [UnconditionalSuppressMessage("Trimming", "IL2026",
            Justification = "Clones this VariableListSave<T> instance, which GumCommon's ILLink.Descriptors.xml preserves in full (preserve=\"all\") under Gum.DataTypes.Variables.*.")]
        [UnconditionalSuppressMessage("AOT", "IL3050",
            Justification = "XmlSerializer falls back to reflection-only serialization when dynamic code is unsupported (Native AOT), so no code is generated at runtime; the IL2026 suppression above covers the trimming side.")]
#endif
        public new VariableListSave<T> Clone()
        {
            return FileManager.CloneSaveObject<VariableListSave<T>>(this);
        }

        public VariableListSave()
        {
            Value = new List<T>();
        }

        public override string ToString()
        {
            string returnValue = Type + " " + Name;

            if (Value != null)
            {
                returnValue = returnValue + " = " + Value;
            }

            return returnValue;
        }

        public override void CreateNewList()
        {
            Value = new List<T>();
        }
    }
}

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using ToolsUtilities;

namespace Gum.DataTypes
{
    public class PluginSettingsSave
    {
        public List<string> DisabledPlugins
        {
            get;
            set;
        }




        public PluginSettingsSave()
        {
            DisabledPlugins = new List<string>();
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = GumFileSerializer.TrimSuppressionJustification)]
        [UnconditionalSuppressMessage("AOT", "IL3050", Justification = GumFileSerializer.AotSuppressionJustification)]
        public static PluginSettingsSave Load(string fileName)
        {
            GumProjectSave.RequireXmlSupport(fileName);
            return FileManager.XmlDeserialize<PluginSettingsSave>(fileName);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = GumFileSerializer.TrimSuppressionJustification)]
        [UnconditionalSuppressMessage("AOT", "IL3050", Justification = GumFileSerializer.AotSuppressionJustification)]
        public void Save(string fileName)
        {
            GumProjectSave.RequireXmlSupport(fileName);
            FileManager.XmlSerialize(this, fileName);
        }
    }
}

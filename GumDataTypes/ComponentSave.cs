using Gum.DataTypes.Behaviors;
using System.Collections.Generic;

namespace Gum.DataTypes;

public class ComponentSave : ElementSave
{
    // should this be part of ElementSave? Not sure...
    //public string? DefaultChildContainer { get; set; }

    public override string FileExtension
    {
        get { return GumProjectSave.ComponentExtension; }
    }


    public override string Subfolder
    {
        get { return ElementReference.ComponentSubfolder; }
    }

    public ComponentSave Clone() => CloneFileContents(this, GumProjectSave.IsNativeAot());

}

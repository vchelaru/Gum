namespace Gum.DataTypes
{
    public class ScreenSave : ElementSave
    {
        public override string FileExtension
        {
            get { return GumProjectSave.ScreenExtension; }
        }

        public override string Subfolder
        {
            get { return ElementReference.ScreenSubfolder; }
        }

        public ScreenSave Clone() => CloneFileContents(this, GumProjectSave.IsNativeAot());
    }
}

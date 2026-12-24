using StateAnimationPlugin.ViewModels;
using Gum.Services.Dialogs;

namespace StateAnimationPlugin.Managers
{
    class CopiedData
    {
        public AnimationViewModel? CopiedAnimation;
    }

    internal static class AnimationCopyPasteManager
    {
        public static CopiedData CopiedData { get; private set; } = new CopiedData();

        internal static void Copy(AnimationViewModel viewModel)
        {
            CopiedData.CopiedAnimation = viewModel.Clone();

        }

        internal static void Paste(ElementAnimationsViewModel mainViewModel, IDialogService dialogService)
        {
            if(CopiedData.CopiedAnimation != null)
            {
                var whyCantPaste = mainViewModel.GetWhyAddingAnimationIsInvalid();

                if(!string.IsNullOrEmpty(whyCantPaste))
                {
                    dialogService.ShowMessage(whyCantPaste);
                }
                else
                {
                    var toPaste = CopiedData.CopiedAnimation.Clone();

                    mainViewModel.AddCopy(toPaste, toPaste.Name);
                    mainViewModel.SelectedAnimation = toPaste;
                }
            }
        }
    }
}

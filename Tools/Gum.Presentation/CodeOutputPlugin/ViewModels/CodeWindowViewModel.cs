using Gum.Commands;
using Gum.Mvvm;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using System.Linq;
using ToolsUtilities;

namespace CodeOutputPlugin.ViewModels;

#region WhatToView Enum
public enum WhatToView
{
    SelectedElement,
    SelectedState,
    GameSetup
}

#endregion

#region WhichElementsToGenerate Enum

public enum WhichElementsToGenerate
{
    SelectedOnly,
    AllInProject
}

#endregion

public class CodeWindowViewModel : ViewModel
{
    #region Fields/Properties

    private readonly IDialogService _dialogService;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly IProjectState _projectState;
    private readonly ICodeGenerationAutoSetupService _autoSetupService;

    public bool CanGenerateCode
    {
        get => Get<bool>();
        set => Set(value);
    }

    public bool NeedsSetup
    {
        get => Get<bool>();
        set => Set(value);
    }
    
    /// <summary>
    /// Why ProjectCodeSettings.codsj could not be read, or null when it was read or is missing.
    /// While set, the Code tab saves no settings and offers only Reset to defaults.
    /// </summary>
    public string? ProjectSettingsLoadError
    {
        get => Get<string?>();
        set => Set(value);
    }

    [DependsOn(nameof(ProjectSettingsLoadError))]
    public bool HasProjectSettingsLoadError => ProjectSettingsLoadError != null;

    /// <summary>What the Code tab shows while <see cref="ProjectSettingsLoadError"/> is set.</summary>
    [DependsOn(nameof(ProjectSettingsLoadError))]
    public string ProjectSettingsLoadErrorText =>
        $"ProjectCodeSettings.codsj could not be read, so code generation settings are read-only until it is fixed:\n{ProjectSettingsLoadError}";

    /// <summary>
    /// Why the selected element's .codsj could not be read, naming the file, or null when it was read or is
    /// missing. While set, the Code tab saves no element settings and generates no code for the element.
    /// </summary>
    public string? ElementSettingsLoadError
    {
        get => Get<string?>();
        set => Set(value);
    }

    [DependsOn(nameof(ElementSettingsLoadError))]
    public bool HasElementSettingsLoadError => ElementSettingsLoadError != null;

    /// <summary>Raised by <see cref="RequestResetProjectSettings"/>; the plugin confirms and resets.</summary>
    public event System.Action? ResetProjectSettingsRequested;

    /// <summary>Asks to replace an unreadable ProjectCodeSettings.codsj with the default settings.</summary>
    public void RequestResetProjectSettings() => ResetProjectSettingsRequested?.Invoke();

    public WhatToView WhatToView
    {
        get => Get<WhatToView>();
        set => Set(value);
    }

    [DependsOn(nameof(WhatToView))]
    public bool IsSelectedObjectSelected
    {
        get => WhatToView == WhatToView.SelectedElement;
        set
        {
            if(value)
            {
                WhatToView = WhatToView.SelectedElement;
            }
        }
    }

    [DependsOn(nameof(WhatToView))]
    public bool IsSelectedStateSelected
    {
        get => WhatToView == WhatToView.SelectedState;
        set
        {
            if (value)
            {
                WhatToView = WhatToView.SelectedState;
            }
        }
    }

    [DependsOn(nameof(WhatToView))]
    public bool IsGameSetupSelected
    {
        get => WhatToView == WhatToView.GameSetup;
        set
        {
            if (value)
            {
                WhatToView = WhatToView.GameSetup;
            }
        }
    }

    // This exists in case we want to bring it back in the future, but the UI for it is gone.
    public InheritanceLocation InheritanceLocation
    {
        get => Get<InheritanceLocation>();
        set => Set(value);
    }

    [DependsOn(nameof(InheritanceLocation))]
    public bool IsInCustomCodeChecked
    {
        get => InheritanceLocation == InheritanceLocation.InCustomCode;
        set
        {
            if (value)
            {
                InheritanceLocation = InheritanceLocation.InCustomCode;
            }
        }
    }

    [DependsOn(nameof(InheritanceLocation))]
    public bool IsInGeneratedCodeChecked
    {
        get => InheritanceLocation == InheritanceLocation.InGeneratedCode;
        set
        {
            if (value)
            {
                InheritanceLocation = InheritanceLocation.InGeneratedCode;
            }
        }
    }

    public bool IsViewingStandardElement
    {
        get => Get<bool>();
        set => Set(value);
    }

    [DependsOn(nameof(IsViewingStandardElement))]
    public bool IsGenerateCodeUiVisible => IsViewingStandardElement == false;

    [DependsOn(nameof(IsViewingStandardElement))]
    public bool IsNoGenerationAvailableUiVisible => IsViewingStandardElement;

    public WhichElementsToGenerate WhichElementsToGenerate
    {
        get => Get<WhichElementsToGenerate>();
        set => Set(value);
    }

    [DependsOn(nameof(WhichElementsToGenerate))]
    public bool IsSelectedOnlyGenerating
    {
        get => WhichElementsToGenerate == WhichElementsToGenerate.SelectedOnly;
        set
        {
            if (value)
            {
                WhichElementsToGenerate = WhichElementsToGenerate.SelectedOnly;
            }
        }
    }

    [DependsOn(nameof(WhichElementsToGenerate))]
    public bool IsAllInProjectGenerating
    {
        get => WhichElementsToGenerate == WhichElementsToGenerate.AllInProject;
        set
        {
            if (value)
            {
                WhichElementsToGenerate = WhichElementsToGenerate.AllInProject;
            }
        }
    }

    /// <summary>What the Generate button writes, given <see cref="WhichElementsToGenerate"/>.</summary>
    [DependsOn(nameof(WhichElementsToGenerate))]
    public string GenerateToolTip => WhichElementsToGenerate == WhichElementsToGenerate.AllInProject
        ? "Generate code for every element in the project"
        : "Generate code for the selected element";

    public string Code
    {
        get => Get<string>();
        set => Set(value);
    }

    /// <summary>
    /// The game-setup code (what a game needs to load the project and enable what the Preview enables),
    /// or null when the Game tab is hidden (issue #7261).
    /// </summary>
    public string? GameSetupCode
    {
        get => Get<string?>();
        set => Set(value);
    }

    [DependsOn(nameof(GameSetupCode))]
    public bool HasGameSetup => GameSetupCode != null;

    #endregion

    public CodeWindowViewModel(IProjectState projectState,
        IFileCommands fileCommands,
        IDialogService dialogService,
        IGuiCommands guiCommands,
        ICodeGenerationAutoSetupService autoSetupService)
    {
        _dialogService = dialogService;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _projectState = projectState;
        _autoSetupService = autoSetupService;
    }

    public FilePath? GetCsprojDirectoryAboveGumx()
    {
        if(_projectState.ProjectDirectory == null)
        {
            return null;
        }
        else
        {
            FilePath gumDirectory = _projectState.ProjectDirectory;
            return GetCsprojDirectoryAboveGumx(gumDirectory);
        }
    }

    FilePath? GetCsprojDirectoryAboveGumx(FilePath filePath)
    {
        if (filePath == null)
        {
            return null;
        }

        var files = _fileCommands.GetFiles(filePath.FullPath)
            .Select(item => new FilePath(item));

        if (files.Any(item => CodeGenerationAutoSetupService.RecognizedProjectFileExtensions.Contains(item.Extension)))
        {
            return filePath;
        }

        var parentDirectory = filePath.GetDirectoryContainingThis();

        if (parentDirectory == null)
        {
            return null;
        }
        else
        {
            return GetCsprojDirectoryAboveGumx(parentDirectory);
        }
    }

    /// <summary>
    /// Returns whether the Code tab should display the "Manual / Auto" setup prompt
    /// rather than the populated code-generation settings grid. True when the project
    /// has a sibling/ancestor .csproj but the user has not yet picked a CodeProjectRoot
    /// and has not explicitly chosen manual setup.
    /// </summary>
    public bool ShouldShowSetup(CodeOutputProjectSettings? settings, bool hasClickedManualSetup)
    {
        if (hasClickedManualSetup)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(settings?.CodeProjectRoot))
        {
            return false;
        }

        return GetCsprojDirectoryAboveGumx() != null;
    }

    public bool HandleAutoSetupClicked(CodeOutputProjectSettings codeOutputProjectSettings)
    {
        var projectFilePath = _projectState.GumProjectSave?.FullFileName;

        if (string.IsNullOrEmpty(projectFilePath))
        {
            _dialogService.ShowMessage("No .csproj file found, so cannot automatically set up code generation.");
            return false;
        }

        AutoSetupResult result = _autoSetupService.Run(projectFilePath);

        if (!result.Success)
        {
            _dialogService.ShowMessage(result.ErrorMessage ?? "Auto setup failed.");
            return false;
        }

        var configured = result.Settings!;
        codeOutputProjectSettings.CodeProjectRoot = configured.CodeProjectRoot;
        codeOutputProjectSettings.ObjectInstantiationType = configured.ObjectInstantiationType;
        codeOutputProjectSettings.OutputLibrary = configured.OutputLibrary;
        codeOutputProjectSettings.RootNamespace = configured.RootNamespace;

        return true;
    }
}

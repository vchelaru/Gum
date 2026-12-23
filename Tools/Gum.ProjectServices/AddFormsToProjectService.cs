using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Managers;
using Gum.ProjectServices.Editing;

namespace Gum.ProjectServices;

/// <inheritdoc/>
public class AddFormsToProjectService : IAddFormsToProjectService
{
    private static readonly string[] AdditionalFilesToCopy = { "UISpriteSheet.png" };
    private static readonly string[] AdditionalFoldersToCopy = { "Fonts", NewProjectLayout.FontCacheFolderName };

    /// <inheritdoc/>
    public AddFormsResult AddFormsTo(string projectFilePath, AddFormsOptions? options = null)
    {
        options ??= new AddFormsOptions();
        var result = new AddFormsResult();

        if (!File.Exists(projectFilePath))
        {
            result.ErrorMessage = $"Project file not found: {projectFilePath}";
            return result;
        }

        IProjectLoader loader = new ProjectLoader();
        ProjectLoadResult targetLoadResult = loader.Load(projectFilePath);
        if (!targetLoadResult.Success || targetLoadResult.Project == null)
        {
            result.ErrorMessage = $"Failed to load project: {targetLoadResult.ErrorMessage}";
            return result;
        }

        GumProjectSave target = targetLoadResult.Project;
        string targetDirectory = Path.GetDirectoryName(Path.GetFullPath(projectFilePath)) ?? string.Empty;
        bool isJsonFormat = GumProjectSave.IsJsonFormat(projectFilePath);
        bool useCompact = target.Version >= (int)GumProjectSave.GumxVersions.AttributeVersion;

        string tempDirectory = Path.Combine(Path.GetTempPath(), "GumAddForms_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        try
        {
            // The template is always extracted as XML into a throwaway scratch project, regardless
            // of the target's own format - it's cheap and discarded, and lets every added element
            // be re-saved once, below, directly in the target's actual format.
            string tempProjectPath = Path.Combine(tempDirectory, "GumProject.gumx");
            IFormsTemplateCreator formsCreator = new FormsTemplateCreator();
            formsCreator.Create(tempProjectPath);

            ProjectLoadResult templateLoadResult = loader.Load(tempProjectPath);
            if (!templateLoadResult.Success || templateLoadResult.Project == null)
            {
                throw new InvalidOperationException(
                    $"Failed to load the extracted Forms template: {templateLoadResult.ErrorMessage}");
            }

            GumProjectSave template = templateLoadResult.Project;

            string? rejection = new ImportVersionGate().GetRejection(
                template.Version, target.Version, "The Forms template");
            if (rejection != null)
            {
                result.ErrorMessage = rejection;
                return result;
            }

            List<ComponentSave> addedComponents = options.BehaviorsOnly
                ? new List<ComponentSave>()
                : AddMissing(
                    template.Components, c => c.Name,
                    target.Components, target.ComponentReferences,
                    template.ComponentReferences);

            List<StandardElementSave> addedStandards = options.BehaviorsOnly
                ? new List<StandardElementSave>()
                : AddMissing(
                    template.StandardElements, s => s.Name,
                    target.StandardElements, target.StandardElementReferences,
                    template.StandardElementReferences);

            // Computed before the missing behaviors are added, so a behavior added in this run is
            // never also counted as replaced.
            List<BehaviorSave> replacedBehaviors = options.OverwriteBehaviors
                ? ReplaceDifferingBehaviors(template, target, targetDirectory, tempDirectory, isJsonFormat, useCompact,
                    result.SkippedLinkedBehaviors)
                : new List<BehaviorSave>();

            // A replaced behavior may have gained categories or states; its implementers get them the way
            // they would on adding the behavior. Existing states keep their values.
            IComponentBehaviorLogic componentBehaviors = new ComponentBehaviorLogic(new StateCreationLogic(), new CategoryVariablePropagator());
            List<ElementSave> elementsGainingStates;
            // The added states take default values, which are looked up through ObjectFinder.
            using (ObjectFinder.UseOnThisThread(new ObjectFinder { GumProjectSave = target }))
            {
                elementsGainingStates = replacedBehaviors
                    .SelectMany(behavior => componentBehaviors.AddCategoriesToImplementers(target, behavior))
                    .Distinct()
                    .ToList();
            }

            List<BehaviorSave> addedBehaviors = AddMissingBehaviors(template, target);

            result.AddedComponents.AddRange(addedComponents.Select(c => c.Name));
            result.AddedStandards.AddRange(addedStandards.Select(s => s.Name));
            result.AddedBehaviors.AddRange(addedBehaviors.Select(b => b.Name));
            result.ReplacedBehaviors.AddRange(replacedBehaviors.Select(b => b.Name));
            result.ElementsGainingStates.AddRange(elementsGainingStates.Select(e => e.Name));

            // Save the project shell (updated reference lists) without touching any already-existing
            // element file - only the newly-added elements and those that gained states are written below.
            target.Save(projectFilePath, saveElements: false);

            string componentExtension = isJsonFormat ? GumProjectSave.ComponentJsonExtension : GumProjectSave.ComponentExtension;
            foreach (var componentSave in addedComponents)
            {
                componentSave.Save(
                    Path.Combine(targetDirectory, ElementReference.ComponentSubfolder, componentSave.Name + "." + componentExtension),
                    useCompact);
            }

            foreach (ElementSave element in elementsGainingStates)
            {
                element.Save(
                    Path.Combine(targetDirectory, element.Subfolder, element.Name + "." + element.GetFileExtension(isJsonFormat)),
                    useCompact);
            }

            string standardExtension = isJsonFormat ? GumProjectSave.StandardJsonExtension : GumProjectSave.StandardExtension;
            foreach (var standardSave in addedStandards)
            {
                standardSave.Save(
                    Path.Combine(targetDirectory, ElementReference.StandardSubfolder, standardSave.Name + "." + standardExtension),
                    useCompact);
            }

            string behaviorExtension = isJsonFormat ? BehaviorReference.JsonExtension : BehaviorReference.Extension;
            foreach (var behaviorSave in addedBehaviors)
            {
                behaviorSave.Save(
                    Path.Combine(targetDirectory, BehaviorReference.Subfolder, behaviorSave.Name + "." + behaviorExtension),
                    useCompact);
            }

            if (!options.BehaviorsOnly)
            {
                CopyAdditionalFilesIfMissing(tempDirectory, targetDirectory);
            }

            result.Success = true;
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }

        return result;
    }

    // Shared logic for Components and Standards: both are ElementSave lists paired with an
    // ElementReference list keyed by Name. Behaviors are handled separately (BehaviorReference is
    // not an ElementReference and needs its own SourcePath handling - see AddMissingBehaviors).
    private static List<TElement> AddMissing<TElement>(
        List<TElement> templateElements, Func<TElement, string> getName,
        List<TElement> targetElements, List<ElementReference> targetReferences,
        List<ElementReference> templateReferences)
    {
        var added = new List<TElement>();

        foreach (var templateElement in templateElements)
        {
            string name = getName(templateElement);
            bool alreadyPresent = targetReferences.Any(r => r.Name == name);
            if (alreadyPresent)
            {
                continue;
            }

            var templateReference = templateReferences.First(r => r.Name == name);
            targetReferences.Add(new ElementReference
            {
                Name = templateReference.Name,
                ElementType = templateReference.ElementType
            });
            targetElements.Add(templateElement);
            added.Add(templateElement);
        }

        targetReferences.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        targetElements.Sort((a, b) => string.CompareOrdinal(getName(a), getName(b)));

        return added;
    }

    private static List<BehaviorSave> AddMissingBehaviors(GumProjectSave template, GumProjectSave target)
    {
        var added = new List<BehaviorSave>();

        foreach (var behaviorSave in template.Behaviors)
        {
            bool alreadyPresent = target.BehaviorReferences.Any(r => r.Name == behaviorSave.Name);
            if (alreadyPresent)
            {
                continue;
            }

            target.BehaviorReferences.Add(new BehaviorReference { Name = behaviorSave.Name });
            target.Behaviors.Add(behaviorSave);
            added.Add(behaviorSave);
        }

        target.BehaviorReferences.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        target.Behaviors.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));

        return added;
    }

    // Both behaviors are serialized the same way before comparing, so a file that differs only in
    // formatting (the template's embedded copy versus a re-saved one) is not replaced. The existing
    // file is read raw: the loaded BehaviorSave already carries the reference's
    // DefaultImplementationOverride, which would make every overridden behavior look different.
    // DefaultImplementation belongs to the project (a theme points it at its own controls), so the
    // existing file's value is kept and never counts as a difference.
    // The project's own file is overwritten in place, keeping its reference (and any override).
    // A reference with a SourcePath links a shared file, so it is skipped.
    private static List<BehaviorSave> ReplaceDifferingBehaviors(
        GumProjectSave template, GumProjectSave target, string targetDirectory, string tempDirectory,
        bool isJsonFormat, bool useCompact, List<string> skippedLinked)
    {
        var replaced = new List<BehaviorSave>();
        string extension = isJsonFormat ? BehaviorReference.JsonExtension : BehaviorReference.Extension;
        string compareDirectory = Path.Combine(tempDirectory, "BehaviorCompare");
        Directory.CreateDirectory(compareDirectory);

        foreach (BehaviorSave templateBehavior in template.Behaviors)
        {
            BehaviorReference? reference = target.BehaviorReferences.FirstOrDefault(r => r.Name == templateBehavior.Name);
            if (reference == null)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(reference.SourcePath))
            {
                skippedLinked.Add(templateBehavior.Name);
                continue;
            }

            string existingPath = Path.Combine(targetDirectory, reference.GetRelativeFilePath(isJsonFormat));
            BehaviorSave? existing = File.Exists(existingPath)
                ? BehaviorReference.DeserializeBehavior(existingPath, target.Version)
                : null;
            if (existing != null)
            {
                templateBehavior.DefaultImplementation = existing.DefaultImplementation;
            }

            byte[] templateBytes = templateBehavior.SaveAndGetBytes(
                Path.Combine(compareDirectory, "template." + extension), useCompact);
            bool isSame = existing != null &&
                existing.SaveAndGetBytes(Path.Combine(compareDirectory, "existing." + extension), useCompact)
                    .AsSpan().SequenceEqual(templateBytes);
            if (isSame)
            {
                continue;
            }

            templateBehavior.Save(existingPath, useCompact);
            replaced.Add(templateBehavior);
        }

        return replaced;
    }

    // Fonts, the baked FontCache and UISpriteSheet.png aren't tracked by any reference list -
    // components/standards just look them up by relative path at runtime - so copying them is a plain
    // skip-if-exists file copy rather than anything reference-list driven.
    private static void CopyAdditionalFilesIfMissing(string tempDirectory, string targetDirectory)
    {
        foreach (string folder in AdditionalFoldersToCopy)
        {
            string tempFolder = Path.Combine(tempDirectory, folder);
            if (!Directory.Exists(tempFolder))
            {
                continue;
            }

            string targetFolder = Path.Combine(targetDirectory, folder);
            Directory.CreateDirectory(targetFolder);
            foreach (string file in Directory.GetFiles(tempFolder))
            {
                string destination = Path.Combine(targetFolder, Path.GetFileName(file));
                if (!File.Exists(destination))
                {
                    File.Copy(file, destination);
                }
            }
        }

        foreach (string fileName in AdditionalFilesToCopy)
        {
            string source = Path.Combine(tempDirectory, fileName);
            string destination = Path.Combine(targetDirectory, fileName);
            if (File.Exists(source) && !File.Exists(destination))
            {
                File.Copy(source, destination);
            }
        }
    }
}

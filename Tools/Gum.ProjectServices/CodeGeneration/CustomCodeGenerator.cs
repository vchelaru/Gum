using Gum.DataTypes;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Gum.ProjectServices.CodeGeneration
{
    public class CustomCodeGenerator
    {
        public CustomCodeGenerator(CodeGenerator codeGenerator, CodeGenerationNameVerifier nameVerifier)
        {
            _codeGenerator = codeGenerator;
            _nameVerifier = nameVerifier;
        }

        private CodeGenerator _codeGenerator;
        private readonly CodeGenerationNameVerifier _nameVerifier;

        public string GetCustomCodeForElement(ElementSave element, 
            CodeOutputElementSettings elementSettings, 
            CodeOutputProjectSettings projectSettings)
        {
            var stringBuilder = new StringBuilder();
            int tabCount = 0;

            #region Using Statements

            int resolvedSyntaxVersion = _codeGenerator.ResolveSyntaxVersion(projectSettings);

            if (!string.IsNullOrWhiteSpace(projectSettings.CommonUsingStatements))
            {
                stringBuilder.AppendLine(CodeGenerator.TranslateLegacyUsingStatements(
                    projectSettings.CommonUsingStatements, resolvedSyntaxVersion));
            }

            if (!string.IsNullOrEmpty(elementSettings?.UsingStatements))
            {
                stringBuilder.AppendLine(CodeGenerator.TranslateLegacyUsingStatements(
                    elementSettings.UsingStatements, resolvedSyntaxVersion));
            }

            bool declaresGumUI = HasGumService(projectSettings.OutputLibrary);
            if (declaresGumUI)
            {
                bool addedUsing = AppendUsingIfMissing(stringBuilder, CodeGenerator.GetGumServiceNamespace(resolvedSyntaxVersion));
                if (projectSettings.OutputLibrary == OutputLibrary.GumForms)
                {
                    // AddToRoot on a Forms control is an extension method in this namespace.
                    addedUsing |= AppendUsingIfMissing(stringBuilder, "Gum.Forms.Controls");
                }
                if (addedUsing)
                {
                    stringBuilder.AppendLine();
                }
            }
            #endregion

            #region Namespace Header/Opening {

            string namespaceName = _codeGenerator.GetElementNamespace(element, elementSettings, projectSettings);

            // Same form as the generated half of the class.
            bool hasBlockNamespace = !string.IsNullOrEmpty(namespaceName) &&
                !_codeGenerator.ResolveUseFileScopedNamespace(projectSettings);

            if (hasBlockNamespace)
            {
                stringBuilder.AppendLine(ToTabs(tabCount) + $"namespace {namespaceName}");
                stringBuilder.AppendLine(ToTabs(tabCount) + "{");
                tabCount++;
            }
            else if (!string.IsNullOrEmpty(namespaceName))
            {
                stringBuilder.AppendLine($"namespace {namespaceName};");
                stringBuilder.AppendLine();
            }

            #endregion

            #region Class Header/Opening {

            string classHeader = GetClassHeader(element, projectSettings);

            stringBuilder.AppendLine(ToTabs(tabCount) + classHeader);
            stringBuilder.AppendLine(ToTabs(tabCount) + "{");
            tabCount++;
            #endregion

            if (declaresGumUI)
            {
                // Lets custom code use GumUI the way the docs do; otherwise only Game1 declares it.
                stringBuilder.AppendLine(ToTabs(tabCount) + GumUIPropertyLine);
                stringBuilder.AppendLine();
            }

            stringBuilder.AppendLine(ToTabs(tabCount) + "partial void CustomInitialize()");
            stringBuilder.AppendLine(ToTabs(tabCount) + "{");
            stringBuilder.AppendLine(ToTabs(tabCount));
            stringBuilder.AppendLine(ToTabs(tabCount) + "}");

            #region Class Closing }
            tabCount--;
            stringBuilder.AppendLine(ToTabs(tabCount) + "}");
            #endregion

            if (hasBlockNamespace)
            {
                tabCount--;
                stringBuilder.AppendLine(ToTabs(tabCount) + "}");
            }

            return stringBuilder.ToString();
        }

        public string GetClassHeader(ElementSave element, CodeOutputProjectSettings projectSettings)
        {
            string inheritance = projectSettings.InheritanceLocation == InheritanceLocation.InCustomCode
                ? GetBaseClass(element, projectSettings) ?? string.Empty
                : string.Empty;

            string classHeader = GetClassNameDeclaration(element, projectSettings);
            if(!string.IsNullOrEmpty(inheritance))
            {
                classHeader += $" : {inheritance}";
            }
            return classHeader;
        }

        /// <summary>The class header without its base: <c>partial class Name</c>.</summary>
        // intentionally do not include "public" or "internal" so the user can customize this as desired
        // https://github.com/vchelaru/Gum/issues/581
        public string GetClassNameDeclaration(ElementSave element, CodeOutputProjectSettings projectSettings) =>
            $"partial class {GetClassName(element, element.Name, projectSettings)}";

        /// <summary>
        /// The class name <paramref name="element"/> has, or had, when named <paramref name="elementName"/> (folder included).
        /// </summary>
        public string GetClassName(ElementSave element, string elementName, CodeOutputProjectSettings projectSettings) =>
            _codeGenerator.GetClassNameForType(elementName, element.GetType(),
                _codeGenerator.GetVisualApiForElement(element), CreateContext(element, projectSettings), out _) ?? string.Empty;

        /// <summary>
        /// The class names <paramref name="element"/> has in each output library, for a caller that doesn't know which
        /// one a file was generated for.
        /// </summary>
        public IReadOnlyList<string> GetClassNamesInEveryLibrary(ElementSave element, CodeOutputProjectSettings projectSettings) =>
            InEveryLibrary(projectSettings).Select(settings => GetClassName(element, element.Name, settings)).Distinct().ToList();

        /// <summary>
        /// What <see cref="GetBaseClass"/> returns in each output library, like <see cref="GetClassNamesInEveryLibrary"/>.
        /// </summary>
        public IReadOnlyList<string> GetBaseClassesInEveryLibrary(ElementSave element, CodeOutputProjectSettings projectSettings) =>
            InEveryLibrary(projectSettings).Select(settings => GetBaseClass(element, settings) ?? string.Empty).Distinct().ToList();

        private static IEnumerable<CodeOutputProjectSettings> InEveryLibrary(CodeOutputProjectSettings projectSettings) =>
            Enum.GetValues(typeof(OutputLibrary)).Cast<OutputLibrary>().Distinct().Select(projectSettings.WithOutputLibrary);

        /// <summary>
        /// The qualified class name <paramref name="element"/> has, or had, when named <paramref name="elementName"/>
        /// (folder included), in the form <see cref="GetBaseClass"/> writes for the elements deriving from it.
        /// </summary>
        public string GetQualifiedClassName(ElementSave element, string elementName,
            CodeOutputElementSettings? elementSettings, CodeOutputProjectSettings projectSettings) =>
            CodeGenerator.ToQualifiedElementName(
                _codeGenerator.GetElementNamespace(elementName, element.GetType(), elementSettings, projectSettings),
                GetClassName(element, elementName, projectSettings));

        private CodeGenerationContext CreateContext(ElementSave element, CodeOutputProjectSettings projectSettings) =>
            new CodeGenerationContext(_nameVerifier, element)
            {
                CodeOutputProjectSettings = projectSettings,
                ResolvedSyntaxVersion = _codeGenerator.ResolveSyntaxVersion(projectSettings)
            };

        /// <summary>
        /// The base class the element's partial class declares, in whichever half
        /// <see cref="CodeOutputProjectSettings.InheritanceLocation"/> puts it; null when there is none.
        /// </summary>
        public string? GetBaseClass(ElementSave element, CodeOutputProjectSettings projectSettings) =>
            CodeGenerator.GetInheritance(element, projectSettings, _codeGenerator.ResolveSyntaxVersion(projectSettings), _nameVerifier,
                _codeGenerator.AreBehaviorsDisabledByEngineProfile,
                baseElement => _codeGenerator.GetSavedElementNamespace(baseElement, projectSettings));

        /// <summary>
        /// The property a new custom code stub declares when its output library's runtimes have a
        /// <c>GumService</c>. <see cref="CustomCodeStubDetector"/> treats it as part of the stub.
        /// </summary>
        public const string GumUIPropertyLine = "GumService GumUI => GumService.Default;";

        // The legacy Skia, Xamarin.Forms, WPF and MAUI outputs target hosts that may have no GumService.
        private static bool HasGumService(OutputLibrary outputLibrary) =>
            outputLibrary == OutputLibrary.GumForms || CodeGenerator.UsesUnifiedGumRuntime(outputLibrary);

        private static bool AppendUsingIfMissing(StringBuilder stringBuilder, string namespaceName)
        {
            string usingLine = $"using {namespaceName};";
            bool alreadyPresent = stringBuilder.ToString()
                .Split('\n')
                .Any(line => line.Trim() == usingLine);
            if (!alreadyPresent)
            {
                stringBuilder.AppendLine(usingLine);
            }
            return !alreadyPresent;
        }

        private static string ToTabs(int tabCount) => new string(' ', tabCount * 4);

    }
}

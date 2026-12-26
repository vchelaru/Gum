using Gum;
using Gum.DataTypes;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System.Runtime.CompilerServices;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;

using Gum.DataTypes.Variables;
using Gum.Managers;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Gum.Collections;


#if !FRB
using Gum.StateAnimation.Runtime;
#endif

namespace GumRuntime
{
    public static class ElementSaveExtensions
    {
        // The element-type table is layered: ElementTypeRegistry.Base holds registrations made outside
        // any service (module initializers, startup code), and each GumContext holds the ones made while
        // its service was active. Writes go to the active context's layer, else the base. Reads see the
        // current context's layer plus the base, newest registration first (#6066).
        private static ElementTypeRegistry WriteLayer =>
            GumContext.RegisteringShared ? ElementTypeRegistry.Base : GumContext.Current?.ElementTypes ?? ElementTypeRegistry.Base;
        private static ElementTypeRegistry? ReadLayer => GumContext.Current?.ElementTypes;

        /// <summary>
        /// Evaluates a variable reference's right side. The 4th argument is the live,
        /// already-laid-out <see cref="GraphicalUiElement"/> that owns the reference (null when
        /// applying against pure <see cref="StateSave"/> data with no live tree, e.g. the tool's
        /// design-time apply path with no wireframe rendered) - it lets the evaluator resolve
        /// runtime-computed identifiers like <c>AbsoluteWidth</c> that don't exist on authored data.
        /// </summary>
        public static Func<StateSave, string, string?, GraphicalUiElement?, object?>? CustomEvaluateExpression;

        /// <summary>
        /// Replaces each design token (<c>{Brand:color.primary}</c>) in a reference's right side with a literal of its
        /// value before the right side is evaluated. The Gum tool and gumcli set it (<c>DesignTokenResolution</c>), and so
        /// does a game whose .gumx lists token files (<c>RuntimeDesignTokens</c>); while it is null a row holding a token
        /// is skipped and keeps its baked value. See <see cref="DesignTokenReferences"/>.
        /// </summary>
        public static DesignTokenResolveHandler? CustomResolveDesignTokens;

        // The value Gum.Expressions evaluated but refused to cast to the desired type, left here by the evaluator behind
        // CustomEvaluateExpression (which can only return null) so the reference can say why it was not applied (#6463).
        // TryReadReference clears it before each evaluation and reads it right after, so an evaluator that does not set it
        // simply reports nothing. It is a side channel, not a second evaluation: a live row that is refused every frame
        // must not evaluate twice. Evaluators must not nest: a wrapper that evaluates a second expression inside
        // CustomEvaluateExpression makes the outer reference report the inner value.
#nullable enable
        [ThreadStatic]
        internal static object? RejectedCastValue;

        // Why Gum.Expressions gave no value for a right side whose names all exist ("is not a valid expression", "divides
        // by zero"), the same kind of side channel as RejectedCastValue.
        [ThreadStatic]
        internal static string? EvaluationFailure;

        /// <summary>
        /// Says why the evaluator behind <see cref="CustomEvaluateExpression"/> gives no value for
        /// <paramref name="rightSide"/> read against <paramref name="stateSave"/> although every name it reads exists
        /// ("is not a valid expression", "divides by zero"). Null when it has a value, reads a missing name, or no
        /// evaluator is wired. A variable reference that fails this way keeps its value and is reported.
        /// </summary>
        public static string? FindEvaluationProblem(StateSave stateSave, string rightSide)
        {
            if (CustomEvaluateExpression == null || !TryResolveDesignTokens(ref rightSide))
            {
                return null;
            }
            EvaluationFailure = null;
            RejectedCastValue = null;
            object? value = CustomEvaluateExpression(stateSave, rightSide, null, null);
            string? failure = value == null ? EvaluationFailure : null;
            EvaluationFailure = null;
            RejectedCastValue = null;
            return failure;
        }
#nullable restore

        /// <summary>
        /// Enumerates every value a reference's right side could resolve to (all ternary
        /// branches, not just the one the condition currently selects). Same arguments as
        /// <see cref="CustomEvaluateExpression"/>. Set by <c>GumExpressionService.Initialize()</c>;
        /// used by <see cref="GetAllVariableReferenceBranches"/> for font bulk-generation
        /// (see issue #4042) so it can pregenerate every branch of a conditional Font-affecting
        /// expression instead of only the one active at collection time.
        /// </summary>
        public static Func<StateSave, string, string?, GraphicalUiElement?, IEnumerable<object>>? CustomEvaluateExpressionAllBranches;

        /// <summary>
        /// Associates an element name with a strongly-typed <see cref="GraphicalUiElement"/> subclass
        /// (typically a codegen'd <c>*Runtime</c> class) that Gum instantiates reflectively whenever
        /// that element is built from its <see cref="ElementSave"/>.
        /// </summary>
        /// <remarks>
        /// The <c>DynamicallyAccessedMembers</c> annotation on <paramref name="gueInheritingType"/> is
        /// what keeps this working under <c>PublishTrimmed</c>/<c>PublishAot</c> (issue #4318).
        /// Callers pass a literal <c>typeof(X)</c>, so the trimmer follows the annotation and preserves
        /// X's constructors - <c>typeof(X)</c> on its own roots the type but not its members, and the
        /// <c>(bool, bool)</c> constructor this registry needs is otherwise referenced by nothing.
        /// Prefer <see cref="RegisterGueInstantiation{T}"/>, which needs no reflection at all.
        /// </remarks>
        public static void RegisterGueInstantiationType(
            string elementName,
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
            Type gueInheritingType,
            bool overwriteIfAlreadyExists = true)
        {
            if(overwriteIfAlreadyExists)
            {
                WriteLayer.SetType(elementName, gueInheritingType);
            }
            else
            {
                if(IsRegistered(elementName) == false)
                {
                    WriteLayer.SetType(elementName, gueInheritingType);
                }
            }
        }

        /// <summary>
        /// Registers a factory that produces a strongly-typed <see cref="GraphicalUiElement"/>
        /// wrapper (e.g. <c>ContainerRuntime</c>, <c>SpriteRuntime</c>, <c>CircleRuntime</c>)
        /// for the given base-type name. This is the <b>primary</b> way Gum builds the visual
        /// tree: the wrapper's constructor installs its own inner renderable via
        /// <c>SetContainedObject</c>, so its rendering, layout, and behavior are fully its own.
        /// </summary>
        /// <remarks>
        /// Prefer this over <see cref="CustomCreateGraphicalComponentFunc"/> for every new
        /// base type. The custom-func path is a fallback for cases where no strongly-typed
        /// wrapper has been registered; see <c>Gum.Wireframe.FallbackRenderableFactory</c>
        /// and <see href="https://github.com/vchelaru/Gum/issues/2915">issue #2915</see> for
        /// the architectural background.
        /// <para>
        /// A registration for a standard type (for example a <c>TextRuntime</c> subclass for
        /// <c>"Text"</c>) survives a repeat <c>SystemManagers.Initialize</c>, which registers only the
        /// standard types missing from the registry and never overrides a host registration. To
        /// return to the stock runtimes, call <see cref="Reset"/> and then <c>SystemManagers.Initialize</c>.
        /// </para>
        /// </remarks>
        public static void RegisterGueInstantiation<T>(string elementName, Func<T> templateFunc) where T : GraphicalUiElement
        {
            WriteLayer.SetFunc(elementName, templateFunc);
        }

        /// <summary>
        /// Registers a factory for <paramref name="elementName"/> like
        /// <see cref="RegisterGueInstantiation{T}(string, Func{T})"/>. When
        /// <paramref name="overwriteIfAlreadyExists"/> is false and the name already has a
        /// registration, the existing one is kept.
        /// </summary>
        public static void RegisterGueInstantiation<T>(string elementName, Func<T> templateFunc, bool overwriteIfAlreadyExists) where T : GraphicalUiElement
        {
            if (overwriteIfAlreadyExists || !IsRegistered(elementName))
            {
                WriteLayer.SetFunc(elementName, templateFunc);
            }
        }

        /// <summary>
        /// Records <paramref name="backend"/> as the owner of the standard runtimes in the layer being written.
        /// Returns true when another backend, or none, registered them there last; the caller then overwrites
        /// them, so a process that initializes skia, then MonoGame, then skia again builds skia runtimes.
        /// Returns false when the backend's own registrations are already in effect, so a repeat Initialize
        /// keeps a host's replacements.
        /// </summary>
        internal static bool ClaimStandardRuntimes(object backend)
        {
            ElementTypeRegistry layer = WriteLayer;
            bool claimed = !Equals(layer.StandardRuntimesOwner, backend);
            layer.StandardRuntimesOwner = backend;
            return claimed;
        }

        internal static bool IsRegistered(string elementName)
        {
            return ElementTypeRegistry.Base.ContainsName(elementName)
                || (ReadLayer?.ContainsName(elementName) ?? false);
        }


        public static void RegisterDefaultInstantiationType<T>(Func<T> templateFunc) where T : GraphicalUiElement
        {
            WriteLayer.SetTemplate(templateFunc);
        }

        /// <summary>
        /// Removes the element-name registrations made through
        /// <see cref="RegisterGueInstantiationType"/> whose registered type matches
        /// <paramref name="shouldRemove"/>.
        /// </summary>
        public static void UnregisterGueInstantiationTypes(Func<Type, bool> shouldRemove)
        {
            ElementTypeRegistry.Base.RemoveTypes(shouldRemove);
            ReadLayer?.RemoveTypes(shouldRemove);
        }

        /// <summary>
        /// Clears the current service's registrations. The process-wide registrations and the shared
        /// hooks below are cleared only when no other service is still live, so one service's
        /// Uninitialize does not unregister the types another service builds with.
        /// </summary>
        public static void ClearRegistrations()
        {
            ReadLayer?.Clear();

            if (!GumContext.HasLiveContextOtherThan(GumContext.Current))
            {
                ElementTypeRegistry.Base.Clear();
                CustomCreateGraphicalComponentFunc = null;
                CustomEvaluateExpression = null;
                CustomEvaluateExpressionAllBranches = null;
            }
        }



        public static GraphicalUiElement CreateGueForElement(ElementSave elementSave, bool fullInstantiation = false, string? genericType = null)
        {
#if FULL_DIAGNOSTICS
            if (elementSave == null)
            {
                throw new ArgumentNullException(nameof(elementSave));
            }
            if (elementSave.Name == null)
            {
                throw new InvalidOperationException("The argument ElementSave must have a name");
            }

#endif
            GraphicalUiElement? toReturn = null;

            toReturn = TryCreateStrongTypeForElement(elementSave, fullInstantiation, genericType);

            if (toReturn == null)
            {
                Func<GraphicalUiElement>? templateFunc = ElementTypeRegistry.GetTemplate(ReadLayer);
                if (templateFunc != null)
                {
                    toReturn = templateFunc();
                }
            }

            if (toReturn == null)
            {
                toReturn = new GraphicalUiElement();
            }


            toReturn.ElementSave = elementSave;
            return toReturn;
        }

        // ElementTypeRegistry stores plain Types, which cannot carry the
        // DynamicallyAccessedMembers annotation that RegisterGueInstantiationType declares on the way
        // in. The constructors are preserved at each registration site, so reading them back out is
        // safe even though the annotation does not survive the round trip.
        [UnconditionalSuppressMessage("Trimming", "IL2072",
            Justification = "Types reach this dictionary only via RegisterGueInstantiationType, whose parameter is annotated with PublicConstructors.")]
        private static GraphicalUiElement? TryCreateStrongTypeForElement(ElementSave elementSave, bool fullInstantiation, string? genericType)
        {
            GraphicalUiElement? toReturn = null;
            var elementName = elementSave.Name;
            var attemptedGenericLookup = false;
            if (!string.IsNullOrEmpty(genericType))
            {
                elementName = elementName + "<T>";
                attemptedGenericLookup = true;
            }

            ElementTypeRegistry? layer = ReadLayer;

            if (ElementTypeRegistry.TryGetFunc(layer, elementName, out Func<GraphicalUiElement>? registeredFunc))
            {
                toReturn = registeredFunc();
            }
            else if (ElementTypeRegistry.TryGetType(layer, elementName, out Type? registeredType))
            {
                // This code allows systems (like games that use Gum) to assign types
                // to their GraphicalUiElements so that users of the code can work with
                // strongly-typed Gum objects.
                var type = registeredType;

                if (!string.IsNullOrEmpty(genericType))
                {
                    if (!ElementTypeRegistry.TryGetType(layer, genericType!, out Type? genericArgument))
                    {
                        throw new KeyNotFoundException($"No runtime type is registered for {genericType}");
                    }
                    type = MakeGenericRuntimeType(type, genericArgument);
                }

                toReturn = InstantiateRegisteredType(type, elementName, fullInstantiation);
            }
            else if (attemptedGenericLookup)
            {
                // fall back to non-generic lookup if the generic type was not registered
                elementName = elementSave.Name;
                if (ElementTypeRegistry.TryGetFunc(layer, elementName, out Func<GraphicalUiElement>? fallbackFunc))
                {
                    toReturn = fallbackFunc();
                }
                else if (ElementTypeRegistry.TryGetType(layer, elementName, out Type? fallbackType))
                {
                    toReturn = InstantiateRegisteredType(fallbackType, elementName, fullInstantiation);
                }
            }

            if (toReturn == null)
            {
                // try inheritance:
                var baseTypeName = elementSave.BaseType;

                if(!string.IsNullOrEmpty(baseTypeName))
                {
                    var baseElement = ObjectFinder.Self.GetBaseElement(elementSave);

                    if(baseElement != null)
                    {
                        toReturn = TryCreateStrongTypeForElement(baseElement, fullInstantiation, genericType);
                    }
                    // If it has a base type, but we can't resolve it, it's an error.
                    // We can still create something useful to avoid falling apart here, unless the editor wants
                    // this component outlined (#7417): then leave the renderable empty so the factory is asked
                    // for the base type (Container) and supplies the dotted outline.
                    // A screen's renderable is left empty too: CreateGraphicalComponent makes it and gives the
                    // screen its full size, whether or not it has a base screen (#9519).
                    if (toReturn == null && elementSave is not ScreenSave && !ShouldLeaveRenderableForOutline(elementSave))
                    {
                        toReturn = new GraphicalUiElement(new InvisibleRenderable());
                    }
                }
            }

            return toReturn;
        }

        // True when the editor draws outlines, a factory exists to supply one, and the component and every
        // component it derives from has no instances of its own, ending at the standard Container (a
        // StackPanel). A component with children of its own (directly or inherited) is not outlined.
        private static bool ShouldLeaveRenderableForOutline(ElementSave elementSave)
        {
            if (!GraphicalUiElement.ShowLineRectangles || CustomCreateGraphicalComponentFunc == null)
            {
                return false;
            }

            ElementSave? current = elementSave;
            // The depth cap guards against a base type cycle in a hand-edited project.
            for (int depth = 0; depth < 100 && current != null; depth++)
            {
                if (current is StandardElementSave)
                {
                    return current.Name == "Container";
                }
                if (current.Instances.Count > 0)
                {
                    return false;
                }
                current = ObjectFinder.Self.GetBaseElement(current);
            }
            return false;
        }

        /// <summary>
        /// Builds a registered runtime type, preferring the <c>(bool fullInstantiation, bool
        /// tryCreateFormsObject)</c> constructor that codegen'd runtimes declare and falling back to a
        /// parameterless one (InteractiveGue in MonoGame Gum).
        /// </summary>
        /// <remarks>
        /// The suppressions are safe because every <paramref name="type"/> reaching this method was
        /// registered through <see cref="RegisterGueInstantiationType"/>, whose parameter carries
        /// <see cref="DynamicallyAccessedMemberTypes.PublicConstructors"/>; the trimmer preserves the
        /// constructors at each registration site. Only the round-trip through an unannotated
        /// <c>Dictionary&lt;string, Type&gt;</c> loses that annotation, which is what the analyzer is
        /// reporting.
        /// </remarks>
        private static GraphicalUiElement? InstantiateRegisteredType(
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
            Type type,
            string elementName,
            bool fullInstantiation)
        {
            var constructorWithArgs = type.GetConstructor(new Type[] { typeof(bool), typeof(bool) });
            if (constructorWithArgs != null)
            {
                return constructorWithArgs.Invoke(new object[] { fullInstantiation, true }) as GraphicalUiElement;
            }

            // For InteractiveGue in MonoGame Gum
            if (type.GetConstructor(Type.EmptyTypes) != null)
            {
                return (GraphicalUiElement)Activator.CreateInstance(type)!;
            }

            throw new InvalidOperationException(
                $"The runtime type {type.Name}, registered for the Gum element \"{elementName}\", has neither a " +
                "(bool fullInstantiation, bool tryCreateFormsObject) constructor nor a parameterless one, so Gum " +
                "cannot create it." + Environment.NewLine +
                "If this is a trimmed or Native AOT build and the type does declare that constructor in source, " +
                "the trimmer removed it because nothing else in the app calls it. Rebuild against a Gum version " +
                "that annotates RegisterGueInstantiationType (issue #4318), or add " +
                $"<TrimmerRootAssembly Include=\"{type.Assembly.GetName().Name}\" /> to the project as a workaround.");
        }

        /// <remarks>
        /// Generic Gum components need a runtime-constructed closed type. Native AOT can only supply
        /// one when the instantiation is statically reachable, so this stays a documented limitation
        /// rather than something the annotation above can fix.
        /// </remarks>
        [UnconditionalSuppressMessage("Trimming", "IL2055",
            Justification = "Generic Gum components are not supported under Native AOT; the failure is reported at runtime with a targeted message.")]
        [UnconditionalSuppressMessage("AOT", "IL3050",
            Justification = "Generic Gum components are not supported under Native AOT; the failure is reported at runtime with a targeted message.")]
        private static Type MakeGenericRuntimeType(Type openType, Type argumentType)
        {
            try
            {
                return openType.MakeGenericType(argumentType);
            }
            // PlatformNotSupportedException derives from NotSupportedException, so this covers both
            // shapes ILC can throw for an instantiation it could not precompile.
            catch (NotSupportedException exception)
            {
                throw new InvalidOperationException(
                    $"Gum could not create the generic runtime type {openType.Name}<{argumentType.Name}>. Generic Gum " +
                    "components require the closed type to be constructed at runtime, which Native AOT does not support " +
                    "unless that exact instantiation is already reachable from code.", exception);
            }
        }

        public static GraphicalUiElement ToGraphicalUiElement(this ElementSave elementSave,
            ISystemManagers systemManagers,
            bool addToManagers, string? genericType = null)
        {
            // With two or more services, set IGumService.Default to the service these managers belong to before
            // calling this: the build resolves its registrations and project through the default.
            bool isOutermostBuild = _buildDepth == 0;
            if (isOutermostBuild)
            {
                ApplyReferencesOfProjectAwaitingFirstBuild();
            }
            _buildDepth++;
            try
            {
                return ToGraphicalUiElementCore(elementSave, systemManagers, addToManagers, genericType, isOutermostBuild);
            }
            finally
            {
                _buildDepth--;
            }
        }

        // Projects a service loaded from files, whose references have not been applied yet. A file edited by hand
        // (a text editor, a git merge) leaves a reader holding the value it was saved with, and a hot reload shows
        // the end of the chain (#6853), so a fresh load does too (#6881). Applied at the first build rather than at
        // load because the game installs Gum.Expressions after it initializes Gum, and the rows need it to evaluate.
        private static readonly ConditionalWeakTable<GumProjectSave, object> ProjectsAwaitingFirstBuild =
            new ConditionalWeakTable<GumProjectSave, object>();

        /// <summary>
        /// Applies <see cref="ApplyAllVariableReferences"/> to the project the first time a visual is built from it.
        /// Called by each service after it loads a project from files.
        /// </summary>
        internal static void ApplyAllVariableReferencesBeforeFirstBuild(this GumProjectSave project)
        {
            ProjectsAwaitingFirstBuild.AddOrUpdate(project, project);
        }

        private static void ApplyReferencesOfProjectAwaitingFirstBuild()
        {
            GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
            if (project != null && ProjectsAwaitingFirstBuild.Remove(project))
            {
                project.ApplyAllVariableReferences();
            }
        }

        // Nesting depth of ToGraphicalUiElement on this thread; only the outermost build stamps its owner. Per thread:
        // builds on several threads must not corrupt each other's count, which would leave it non-zero for good.
        [ThreadStatic]
        private static int _buildDepth;

        // Elements whose build is in progress. An instance of one of these, met while building its own contents,
        // would recurse until the stack overflows, which cannot be caught (#7468).
        // Per thread, so another thread's build never makes a legitimate instance look circular.
        [ThreadStatic]
        private static HashSet<ElementSave>? _elementsBeingBuiltOfThread;

        private static HashSet<ElementSave> _elementsBeingBuilt =>
            _elementsBeingBuiltOfThread ??= new HashSet<ElementSave>();

        // Takes the report of a skipped circular instance in place of ReportDiagnostic while set: the hot
        // reload adds it to the reload's result, which prints it. Per thread, like the set it reports on.
        [ThreadStatic]
        private static Action<InstanceSave, string>? _circularInstanceReporterOfThread;

        /// <summary>
        /// Treats <paramref name="elementSave"/> as being built until the returned scope is disposed, so an
        /// instance of it created inside the scope is skipped as circular, the way a build of the element skips
        /// it. Hot reload walks an existing tree with this around each visual, so the instances it creates stop
        /// at the same loop a fresh build stops at (#7988).
        /// </summary>
        internal static BuildScope EnterBuild(ElementSave elementSave) =>
            new BuildScope(_elementsBeingBuilt.Add(elementSave) ? elementSave : null);

        /// <summary>
        /// Sends every circular instance skipped on this thread to <paramref name="reporter"/> until the returned
        /// scope is disposed, with the message that would otherwise be raised.
        /// </summary>
        internal static CircularInstanceReportScope ReportCircularInstancesTo(Action<InstanceSave, string> reporter)
        {
            CircularInstanceReportScope scope = new CircularInstanceReportScope(_circularInstanceReporterOfThread);
            _circularInstanceReporterOfThread = reporter;
            return scope;
        }

        internal readonly struct BuildScope : IDisposable
        {
            private readonly ElementSave? _added;

            public BuildScope(ElementSave? added) => _added = added;

            public void Dispose()
            {
                if (_added != null)
                {
                    _elementsBeingBuilt.Remove(_added);
                }
            }
        }

        internal readonly struct CircularInstanceReportScope : IDisposable
        {
            private readonly Action<InstanceSave, string>? _previous;

            public CircularInstanceReportScope(Action<InstanceSave, string>? previous) => _previous = previous;

            public void Dispose() => _circularInstanceReporterOfThread = _previous;
        }

        /// <summary>
        /// True, after reporting it, when <paramref name="instanceElement"/> is already being built higher up the
        /// stack, so building another one for an instance would never end. The instance is skipped.
        /// </summary>
        internal static bool IsCircularInstance(ElementSave instanceElement, InstanceSave instance)
        {
            if (!_elementsBeingBuilt.Contains(instanceElement))
            {
                return false;
            }

            string message = $"Circular instance: {instance.ParentContainer?.Name}.{instance.Name} is an instance of " +
                $"{instanceElement.Name}, which contains it. The instance was not created.";
            if (_circularInstanceReporterOfThread != null)
            {
                _circularInstanceReporterOfThread(instance, message);
            }
            else
            {
                ReportDiagnostic(message);
            }
            return true;
        }

        private static GraphicalUiElement ToGraphicalUiElementCore(ElementSave elementSave,
            ISystemManagers systemManagers, bool addToManagers, string? genericType, bool isOutermostBuild)
        {
            using (EnterBuild(elementSave))
            {
                return BuildElement(elementSave, systemManagers, addToManagers, genericType, isOutermostBuild);
            }
        }

        private static GraphicalUiElement BuildElement(ElementSave elementSave,
            ISystemManagers systemManagers, bool addToManagers, string? genericType, bool isOutermostBuild)
        {
            // No Name: only an instance name names a visual (#8615).
            GraphicalUiElement toReturn = CreateGueForElement(elementSave, genericType: genericType);

            if(toReturn.IsFullyCreated == false)
            {
                elementSave.SetGraphicalUiElement(toReturn, systemManagers);
            }

            //no layering support yet
            if (addToManagers)
            {
                toReturn.AddToManagers(systemManagers, null);
            }
            else if (isOutermostBuild && systemManagers?.Context is GumContext owner)
            {
                // Not attached, so there are no managers to find its service through later: remember it
                // (GumContext.OwnerOf) for font and source-file changes made afterward.
                GumContext.StampBuiltBy(toReturn, owner);
            }

            return toReturn;
        }

        [Obsolete("Use AddStatesAndCategoriesRecursivelyToGue since that more clearly indicates what the method is doing")]
        public static void SetStatesAndCategoriesRecursively(this GraphicalUiElement graphicalElement, ElementSave elementSave) => AddStatesAndCategoriesRecursivelyToGue(graphicalElement, elementSave);

        /// <summary>
        /// Gives <paramref name="graphicalElement"/> the states and categories of <paramref name="elementSave"/> and
        /// its base elements, and the animations the loaded project has for them. The build
        /// from save data and Fully In Code generated constructors both call this, so a visual gets its animations
        /// however it was built (#9386).
        /// </summary>
        public static void AddStatesAndCategoriesRecursivelyToGue(this GraphicalUiElement graphicalElement, ElementSave elementSave)
        {
            if (graphicalElement == null)
            {
                throw new ArgumentNullException(nameof(graphicalElement));
            }
            AddStatesAndCategoriesFromElementChain(graphicalElement, elementSave);
#if !FRB
            AssignAnimationsFromProject(graphicalElement, elementSave);
#endif
        }

#if !FRB
        // Gives the visual the animations of the element and each of its bases (#9387), the element's own first so
        // they keep their indexes, and the nearest element wins a name clash. When the project has none for the chain,
        // the ones an earlier project gave the visual are removed and the ones added in code stay.
        static void AssignAnimationsFromProject(GraphicalUiElement graphicalElement, ElementSave elementSave)
        {
            var elementAnimations = ObjectFinder.Self.GumProjectSave?.ElementAnimations;
            List<AnimationRuntime>? animations = null;
            for (ElementSave? element = elementAnimations?.Count > 0 ? elementSave : null; element != null; element = ObjectFinder.Self.GetBaseElement(element))
            {
                var elementAnimationsSave = elementAnimations!.FirstOrDefault(item => item.ElementName == element.Name);
                if (elementAnimationsSave == null)
                {
                    continue;
                }
                animations ??= new List<AnimationRuntime>();
                foreach (var animation in elementAnimationsSave.ToRuntime())
                {
                    if (!animations.Any(item => item.Name == animation.Name))
                    {
                        animations.Add(animation);
                    }
                }
            }
            if (animations != null)
            {
                graphicalElement.Animations = animations;
                graphicalElement.AnimationsFromProject = new List<AnimationRuntime>(animations);
            }
            else if (graphicalElement.AnimationsFromProject is { } fromProject)
            {
                var addedInCode = graphicalElement.Animations?.Where(item => !fromProject.Contains(item)).ToList();
                graphicalElement.Animations = addedInCode?.Count > 0 ? addedInCode : null;
                graphicalElement.AnimationsFromProject = null;
            }
        }
#endif

        static void AddStatesAndCategoriesFromElementChain(GraphicalUiElement graphicalElement, ElementSave elementSave)
        {
            if (graphicalElement.mStates == null && graphicalElement.mCategories == null)
            {
                // Nothing to merge into: point at the set every visual built from this element shares,
                // built again whenever the element chain's states or categories change.
                StatesAndCategoriesSnapshot snapshot = StatesAndCategoriesSnapshot.GetFor(elementSave);
                graphicalElement.mStates = snapshot.States;
                graphicalElement.mCategories = snapshot.Categories;
                graphicalElement._statesAndCategoriesShared = snapshot.States != null || snapshot.Categories != null;
                return;
            }
            if (!string.IsNullOrEmpty(elementSave.BaseType))
            {
                var baseElementSave = Gum.Managers.ObjectFinder.Self.GetBaseElement(elementSave);
                if (baseElementSave != null)
                {
                    AddStatesAndCategoriesFromElementChain(graphicalElement, baseElementSave);
                }
            }

            // We need to set categories and states before calling SetGraphicalUiElement so that the states can be used
            foreach (var category in elementSave.Categories)
            {
                graphicalElement.AddCategory(category);
            }

            graphicalElement.AddStates(elementSave.States);
        }

        // The states and categories an element chain gives a visual, shared by every visual built from that
        // element. It records the categories and states (and their names) it was built from, walking the
        // element and then each base, and is built again when a later build finds any of them changed.
        sealed class StatesAndCategoriesSnapshot
        {
            static readonly ConditionalWeakTable<ElementSave, StatesAndCategoriesSnapshot> Cache = new();

            readonly object[] _sources;
            readonly string[] _sourceNames;
            public readonly Dictionary<string, StateSave>? States;
            public readonly Dictionary<string, StateSaveCategory>? Categories;

            public static StatesAndCategoriesSnapshot GetFor(ElementSave elementSave)
            {
                if (Cache.TryGetValue(elementSave, out StatesAndCategoriesSnapshot? cached) && cached.Matches(elementSave))
                {
                    return cached;
                }
                var snapshot = new StatesAndCategoriesSnapshot(elementSave);
                // Atomic, so two threads building the same element both succeed; the last one's set is kept.
                Cache.AddOrUpdate(elementSave, snapshot);
                return snapshot;
            }

            static ElementSave? BaseOf(ElementSave elementSave) =>
                string.IsNullOrEmpty(elementSave.BaseType) ? null : ObjectFinder.Self.GetBaseElement(elementSave);

            StatesAndCategoriesSnapshot(ElementSave elementSave)
            {
                var chain = new List<ElementSave>();
                var sources = new List<object>();
                var names = new List<string>();
                for (ElementSave? current = elementSave; current != null; current = BaseOf(current))
                {
                    chain.Add(current);
                    foreach (StateSaveCategory category in current.Categories)
                    {
                        sources.Add(category);
                        names.Add(category.Name);
                    }
                    foreach (StateSave state in current.States)
                    {
                        sources.Add(state);
                        names.Add(state.Name);
                    }
                }
                _sources = sources.ToArray();
                _sourceNames = names.ToArray();

                // Base first, so a derived element's state or category replaces a same-named one from its base.
                for (int i = chain.Count - 1; i >= 0; i--)
                {
                    foreach (StateSaveCategory category in chain[i].Categories)
                    {
#if FULL_DIAGNOSTICS
                        if (string.IsNullOrEmpty(category.Name))
                        {
                            throw new ArgumentException("The category must have its Name set before being added to this");
                        }
#endif
                        (Categories ??= new Dictionary<string, StateSaveCategory>())[category.Name] = category;
                    }
                    foreach (StateSave state in chain[i].States)
                    {
#if FULL_DIAGNOSTICS
                        if (state.Name == null)
                        {
                            throw new ArgumentException("One of the states being added has a null name - be sure to set the name of all states");
                        }
#endif
                        (States ??= new Dictionary<string, StateSave>())[state.Name] = state;
                    }
                }
            }

            bool Matches(ElementSave elementSave)
            {
                int index = 0;
                for (ElementSave? current = elementSave; current != null; current = BaseOf(current))
                {
                    List<StateSaveCategory> categories = current.Categories;
                    for (int i = 0; i < categories.Count; i++)
                    {
                        if (!IsSource(index++, categories[i], categories[i].Name)) return false;
                    }
                    List<StateSave> states = current.States;
                    for (int i = 0; i < states.Count; i++)
                    {
                        if (!IsSource(index++, states[i], states[i].Name)) return false;
                    }
                }
                return index == _sources.Length;
            }

            // Names compare by reference: a renamed category or state gets a new string, so it rebuilds.
            bool IsSource(int index, object source, string name) =>
                index < _sources.Length && ReferenceEquals(_sources[index], source) &&
                ReferenceEquals(_sourceNames[index], name);
        }

        /// <summary>
        /// Backend-supplied fallback that produces the inner <see cref="IRenderable"/> for a
        /// <see cref="GraphicalUiElement"/> when the primary registration path
        /// (<see cref="RegisterGueInstantiation{T}"/>) did not already supply one. Runtime
        /// backends typically wire this to <c>Gum.Wireframe.FallbackRenderableFactory</c>
        /// (or a thin wrapper around it); the Gum tool wires its own plugin-aware
        /// implementation for editor wireframe preview.
        /// </summary>
        /// <remarks>
        /// <para>
        /// This is the <b>secondary</b> path. It only fires from
        /// <see cref="CreateGraphicalComponent(GraphicalUiElement, ElementSave, ISystemManagers)"/>
        /// when a wrapper's <c>RenderableComponent</c> is still null after construction —
        /// rare for registered base types whose wrappers self-install their renderable.
        /// </para>
        /// <para>
        /// New base types should be added via <see cref="RegisterGueInstantiation{T}"/>, not
        /// by extending this delegate's backing factory. See <c>FallbackRenderableFactory</c>'s
        /// remarks and <see href="https://github.com/vchelaru/Gum/issues/2915">issue #2915</see>
        /// for why the two paths exist and the plan to collapse them.
        /// </para>
        /// </remarks>
        public static Func<string, ISystemManagers, IRenderable?>? CustomCreateGraphicalComponentFunc { get; set; }

        public static void CreateGraphicalComponent(this GraphicalUiElement graphicalElement, ElementSave elementSave, ISystemManagers systemManagers)
        {
            if (CustomCreateGraphicalComponentFunc == null)
            {
                throw new InvalidOperationException("The CustomCreateGraphicalComponentFunc must be set before calling CreateGraphicalComponent");
            }

            var containedObject = CustomCreateGraphicalComponentFunc(elementSave.Name, systemManagers);

            // experimental: The point of this is to give Screens a GrahpicalUiElement so that everyone can use .children
            if(containedObject == null && elementSave is ScreenSave)
            {
                containedObject = new InvisibleRenderable();
                graphicalElement.WidthUnits = DimensionUnitType.RelativeToParent;
                graphicalElement.HeightUnits = DimensionUnitType.RelativeToParent;
                graphicalElement.Width = 0;
                graphicalElement.Height = 0;
                graphicalElement.Visible = true;
            }

            // An element whose file is missing has no base type to build from. When missing files are
            // consumed silently it becomes an empty container, as a missing texture draws nothing (#7963).
            if (containedObject == null && elementSave.IsSourceFileMissing &&
                GraphicalUiElement.MissingFileBehavior == MissingFileBehavior.ConsumeSilently)
            {
                containedObject = new InvisibleRenderable();
            }

            if (containedObject != null)
            {
                graphicalElement.SetContainedObject(containedObject);
            }
            else if (containedObject == null && !string.IsNullOrEmpty(elementSave.BaseType))
            {
                var baseElement = ObjectFinder.Self.GetBaseElement(elementSave);

                if (baseElement != null)
                {
                    CreateGraphicalComponent(graphicalElement, baseElement, systemManagers);
                }
            }
        }

        public static void AddExposedVariablesRecursively(this GraphicalUiElement graphicalElement, ElementSave elementSave)
        {
            if (!string.IsNullOrEmpty(elementSave.BaseType))
            {
                var baseElementSave = Gum.Managers.ObjectFinder.Self.GetBaseElement(elementSave);
                if (baseElementSave != null)
                {
                    graphicalElement.AddExposedVariablesRecursively(baseElementSave);
                }
            }


            if (elementSave != null)
            {
                foreach (var variable in elementSave.DefaultState!.Variables)
                {
                    // Entries that conflict over the value may each expose the variable under a name of their own.
                    foreach (var entry in variable.ConflictingEntries)
                    {
                        if (!string.IsNullOrEmpty(entry.ExposedAsName))
                        {
                            graphicalElement.AddExposedVariable(entry.ExposedAsName!, variable.Name);
                        }
                    }
                    if (!string.IsNullOrEmpty(variable.ExposedAsName))
                    {
                        graphicalElement.AddExposedVariable(variable.ExposedAsName!, variable.Name);
                    }
                }
            }

        }

        public static void SetVariablesRecursively(this GraphicalUiElement graphicalElement, ElementSave elementSave, Gum.DataTypes.Variables.StateSave stateSave)
        {
            SetVariablesRecursively(graphicalElement, elementSave, stateSave, isInitialState: false);
        }

        // isInitialState: the element was just constructed and is getting its default state for the first time
        // (SetInitialState), so a standard element's default state can be cut to the variables whose value
        // differs from what the constructor produced (StandardDefaultDelta).
        internal static void SetVariablesRecursively(GraphicalUiElement graphicalElement, ElementSave elementSave, Gum.DataTypes.Variables.StateSave stateSave, bool isInitialState)
        {
#if FULL_DIAGNOSTICS
            if (stateSave == null)
            {
                throw new ArgumentNullException(nameof(stateSave), "State cannot be null");
            }
            if(graphicalElement == null)
            {
                throw new ArgumentNullException(nameof(graphicalElement));
            }
#endif
#if !FRB
            Gum.DataTypes.Variables.StateSave stateToApply = stateSave;
            if (isInitialState && elementSave is StandardElementSave standardElement)
            {
                if (StandardDefaultDelta.IsProbing)
                {
                    // Building a probe: it must hold exactly what the constructor produced.
                    return;
                }
                stateToApply = StandardDefaultDelta.TryGetDelta(standardElement, stateSave, graphicalElement) ?? stateSave;
            }
#endif
            // This applies the element's references itself, in the order they are written, so the
            // variables it sets on the element do not also trigger live re-evaluation. Variables it
            // sets on its children do (see BeginReferenceLoad).
            graphicalElement.ForgetPickedReferenceStates();
            graphicalElement.BeginReferenceLoad();
            try
            {
                if (!string.IsNullOrEmpty(elementSave.BaseType))
                {
                    var baseElementSave = Gum.Managers.ObjectFinder.Self.GetBaseElement(elementSave);
                    if (baseElementSave != null)
                    {
                        SetVariablesRecursively(graphicalElement, baseElementSave, baseElementSave.DefaultState!, isInitialState);
                    }
                }

#if !FRB
                graphicalElement.ApplyState(stateToApply);
#else
                graphicalElement.ApplyState(stateSave);
#endif

                ApplyVariableReferences(graphicalElement, stateSave);

                // The line above reads every row's inputs from authored values, so a row that reads
                // another row's result sees it stale. Chains are evaluated again in dependency order, as
                // are rows a base component owns, which were evaluated before this element's values applied.
                if (stateSave == elementSave.DefaultState && elementSave is not StandardElementSave)
                {
                    VariableReferenceGraph graph = VariableReferenceGraph.GetFor(elementSave);
                    if (graph.HasChains || graph.HasInheritedRows)
                    {
                        graph.ApplyAll(elementSave, graphicalElement);
                    }
                }
            }
            finally
            {
                graphicalElement.EndReferenceLoad();
            }
        }

        public static bool ValueEquality(object? val1, object? val2)
        {
            if (val1 is string string1 && val2 is string string2)
            {
                return string1 == string2;
            }
            else
            {
                return val1?.Equals(val2) == true;
            }
        }

        // void VariableSet(ElementSave parentElement, InstanceSave instance, string changedMember, object oldValue,
        //     bool isFullCommit)
        public static Action<ElementSave, InstanceSave?, string, object?, bool>? VariableChangedThroughReference;

        /// <summary>
        /// Applies variable references on all elements in the project in dependency order.
        /// Elements that are referenced by others are applied first, so that downstream
        /// references pick up the latest values. Call this after modifying style variables
        /// to propagate changes across the entire project.
        /// </summary>
        public static void ApplyAllVariableReferences(this GumProjectSave project)
        {
            List<ElementSave> allElements = new List<ElementSave>();
            allElements.AddRange(project.StandardElements);
            allElements.AddRange(project.Components);
            allElements.AddRange(project.Screens);

            // An element that reads another is applied after it. Elements in a cycle keep project order.
            ApplyVariableReferencesInOrder(ReferenceDependencies.OrderByDependency(allElements));
        }

        /// <summary>
        /// Applies the rows of every state of each element, in the given order: the order
        /// <see cref="ReferenceDependencies.OrderByDependency"/> returns, or a subsequence of it.
        /// </summary>
        internal static void ApplyVariableReferencesInOrder(IEnumerable<ElementSave> sorted)
        {
            lock (ReportedWithoutOwner)
            {
                ReportedWithoutOwner.Clear();
            }

            // The rows do not change during the pass, so loops through other elements are looked up once.
            VariableReferenceGraph.BeginBatch();
            try
            {
                foreach (var element in sorted)
                {
                    foreach (var state in element.AllStates)
                    {
                        bool hasVariableReferences = false;
                        foreach (var variableList in state.VariableLists)
                        {
                            if (variableList.GetRootName() == "VariableReferences" && variableList.ValueAsIList.Count > 0)
                            {
                                hasVariableReferences = true;
                                break;
                            }
                        }

                        if (hasVariableReferences)
                        {
                            element.ApplyVariableReferences(state);
                        }
                    }
                }
            }
            finally
            {
                VariableReferenceGraph.EndBatch();
            }
        }

        /// <summary>
        /// Returns the list of states in this element (default + every categorized state)
        /// that have one or more <c>VariableReferences</c> rows whose left-hand-side scalars
        /// are not materialized into the state's <see cref="StateSave.Variables"/>. This
        /// indicates the state was authored by something other than the Gum tool's normal
        /// reference-edit path (AI agent, hand edit, programmatic creation, partial delete)
        /// and that running <c>ApplyVariableReferences</c> on each returned state
        /// would restore consistency. Commented-out (<c>//</c>) and unparseable lines are
        /// skipped; they are not treated as missing materializations.
        /// </summary>
        public static List<StateSave> GetStatesWithUnpropagatedReferences(this ElementSave element)
        {
            var result = new List<StateSave>();

            foreach (var state in element.AllStates)
            {
                if (StateHasUnpropagatedReferences(state))
                {
                    result.Add(state);
                }
            }

            return result;
        }

        private static bool StateHasUnpropagatedReferences(StateSave state)
        {
            foreach (var variableList in state.VariableLists)
            {
                if (variableList.GetRootName() != "VariableReferences" || variableList.ValueAsIList.Count == 0)
                {
                    continue;
                }

                var sourceObject = variableList.SourceObject;
                ElementSave? channelOwner = ResolveChannelOwner(state, sourceObject);

                foreach (string referenceString in variableList.ValueAsIList)
                {
                    if (string.IsNullOrWhiteSpace(referenceString) || referenceString.StartsWith("//"))
                    {
                        continue;
                    }

                    foreach (string expandedReferenceString in ExpandCompositeReferenceLine(referenceString, channelOwner, variableList.ValueAsIList))
                    {
                        var split = expandedReferenceString
                            .Split(equalsArray, 2, StringSplitOptions.RemoveEmptyEntries);
                        if (split.Length != 2)
                        {
                            continue;
                        }

                        var left = split[0].Trim();
                        var effectiveLeft = string.IsNullOrEmpty(sourceObject)
                            ? left
                            : $"{sourceObject}.{left}";

                        var hasMaterialized = state.Variables
                            .Any(v => v.Name == effectiveLeft);
                        if (!hasMaterialized)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Resolves the <see cref="ElementSave"/> whose declared root variables determine whether a
        /// composite reference's channels (e.g. Red/Green/Blue for <c>Color</c>) are real for the
        /// object a <c>VariableReferences</c> row applies to - the row's own state's element when
        /// unqualified, or the qualified instance's type when <paramref name="sourceObject"/> is set.
        /// Public for the same reason as <see cref="ExpandCompositeReferenceLine"/>.
        /// </summary>
        public static ElementSave? ResolveChannelOwner(StateSave state, string? sourceObject)
        {
            ElementSave? element = state.ParentContainer;
            if (string.IsNullOrEmpty(sourceObject) || element == null)
            {
                return element;
            }

            InstanceSave? instance = element.GetInstance(sourceObject);
            return instance != null ? ObjectFinder.Self.GetElementSave(instance) : null;
        }

        /// <summary>
        /// Returns the set of qualified item names (e.g. <c>"TextInstance.FontSize"</c>
        /// or <c>"TextInstance.VariableReferences"</c>) owned by reachable categorized
        /// states on <paramref name="instance"/> in <paramref name="state"/>. "Owned"
        /// covers three shapes:
        ///   (a) Local <c>VariableReferences</c> rows on this state that target the instance
        ///       (their LHSes are scalar names owned by those refs).
        ///   (b) <c>VariableReferences</c> rows on the matched categorized state of the
        ///       instance's BaseType — both the LHSes (scalar names) AND a marker for
        ///       the list itself (<c>"&lt;instance&gt;.VariableReferences"</c>) so paste
        ///       can drop a base-snapshotted ref row that would shadow the categorized walk.
        ///   (c) Direct scalar variables on that matched categorized state — their names
        ///       are owned even without a reference, because the state's direct set would
        ///       otherwise be shadowed by a base-level scalar of the same name.
        /// The instance type's BaseType chain is walked via <c>GetStateSelectedBy</c>.
        /// Used by copy/paste to filter base-element captures so the new instance picks
        /// up the active categorized state instead of inheriting the source's base-level
        /// orphans/overrides.
        /// </summary>
        public static HashSet<string> GetItemNamesOwnedByReachableCategorizedStates(this StateSave state, InstanceSave instance)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            if (state == null || instance == null) return result;

            ElementSave? element = state.ParentContainer;
            if (element == null) return result;

            // (a) Local refs on this state targeting the instance.
            foreach (var variableList in state.VariableLists)
            {
                if (variableList.GetRootName() != "VariableReferences") continue;
                if (variableList.SourceObject != instance.Name) continue;
                AddReferenceLhses(variableList, instance.Name, result);
            }

            // (b) and (c): walk matched categorized states reached via state-variable assignments.
            ElementSave? instanceType = ObjectFinder.Self.GetElementSave(instance);
            if (instanceType == null) return result;

            for (int i = 0; i < state.Variables.Count; i++)
            {
                var variable = state.Variables[i];
                if (!variable.SetsValue || variable.SourceObject != instance.Name) continue;
                StateSave? matchedState = instanceType.GetStateSelectedBy(variable.GetRootName(), variable.Value as string);
                if (matchedState == null) continue;

                // (b) refs on the matched state — LHSes + a marker for the row itself.
                foreach (var variableList in matchedState.VariableLists)
                {
                    if (variableList.GetRootName() != "VariableReferences") continue;
                    if (variableList.ValueAsIList.Count > 0)
                    {
                        // Marker: the matched state has a refs row, so a base-snapshotted
                        // VariableReferences row would shadow it. Drop the base row at paste.
                        result.Add($"{instance.Name}.VariableReferences");
                    }
                    AddReferenceLhses(variableList, instance.Name, result);
                }

                // (c) direct scalars on the matched state.
                for (int vi = 0; vi < matchedState.Variables.Count; vi++)
                {
                    var stateVar = matchedState.Variables[vi];
                    if (!stateVar.SetsValue) continue;
                    result.Add($"{instance.Name}.{stateVar.GetRootName()}");
                }
            }

            return result;
        }

        private static void AddReferenceLhses(VariableListSave variableList, string instanceName, HashSet<string> result)
        {
            foreach (var entry in variableList.ValueAsIList)
            {
                if (entry is not string referenceString) continue;
                if (string.IsNullOrWhiteSpace(referenceString) || referenceString.StartsWith("//")) continue;
                string[] split = referenceString.Split(equalsArray, 2, StringSplitOptions.RemoveEmptyEntries);
                if (split.Length != 2) continue;
                string left = split[0].Trim();
                if (string.IsNullOrEmpty(left)) continue;
                result.Add($"{instanceName}.{left}");
            }
        }

        // liveRoot: the live, already-laid-out GraphicalUiElement representing element, when one is
        // currently rendered (e.g. the tool's wireframe for the element being edited). Lets right-side
        // references resolve runtime-computed identifiers such as AbsoluteWidth; null (the default)
        // leaves those identifiers unresolved, same as before this parameter existed.
        // isFullCommit: reported to VariableChangedThroughReference so the tool can tell a committed
        // edit from an intermediate one produced while the user is still dragging.
        // notifyChanges: false skips VariableChangedThroughReference, for callers that apply
        // references only to read the result and restore the state afterwards (#5736).
        // onlyRows: when given, only the rows with the same owner and text are applied (still in dependency order); the tool uses it
        // to re-read just the rows a restored undo snapshot affects.
        public static void ApplyVariableReferences(this ElementSave element, StateSave stateSave, GraphicalUiElement? liveRoot = null,
            bool isFullCommit = true, bool notifyChanges = true, ICollection<ReferenceRow>? onlyRows = null)
        {
            // Rows run in dependency order, so a row that reads another row's result sees it whatever
            // order they are written in. Rows in a cycle run last, in written order.
            VariableReferenceGraph graph = VariableReferenceGraph.GetForState(element, stateSave);
#if FULL_DIAGNOSTICS
            ReportCyclicRows(element, stateSave, graph);
#endif
            foreach (ReferenceRow row in graph.LoadOrderRows)
            {
                // Matched by text because a graph built per state creates its own row objects.
                if (onlyRows != null && !onlyRows.Any(item => item.Line == row.Line && item.SourceObject == row.SourceObject))
                {
                    continue;
                }
                // this applies the variable and returns info about the application:
                var result = ApplyVariableReferencesOnSpecificOwner(row.Instance, row.Line, stateSave, liveRoot);
                // In the gum tool, we need to check if the applicatoin actually changed the value
                // If so, we notify plugins that the variable was changed in case any additional changes
                // need to happen
                if (!string.IsNullOrEmpty(result.VariableName))
                {
                    // IsNullOrEmpty above rules out null.
                    var unqualified = result.VariableName!;
                    if (unqualified.Contains(".") == true)
                    {
                        unqualified = unqualified.Substring(unqualified.IndexOf(".") + 1);
                    }
                    if (notifyChanges && !ValueEquality(result.OldValue, result.NewValue))
                    {
                        VariableChangedThroughReference?.Invoke(
                            element, null, unqualified, result.OldValue, isFullCommit);
                    }
                }
            }
        }

        /// <summary>
        /// Loops through all variable references in the argument graphicalUiElement, evaluates them, then applies the evlauated value to the
        /// owner of each variable reference.
        /// </summary>
        /// <param name="graphicalElement">The top level owner for which to apply variables.</param>
        /// <param name="stateSave">The current state, such as the argument graphicalElement's default state</param>
        public static void ApplyVariableReferences(this GraphicalUiElement graphicalElement, StateSave stateSave)
        {
            HashSet<string>? cyclicRows = GetCyclicRowKeys(stateSave);
            foreach (var variableList in stateSave.VariableLists)
            {
                if (variableList.GetRootName() == "VariableReferences" && variableList.ValueAsIList.Count > 0)
                {
                    if (variableList.SourceObject == null)
                    {
                        ElementSave? channelOwner = stateSave.ParentContainer;
                        foreach (string referenceString in variableList.ValueAsIList)
                        {
                            foreach (string expandedReferenceString in ExpandCompositeReferenceLine(referenceString, channelOwner, variableList.ValueAsIList))
                            {
                                if (cyclicRows?.Contains(CyclicRowKey(null, expandedReferenceString)) == true
                                    || IsReplacedByPickedStateLine(graphicalElement, null, expandedReferenceString, stateSave))
                                {
                                    continue;
                                }
                                ApplyVariableReferencesOnSpecificOwner(graphicalElement, expandedReferenceString, stateSave, graphicalElement);
                            }
                        }
                    }
                    else
                    {
                        GraphicalUiElement? instance = null;

                        if (graphicalElement.Tag is InstanceSave asInstanceSave && asInstanceSave.Name == variableList.SourceObject)
                        {
                            instance = graphicalElement;
                        }
                        else
                        {
                            // Give preferential treatment to the children of graphicalElement. If none are found, then go to the managers
                            //
                            instance = graphicalElement.GetGraphicalUiElementByName(variableList.SourceObject);
                        }

                        if (instance != null)
                        {
                            ElementSave? channelOwner = instance.Tag is InstanceSave instanceSave
                                ? ObjectFinder.Self.GetElementSave(instanceSave)
                                : null;
                            foreach (string referenceString in variableList.ValueAsIList)
                            {
                                foreach (string expandedReferenceString in ExpandCompositeReferenceLine(referenceString, channelOwner, variableList.ValueAsIList))
                                {
                                    if (cyclicRows?.Contains(CyclicRowKey(variableList.SourceObject, expandedReferenceString)) == true
                                        || IsReplacedByPickedStateLine(graphicalElement, variableList.SourceObject, expandedReferenceString, stateSave))
                                    {
                                        continue;
                                    }
                                    ApplyVariableReferencesOnSpecificOwner(instance, expandedReferenceString, stateSave, graphicalElement);
                                }
                            }
                        }
                    }
                }
            }
        }

        // Whether an applied category state has its own line for the variable this default-state line writes (a hot reload
        // applies the default state's lines again while the state stays applied).
        private static bool IsReplacedByPickedStateLine(GraphicalUiElement graphicalElement, string? instanceName, string line, StateSave stateSave)
        {
            if (!graphicalElement.HasPickedReferenceStates || stateSave != stateSave.ParentContainer?.DefaultState)
            {
                return false;
            }
            int equalsIndex = line.IndexOf('=');
            return equalsIndex > 0 && graphicalElement.IsWrittenByPickedState(instanceName, line.Substring(0, equalsIndex).Trim());
        }

        // Rows that read each other keep their stored values (#6871); null when the state has no loop.
        private static HashSet<string>? GetCyclicRowKeys(StateSave stateSave)
        {
            ElementSave? element = stateSave.ParentContainer;
            if (element == null)
            {
                return null;
            }
            VariableReferenceGraph graph = VariableReferenceGraph.GetForApply(element, stateSave);
            if (graph.CyclicRows.Count == 0)
            {
                return null;
            }
#if FULL_DIAGNOSTICS
            ReportCyclicRows(element, stateSave, graph);
#endif
            HashSet<string> keys = new HashSet<string>();
            foreach (ReferenceRow row in graph.CyclicRows)
            {
                keys.Add(CyclicRowKey(row.SourceObject, row.Line));
            }
            return keys;
        }

        private static string CyclicRowKey(string? sourceObject, string line) => sourceObject + "|" + line;

#if FULL_DIAGNOSTICS
        // Rows in a loop are skipped (#6871), so a game would otherwise never learn of the loop. The element that declares
        // a loop reports each of its loops once, however often its references are applied and however many elements are
        // built on it, so a reload of the project (new elements) reports again.
        private static readonly ConditionalWeakTable<ElementSave, HashSet<string>> ReportedCycles = new ConditionalWeakTable<ElementSave, HashSet<string>>();

        private static void ReportCyclicRows(ElementSave element, StateSave state, VariableReferenceGraph graph)
        {
            IReadOnlyList<ReferenceRow> cyclic = graph.CyclicRows;
            if (cyclic.Count == 0)
            {
                return;
            }

            // A loop made only of one base element's rows belongs to that base, which may never be built itself;
            // a loop that mixes rows of several elements exists only for the element being applied.
            int[] group = new int[cyclic.Count];
            for (int i = 0; i < group.Length; i++)
            {
                group[i] = i;
            }
            for (int reader = 0; reader < group.Length; reader++)
            {
                foreach (string read in cyclic[reader].ReadNames)
                {
                    for (int writer = 0; writer < group.Length; writer++)
                    {
                        if (cyclic[writer].Writes(read))
                        {
                            int readerRoot = FindGroup(group, reader);
                            int writerRoot = FindGroup(group, writer);
                            group[Math.Max(readerRoot, writerRoot)] = Math.Min(readerRoot, writerRoot);
                        }
                    }
                }
            }

            for (int first = 0; first < group.Length; first++)
            {
                if (FindGroup(group, first) != first)
                {
                    continue;
                }
                ElementSave owner = cyclic[first].DeclaredIn ?? element;
                List<string> rows = new List<string>();
                for (int i = first; i < group.Length; i++)
                {
                    if (FindGroup(group, i) == first)
                    {
                        ReferenceRow row = cyclic[i];
                        rows.Add(string.IsNullOrEmpty(row.SourceObject) ? row.Line : row.SourceObject + "." + row.Line);
                        if ((row.DeclaredIn ?? element) != owner)
                        {
                            owner = element;
                        }
                    }
                }

                // Each loop is reported once, by its state and rows, so another state's loop or a second loop in the
                // same state is still reported.
                string[] sortedRows = rows.ToArray();
                Array.Sort(sortedRows, StringComparer.Ordinal);
                string loopKey = state.Name + "\n" + string.Join("\n", sortedRows);
                lock (ReportedCycles)
                {
                    HashSet<string> reported = ReportedCycles.GetOrCreateValue(owner);
                    if (!reported.Add(loopKey))
                    {
                        continue;
                    }
                }

                ReportDiagnostic($"Circular variable reference in {owner.Name} ({state.Name}): {string.Join("; ", rows)}. " +
                    "These rows are not evaluated and keep their stored values; remove one of them to break the loop.");
            }
        }

        private static int FindGroup(int[] group, int index)
        {
            while (group[index] != index)
            {
                index = group[index];
            }
            return index;
        }
#endif

        static char[] equalsArray = new char[] { '=' };

        /// <summary>
        /// A composite reference property (e.g. <c>Color</c>) backed by several sibling "channel"
        /// variables (e.g. Red/Green/Blue) that must stay in sync when the composite is referenced
        /// as a whole (<c>Color = Other.Color</c>). Mirrors the tool-side
        /// <c>CompositeMemberDescriptor</c> used for the Variables-tab swatch, minus the WPF-only
        /// compose/decompose/display concerns - this half only needs to expand a reference line
        /// into one line per channel at apply time.
        /// </summary>
        private readonly struct CompositeReferenceDescriptor
        {
            public string CompositeToken { get; }
            public string[] ChannelRootNames { get; }

            public CompositeReferenceDescriptor(string compositeToken, string[] channelRootNames)
            {
                CompositeToken = compositeToken;
                ChannelRootNames = channelRootNames;
            }

            /// <summary>
            /// If <paramref name="compositeName"/> contains this descriptor's token surrounded by
            /// some prefix/suffix (e.g. <c>StrokeColor</c>, <c>Color2</c>), outputs the matching
            /// channel variable names (e.g. <c>StrokeColor</c> -&gt; StrokeRed/StrokeGreen/StrokeBlue).
            /// </summary>
            public bool TryGetChannelNames(string compositeName, out IReadOnlyList<string> channelNames)
            {
                int index = compositeName.IndexOf(CompositeToken, StringComparison.Ordinal);
                if (index < 0)
                {
                    channelNames = Array.Empty<string>();
                    return false;
                }

                string prefix = compositeName.Substring(0, index);
                string suffix = compositeName.Substring(index + CompositeToken.Length);

                channelNames = ChannelRootNames.Select(token => prefix + token + suffix).ToArray();
                return true;
            }
        }

        private static readonly CompositeReferenceDescriptor[] CompositeReferenceDescriptors = new[]
        {
            new CompositeReferenceDescriptor("Color", new[] { "Red", "Green", "Blue" }),
            new CompositeReferenceDescriptor("CornerRadius", new[]
            {
                "CornerRadius", "CustomRadiusTopLeft", "CustomRadiusTopRight",
                "CustomRadiusBottomLeft", "CustomRadiusBottomRight"
            }),
            new CompositeReferenceDescriptor("BorderScale", new[]
            {
                "BorderScale", "CustomBorderScaleLeft", "CustomBorderScaleTop",
                "CustomBorderScaleRight", "CustomBorderScaleBottom"
            }),
            new CompositeReferenceDescriptor("CustomFrameTextureCoordinateWidth", new[]
            {
                "CustomFrameTextureCoordinateWidth", "CustomFrameTextureCoordinateLeft", "CustomFrameTextureCoordinateTop",
                "CustomFrameTextureCoordinateRight", "CustomFrameTextureCoordinateBottom"
            }),
        };

        /// <summary>
        /// Returns the channel root names for a known composite token (e.g. <c>"Color"</c> -&gt;
        /// Red/Green/Blue), or null if the token isn't registered. Exposed so other
        /// composite-aware consumers - e.g. the tool's <c>CompositeMemberRegistry</c>, which adds
        /// WPF display/compose concerns on top - can source the channel list from one place
        /// instead of duplicating it.
        /// </summary>
        public static string[]? GetCompositeChannelRootNames(string compositeToken)
        {
            foreach (CompositeReferenceDescriptor descriptor in CompositeReferenceDescriptors)
            {
                if (descriptor.CompositeToken == compositeToken)
                {
                    return descriptor.ChannelRootNames;
                }
            }

            return null;
        }

        /// <summary>
        /// The channels a color name stands for (<c>StrokeColor</c> -&gt; StrokeRed/StrokeGreen/StrokeBlue) and its
        /// alpha (StrokeAlpha), whether or not anything declares them. False when the name has no "Color" in it.
        /// </summary>
        internal static bool TryGetColorChannelNames(string colorName, out IReadOnlyList<string> channelNames, out string alphaName)
        {
            CompositeReferenceDescriptor color = CompositeReferenceDescriptors[0];
            alphaName = "";
            if (!color.TryGetChannelNames(colorName, out channelNames))
            {
                return false;
            }
            int index = colorName.IndexOf(color.CompositeToken, StringComparison.Ordinal);
            alphaName = colorName.Substring(0, index) + "Alpha" + colorName.Substring(index + color.CompositeToken.Length);
            return true;
        }

        /// <summary>
        /// True only if <paramref name="channelOwner"/> declares a root variable for every channel -
        /// i.e. the composite name really is backed by real channels on this element, not just a
        /// coincidental name match (e.g. a literal "BackgroundColor" scalar with no
        /// BackgroundRed/Green/Blue).
        /// </summary>
        private static bool OwnerHasAllCompositeChannels(IReadOnlyList<string> channelNames, ElementSave? channelOwner)
        {
            if (channelOwner == null)
            {
                return false;
            }

            foreach (string channelName in channelNames)
            {
                if (ObjectFinder.Self.GetRootVariable(channelName, channelOwner) == null)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Expands a single reference line into one line per channel when its left side is a
        /// composite property whose right side ends in another composite name of the *same*
        /// underlying token (e.g. <c>Color = Other.Color</c>, or a cross-named
        /// <c>DropshadowColor = Other.FillColor</c>). Left and right channel names are paired
        /// positionally (channel order is fixed per descriptor - e.g. Red/Green/Blue), so the two
        /// sides don't need identical composite names, only the same composite token (both
        /// "Color", not one "Color" and one "CornerRadius"). Returns the line unchanged (as a
        /// single-item sequence) when it isn't a composite reference. This is what lets the
        /// collapsed form stay on disk while every apply/evaluate/validate path downstream only
        /// ever sees plain single-channel lines. Public so other GumCommon-tier consumers of raw
        /// <c>VariableReferences</c> line text (e.g. <c>HeadlessErrorChecker</c>'s reference-conflict
        /// check) can expand consistently with how references are actually applied, instead of
        /// duplicating the channel table.
        /// </summary>
        public static IEnumerable<string> ExpandCompositeReferenceLine(string referenceString, ElementSave? channelOwner)
        {
            if (string.IsNullOrEmpty(referenceString) || referenceString.StartsWith("//"))
            {
                yield return referenceString;
                yield break;
            }

            string[] split = referenceString
                .Split(equalsArray, 2, StringSplitOptions.RemoveEmptyEntries)
                .Select(item => item.Trim())
                .ToArray();

            if (split.Length == 2)
            {
                string left = split[0];
                string right = split[1];

                if (DesignTokenReferences.IsSingleToken(right) && TryExpandTokenCompositeLine(left, right, channelOwner, out List<string>? tokenLines))
                {
                    foreach (string tokenLine in tokenLines!)
                    {
                        yield return tokenLine;
                    }
                    yield break;
                }

                int lastDot = right.LastIndexOf('.');

                if (lastDot >= 0)
                {
                    string rightMemberName = right.Substring(lastDot + 1);
                    string withoutVariable = right.Substring(0, lastDot);

                    foreach (CompositeReferenceDescriptor descriptor in CompositeReferenceDescriptors)
                    {
                        if (descriptor.TryGetChannelNames(left, out IReadOnlyList<string> leftChannelNames) &&
                            descriptor.TryGetChannelNames(rightMemberName, out IReadOnlyList<string> rightChannelNames) &&
                            OwnerHasAllCompositeChannels(leftChannelNames, channelOwner))
                        {
                            for (int i = 0; i < leftChannelNames.Count; i++)
                            {
                                yield return $"{leftChannelNames[i]} = {withoutVariable}.{rightChannelNames[i]}";
                            }
                            yield break;
                        }
                    }
                }
            }

            yield return referenceString;
        }

        /// <summary>
        /// <see cref="ExpandCompositeReferenceLine(string, ElementSave?)"/> for one row of a <c>VariableReferences</c> list,
        /// minus each channel line whose variable another row of <paramref name="listRows"/> names directly: the more
        /// specific row wins whatever the order (<c>Alpha = 5</c> beats the Alpha that <c>Color = {Brand:color.half}</c>
        /// sets). Every reader of the list (apply, graph, checker, Variables tab) expands through this, so they agree.
        /// </summary>
        public static IEnumerable<string> ExpandCompositeReferenceLine(string referenceString, ElementSave? channelOwner, System.Collections.IEnumerable? listRows)
        {
            List<string> expanded = ExpandCompositeReferenceLine(referenceString, channelOwner).ToList();
            if (listRows == null || (expanded.Count == 1 && expanded[0] == referenceString))
            {
                return expanded;
            }
            HashSet<string> direct = GetDirectlySetNames(listRows, channelOwner);
            return direct.Count == 0 ? expanded : expanded.Where(line => !direct.Contains(GetLeftSide(line))).ToList();
        }

        /// <summary>
        /// The variables rows of <paramref name="listRows"/> name directly, not through a composite (<c>Alpha</c> in
        /// <c>Alpha = 5</c>, never the channels of <c>Color = Other.Color</c>).
        /// </summary>
        public static HashSet<string> GetDirectlySetNames(System.Collections.IEnumerable listRows, ElementSave? channelOwner)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (object? item in listRows)
            {
                if (item is not string row || row.TrimStart().StartsWith("//") || row.IndexOf('=') < 0)
                {
                    continue;
                }
                List<string> expanded = ExpandCompositeReferenceLine(row, channelOwner).ToList();
                if (expanded.Count == 1 && expanded[0] == row)
                {
                    names.Add(GetLeftSide(row));
                }
            }
            return names;
        }

        private static string GetLeftSide(string line)
        {
            int equals = line.IndexOf('=');
            return equals < 0 ? string.Empty : line.Substring(0, equals).Trim();
        }

        private static readonly string[] TypographyChannelNames = { "Font", "FontSize", "IsBold", "LetterSpacing", "LineHeightMultiplier" };
        private static readonly string[] TypographyTokenMembers = { "FontFamily", "FontSize", "IsBold", "LetterSpacing", "LineHeight" };

        // A whole design token on a composite left side: a color token sets the Red, Green, Blue and Alpha channels
        // (Color, DropshadowColor, Color1), a typography token the text variables. Each channel line reads one member of
        // the token ({Brand:color.primary}.Red), which the resolver turns into that member's value.
        private static bool TryExpandTokenCompositeLine(string left, string token, ElementSave? channelOwner, out List<string>? lines)
        {
            lines = null;
            if (left == "Typography")
            {
                lines = new List<string>();
                for (int i = 0; i < TypographyChannelNames.Length; i++)
                {
                    if (channelOwner == null || ObjectFinder.Self.GetRootVariable(TypographyChannelNames[i], channelOwner) != null)
                    {
                        lines.Add($"{TypographyChannelNames[i]} = {token}.{TypographyTokenMembers[i]}");
                    }
                }
                // With none of the text variables the row stays whole, so it is reported instead of doing nothing.
                return lines.Count > 0;
            }

            CompositeReferenceDescriptor color = CompositeReferenceDescriptors[0];
            if (color.TryGetChannelNames(left, out IReadOnlyList<string> channelNames) && OwnerHasAllCompositeChannels(channelNames, channelOwner))
            {
                lines = new List<string>();
                for (int i = 0; i < channelNames.Count; i++)
                {
                    lines.Add($"{channelNames[i]} = {token}.{color.ChannelRootNames[i]}");
                }
                // DTCG colors carry alpha, so the Alpha channel beside Red (DropshadowAlpha beside DropshadowRed) is set too.
                int colorIndex = left.IndexOf("Color", StringComparison.Ordinal);
                string alphaName = left.Substring(0, colorIndex) + "Alpha" + left.Substring(colorIndex + "Color".Length);
                if (ObjectFinder.Self.GetRootVariable(alphaName, channelOwner!) != null)
                {
                    lines.Add($"{alphaName} = {token}.Alpha");
                }
                return true;
            }
            return false;
        }

        // A right side a resolved token row left as one literal of the kind DesignTokenFileSet writes: a number, possibly in
        // parentheses, a quoted string, or true/false. Converted to the left side's type; false for anything else, such as
        // a token mixed with an expression, which needs Gum.Expressions.
        private static bool TryReadTokenLiteral(string right, string? leftSideType, out object? value)
        {
            value = null;
            string text = right.Trim();
            string? type = leftSideType?.TrimEnd('?');
            if (text.Length >= 2 && text[0] == '"' && text[text.Length - 1] == '"')
            {
                if (type != "string")
                {
                    return false;
                }
                StringBuilder builder = new StringBuilder();
                for (int i = 1; i < text.Length - 1; i++)
                {
                    char c = text[i];
                    if (c == '\\' && i + 1 < text.Length - 1)
                    {
                        char next = text[++i];
                        switch (next)
                        {
                            case 'n': builder.Append('\n'); break;
                            case 'r': builder.Append('\r'); break;
                            case 't': builder.Append('\t'); break;
                            case 'u' when i + 4 < text.Length - 1:
                                builder.Append((char)int.Parse(text.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                                i += 4;
                                break;
                            default: builder.Append(next); break;
                        }
                    }
                    else
                    {
                        builder.Append(c);
                    }
                }
                value = builder.ToString();
                return true;
            }
            if (text == "true" || text == "false")
            {
                if (type != "bool")
                {
                    return false;
                }
                value = text == "true";
                return true;
            }
            if (text.Length >= 2 && text[0] == '(' && text[text.Length - 1] == ')')
            {
                text = text.Substring(1, text.Length - 2);
            }
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
            {
                return false;
            }
            switch (type)
            {
                case "float":
                    value = (float)number;
                    return true;
                case "double":
                    value = number;
                    return true;
                case "int" when number == Math.Floor(number) && number >= int.MinValue && number <= int.MaxValue:
                    value = (int)number;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Replaces the design tokens in <paramref name="rightSide"/> through <see cref="CustomResolveDesignTokens"/>.
        /// Returns true with <paramref name="rightSide"/> unchanged when it holds no token, and false when it holds one
        /// that no resolver is set for or that gives no value.
        /// </summary>
        public static bool TryResolveDesignTokens(ref string rightSide)
        {
            if (!DesignTokenReferences.IsTokenReference(rightSide))
            {
                return true;
            }
            if (CustomResolveDesignTokens == null || !CustomResolveDesignTokens(rightSide, out string resolved, out _))
            {
                return false;
            }
            rightSide = resolved;
            return true;
        }

        /// <summary>
        /// Evaluates the reference string (such as X = SomeOtherItem.X), applying the right side to the left side.
        /// </summary>
        /// <param name="referenceOwner">The owner that owns the variable reference, such as the instance.</param>
        /// <param name="referenceString">The string such as "X = SomeItem.X"</param>
        /// <param name="stateSave">The state save which owns the variable reference.</param>
        /// <param name="liveRootForRightSide">The top-level live <see cref="GraphicalUiElement"/> to
        /// search within for a right-side runtime-computed identifier such as <c>AbsoluteWidth</c>
        /// (e.g. "Source.AbsoluteWidth"). Defaults to <paramref name="referenceOwner"/> when not
        /// given, since instance names are scoped to the owning element, not to the instance that
        /// happens to own the reference.</param>
        public static void ApplyVariableReferencesOnSpecificOwner(GraphicalUiElement referenceOwner, string referenceString, StateSave stateSave, GraphicalUiElement? liveRootForRightSide = null)
        {
            if (!TryReadReference(referenceOwner.Tag as InstanceSave, referenceString, stateSave, liveRootForRightSide ?? referenceOwner, true, null,
                out string left, out _, out _, out object? value, out _))
            {
                return;
            }

            if (value != null)
            {
                referenceOwner.SetProperty(left, value);
            }
        }

        /// <summary>
        /// Rewrites the <c>@</c> owner prefix in a reference expression. <c>@Index</c> means "the instance
        /// that owns this row", so on an instance row it becomes <c>Owner.Index</c>; on an element-level row
        /// (<paramref name="ownerInstanceName"/> null) the owner is the element itself, so the <c>@</c> is
        /// dropped. String and char literals are left untouched, as is a verbatim string opener (<c>@"</c>).
        /// </summary>
        /// <param name="expression">The reference expression, such as <c>@Index * 2</c>.</param>
        /// <param name="ownerInstanceName">The instance that owns the row; null on an element-level row.</param>
        /// <param name="instanceNames">Names of the element's instances. Any that is not a valid C#
        /// identifier (such as <c>gum-logo-256</c>) is encoded wherever it appears at a token boundary
        /// followed by <c>.</c>, so the expression parses as a member access instead of a subtraction.
        /// The longest matching name wins, so <c>a-b.Width</c> reads as instance <c>a-b</c> even when an
        /// instance <c>a</c> exists. An element path (<c>Components/my-card.X</c>) is encoded the same way whatever is
        /// passed here, see <see cref="AppendElementPath"/>.</param>
        /// <param name="resolveOwner">When false the <c>@</c> prefix is left as written and only
        /// <paramref name="instanceNames"/> are encoded.</param>
        public static string ResolveOwnerPrefix(string expression, string? ownerInstanceName, IEnumerable<string>? instanceNames = null, bool resolveOwner = true) =>
            ResolveOwnerPrefix(expression, ownerInstanceName, instanceNames, resolveOwner, null);

        /// <summary>
        /// Like the overload without <paramref name="elementsLookedUp"/>, which gets each other element whose instance
        /// names decided how a dash was read, with the name it was looked up by (null when there is no such element).
        /// </summary>
        internal static string ResolveOwnerPrefix(string expression, string? ownerInstanceName, IEnumerable<string>? instanceNames,
            bool resolveOwner, List<(string Name, ElementSave? Element)>? elementsLookedUp)
        {
            List<string>? namesToEncode = null;
            if (instanceNames != null)
            {
                foreach (string name in instanceNames)
                {
                    if (name.Length > 0 && !IsIdentifierName(name))
                    {
                        namesToEncode ??= new List<string>();
                        if (!namesToEncode.Contains(name))
                        {
                            namesToEncode.Add(name);
                        }
                    }
                }
                namesToEncode?.Sort((a, b) => b.Length.CompareTo(a.Length));
            }
            bool hasNamesToEncode = namesToEncode != null && namesToEncode.Count > 0;

            bool canHaveElementPath = expression.IndexOf('/') >= 0 || expression.IndexOf("global::", StringComparison.Ordinal) >= 0;

            if ((!resolveOwner || expression.IndexOf('@') < 0) && !hasNamesToEncode && !canHaveElementPath)
            {
                return expression;
            }

            var builder = new System.Text.StringBuilder(expression.Length + 16);

            for (int i = 0; i < expression.Length; i++)
            {
                char c = expression[i];

                if (c == '"' || c == '\'')
                {
                    int end = i + 1;
                    while (end < expression.Length && expression[end] != c)
                    {
                        end += expression[end] == '\\' ? 2 : 1;
                    }
                    end = System.Math.Min(end + 1, expression.Length);
                    builder.Append(expression, i, end - i);
                    i = end - 1;
                }
                else if (resolveOwner && c == '@' && i + 1 < expression.Length && (char.IsLetter(expression[i + 1]) || expression[i + 1] == '_'))
                {
                    if (ownerInstanceName != null)
                    {
                        builder.Append(EncodeOwnerName(ownerInstanceName)).Append('.');
                    }
                }
                else if (canHaveElementPath && AppendElementPath(expression, i, builder, elementsLookedUp) is int pathEnd && pathEnd > i)
                {
                    i = pathEnd - 1;
                }
                else if (hasNamesToEncode && TryMatchInstanceName(expression, i, namesToEncode!, out string? matchedName))
                {
                    builder.Append(EncodeOwnerName(matchedName!));
                    i += matchedName!.Length - 1;
                }
                else
                {
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }

        /// <summary>
        /// Whether <paramref name="expression"/> (with <c>@</c> already resolved) reads a <c>Parent</c>: a bare
        /// <c>Parent</c> or <c>Instance.Parent</c>, with or without a member after it.
        /// </summary>
        internal static bool ReadsParent(string expression)
        {
            int index = expression.IndexOf(LiveReferenceNames.ParentName, StringComparison.Ordinal);
            while (index >= 0)
            {
                if (IsParentSegment(expression, index) && !IsInsideLiteral(expression, index))
                {
                    return true;
                }
                index = expression.IndexOf(LiveReferenceNames.ParentName, index + 1, StringComparison.Ordinal);
            }
            return false;
        }

        // Whether the Parent at index is a whole path segment that is the first or second of its path.
        private static bool IsParentSegment(string expression, int index)
        {
            int end = index + LiveReferenceNames.ParentName.Length;
            if (end < expression.Length && (char.IsLetterOrDigit(expression[end]) || expression[end] == '_'))
            {
                return false;
            }
            if (index == 0 || !IsPathChar(expression[index - 1]))
            {
                return true;
            }
            if (expression[index - 1] != '.')
            {
                return false;
            }
            int start = index - 1;
            while (start > 0 && (char.IsLetterOrDigit(expression[start - 1]) || expression[start - 1] == '_'))
            {
                start--;
            }
            return start == index - 1 ? false : start == 0 || !IsPathChar(expression[start - 1]);
        }

        private static bool IsPathChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == ':' || c == '/';

        /// <summary>
        /// Rewrites each <c>Instance.Parent.</c> in <paramref name="expression"/> (as <see cref="ResolveOwnerPrefix"/>
        /// writes <c>@Parent.</c>) to the path of that instance's parent, so <c>InTxt.Parent.X</c> reads <c>Holder.X</c>.
        /// The parent is the live one when <paramref name="liveRoot"/> shows the instance in another instance, else the
        /// instance's saved <c>Parent</c> value; with neither, the parent is the element itself and the member is read
        /// from it (<c>X</c>). A bare <c>Parent.</c> is left for <see cref="LiveReferenceNames.TryResolveParentValue"/>.
        /// <paramref name="readsParentObject"/> is set when a <c>Parent</c> has no member after it: that is an object,
        /// not a value.
        /// </summary>
        internal static string ResolveParentPaths(string expression, StateSave state, GraphicalUiElement? liveRoot, out bool readsParentObject)
        {
            readsParentObject = false;
            if (expression.IndexOf(LiveReferenceNames.ParentName, StringComparison.Ordinal) < 0)
            {
                return expression;
            }

            System.Text.StringBuilder? builder = null;
            int copiedTo = 0;
            int index = expression.IndexOf(LiveReferenceNames.ParentName, StringComparison.Ordinal);
            while (index >= 0)
            {
                int end = index + LiveReferenceNames.ParentName.Length;
                if (!IsInsideLiteral(expression, index) && IsParentSegment(expression, index))
                {
                    bool hasMember = end < expression.Length && expression[end] == '.';
                    if (!hasMember)
                    {
                        // A call such as Parent(...) is not a read.
                        int next = end;
                        while (next < expression.Length && expression[next] == ' ')
                        {
                            next++;
                        }
                        if (next >= expression.Length || expression[next] != '(')
                        {
                            readsParentObject = true;
                        }
                    }
                    else if (index > 0 && expression[index - 1] == '.')
                    {
                        int start = index - 1;
                        while (start > 0 && (char.IsLetterOrDigit(expression[start - 1]) || expression[start - 1] == '_'))
                        {
                            start--;
                        }
                        string owner = DecodeOwnerName(expression.Substring(start, index - 1 - start));
                        if (state.ParentContainer != null && GetReferencableInstanceNames(state.ParentContainer).Contains(owner))
                        {
                            string parentPath = GetInstanceParentPath(owner, state, liveRoot);
                            builder ??= new System.Text.StringBuilder(expression.Length + 16);
                            builder.Append(expression, copiedTo, start - copiedTo);
                            if (parentPath.Length > 0)
                            {
                                builder.Append(string.Join(".", parentPath.Split('.').Select(EncodeOwnerName))).Append('.');
                            }
                            copiedTo = end + 1;
                        }
                    }
                }
                index = expression.IndexOf(LiveReferenceNames.ParentName, end, StringComparison.Ordinal);
            }

            if (builder == null)
            {
                return expression;
            }
            builder.Append(expression, copiedTo, expression.Length - copiedTo);
            return builder.ToString();
        }

        private static bool IsInsideLiteral(string expression, int index)
        {
            bool inside = false;
            char quote = '\0';
            for (int i = 0; i < index; i++)
            {
                char c = expression[i];
                if (inside)
                {
                    if (c == '\\')
                    {
                        i++;
                    }
                    else if (c == quote)
                    {
                        inside = false;
                    }
                }
                else if (c == '"' || c == '\'')
                {
                    inside = true;
                    quote = c;
                }
            }
            return inside;
        }

        // The path, relative to the element, of the instance that is owner's parent; empty for the element itself.
        private static string GetInstanceParentPath(string owner, StateSave state, GraphicalUiElement? liveRoot)
        {
            GraphicalUiElement? ownerGue = liveRoot?.GetGraphicalUiElementByName(owner);
            if (ownerGue?.Parent is GraphicalUiElement parent && parent != liveRoot)
            {
                // The parent's own name, then the instances it sits in, up to liveRoot's own instance.
                string path = parent.Name ?? string.Empty;
                GraphicalUiElement current = parent;
                while (current.ElementGueContainingThis is GraphicalUiElement container && container != liveRoot)
                {
                    path = container.Name + "." + path;
                    current = container;
                }
                if (current.ElementGueContainingThis == liveRoot)
                {
                    return path;
                }
            }

            return state.GetValueRecursive(owner + "." + LiveReferenceNames.ParentName) as string ?? string.Empty;
        }

        private static readonly string[] ElementFolders =
        {
            ElementReference.ComponentSubfolder,
            ElementReference.ScreenSubfolder,
            ElementReference.StandardSubfolder
        };

        // Appends the element path that starts at index (Components/my-card. or global::Components.my-card.) with each name
        // that is not an identifier encoded, and returns where it ends, or index when none starts there. An element without
        // a member is not a value, so everything up to the first dot is the element's name: a dash there never subtracts.
        // After that dot a dash belongs to a name only when the element has an instance of that name, as for the names of
        // this element's own instances; Components/A.X-B.X subtracts.
        private static int AppendElementPath(string expression, int index, System.Text.StringBuilder builder,
            List<(string Name, ElementSave? Element)>? elementsLookedUp)
        {
            // A slash before it divides: Width/Components/Card.X.
            if (index > 0 && expression[index - 1] != '/' && IsPathChar(expression[index - 1]))
            {
                return index;
            }

            const string globalPrefix = "global::";
            bool isGlobal = string.CompareOrdinal(expression, index, globalPrefix, 0, globalPrefix.Length) == 0;
            int folderStart = isGlobal ? index + globalPrefix.Length : index;
            int nameStart = -1;
            foreach (string folder in ElementFolders)
            {
                int folderEnd = folderStart + folder.Length;
                if (folderEnd < expression.Length && (expression[folderEnd] == '/' || (isGlobal && expression[folderEnd] == '.'))
                    && string.CompareOrdinal(expression, folderStart, folder, 0, folder.Length) == 0)
                {
                    nameStart = folderEnd + 1;
                    break;
                }
            }
            if (nameStart < 0)
            {
                return index;
            }

            int nameEnd = nameStart;
            while (nameEnd < expression.Length && (expression[nameEnd] == '/' || IsWrittenNameChar(expression[nameEnd])))
            {
                nameEnd++;
            }
            if (nameEnd == nameStart || nameEnd >= expression.Length || expression[nameEnd] != '.')
            {
                return index;
            }

            string elementName = expression.Substring(nameStart, nameEnd - nameStart);
            builder.Append(expression, index, nameStart - index).Append(EncodeElementName(elementName)).Append('.');

            int membersStart = nameEnd + 1;
            int start = membersStart;
            while (true)
            {
                int end = start;
                while (end < expression.Length && (char.IsLetterOrDigit(expression[end]) || expression[end] == '_'))
                {
                    end++;
                }
                bool isIdentifier = end > start && !char.IsDigit(expression[start]);
                if (isIdentifier && end < expression.Length && expression[end] == '.')
                {
                    builder.Append(expression, start, end + 1 - start);
                    start = end + 1;
                    continue;
                }
                if (GetWrittenNameEnd(expression, start) < 0)
                {
                    return start;
                }

                string? instanceName = FindInstanceNameAt(expression, start,
                    GetElementAt(elementName, expression.Substring(membersStart, start - membersStart), elementsLookedUp));
                if (instanceName == null)
                {
                    return start;
                }
                builder.Append(EncodeOwnerName(instanceName)).Append('.');
                start += instanceName.Length + 1;
            }
        }

        // The type of the instance at instancePath ("" or "Outer.Inner.") in the named element, or null.
        private static ElementSave? GetElementAt(string elementName, string instancePath,
            List<(string Name, ElementSave? Element)>? elementsLookedUp)
        {
            string writtenName = elementName.Replace(FolderPlaceholder, '/');
            ElementSave? element = ObjectFinder.Self.GetElementSave(writtenName);
            elementsLookedUp?.Add((writtenName, element));
            foreach (string name in instancePath.Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries))
            {
                InstanceSave? instance = element == null ? null : ObjectFinder.Self.GetBaseElements(element)
                    .Append(element).SelectMany(item => item.Instances).FirstOrDefault(item => item.Name == name);
                element = instance == null ? null : ObjectFinder.Self.GetElementSave(instance);
                if (instance != null)
                {
                    elementsLookedUp?.Add((instance.BaseType, element));
                }
            }
            return element;
        }

        // The longest name of an instance of element that is written at index, before a dot, or null.
        private static string? FindInstanceNameAt(string expression, int index, ElementSave? element)
        {
            string? found = null;
            foreach (string name in GetReferencableInstanceNames(element))
            {
                int end = index + name.Length;
                if (name.Length > (found?.Length ?? 0) && end < expression.Length && expression[end] == '.'
                    && string.CompareOrdinal(expression, index, name, 0, name.Length) == 0)
                {
                    found = name;
                }
            }
            return found;
        }

        // Stands for the slashes between an element's folders where the path is written as C# (Gum.Expressions).
        private const char FolderPlaceholder = '\u1234';

        // Where the name that starts at start ends, when a member follows it (my-box.X), else -1. In X - Box.X the dash,
        // with a space on each side, subtracts.
        private static int GetWrittenNameEnd(string expression, int start)
        {
            int end = start;
            while (end < expression.Length && IsWrittenNameChar(expression[end]))
            {
                end++;
            }
            bool isBeforeMember = end > start && end + 1 < expression.Length && expression[end] == '.' && !char.IsDigit(expression[end + 1]);
            return isBeforeMember && expression.IndexOf(" - ", start, end - start, StringComparison.Ordinal) < 0 ? end : -1;
        }

        /// <summary>
        /// Whether <paramref name="expression"/> has text that is either the name of one of the element's own instances or a
        /// subtraction, such as <c>my-box.X</c>. No common row does.
        /// </summary>
        internal static bool MayNameInstanceWithDash(string expression)
        {
            for (int i = 0; i < expression.Length; i++)
            {
                if ((char.IsLetterOrDigit(expression[i]) || expression[i] == '_') && (i == 0 || !IsPathChar(expression[i - 1]))
                    && GetWrittenNameEnd(expression, i) is int end && end > i && !IsIdentifierName(expression.Substring(i, end - i)))
                {
                    return true;
                }
            }
            return false;
        }

        // A character of a name as the user writes it, which may have spaces and dashes.
        private static bool IsWrittenNameChar(char c) =>
            char.IsLetterOrDigit(c) || c == '_' || c == ' ' || c == '-' || (c >= 128 && !char.IsWhiteSpace(c));

        private static bool IsElementNameChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '/';

        /// <summary>
        /// <see cref="EncodeOwnerName"/> for an element's name, which keeps the slashes between its folders.
        /// </summary>
        internal static string EncodeElementName(string name)
        {
            bool startsWithDigit = name.Length > 0 && char.IsDigit(name[0]);
            if (!startsWithDigit && name.All(IsElementNameChar))
            {
                return name;
            }
            System.Text.StringBuilder builder = new System.Text.StringBuilder(name.Length + 8);
            for (int i = 0; i < name.Length; i++)
            {
                AppendEncoded(builder, name[i], isNameChar: IsElementNameChar(name[i]) && (i > 0 || !startsWithDigit));
            }
            return builder.ToString();
        }

        private static void AppendEncoded(System.Text.StringBuilder builder, char c, bool isNameChar)
        {
            if (isNameChar)
            {
                builder.Append(c);
            }
            else
            {
                builder.Append("_x").Append(((int)c).ToString("X4")).Append('_');
            }
        }

        private static bool TryMatchInstanceName(string expression, int index, List<string> namesLongestFirst, out string? matchedName)
        {
            matchedName = null;

            if (index > 0 && IsPathChar(expression[index - 1]))
            {
                return false;
            }

            foreach (string name in namesLongestFirst)
            {
                int end = index + name.Length;
                if (end < expression.Length
                    && expression[end] == '.'
                    && string.CompareOrdinal(expression, index, name, 0, name.Length) == 0)
                {
                    matchedName = name;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The names of every instance <paramref name="element"/> can reference: its own and those of its
        /// base elements. Pass to <see cref="ResolveOwnerPrefix"/> so names that are not valid identifiers
        /// still parse.
        /// </summary>
        public static IEnumerable<string> GetReferencableInstanceNames(ElementSave? element)
        {
            if (element == null)
            {
                return Enumerable.Empty<string>();
            }

            return ObjectFinder.Self.GetBaseElements(element)
                .Append(element)
                .SelectMany(item => item.Instances)
                .Select(instance => instance.Name);
        }

        private static readonly System.Text.RegularExpressions.Regex EncodedOwnerCharRegex =
            new System.Text.RegularExpressions.Regex("_x([0-9A-F]{4})_", System.Text.RegularExpressions.RegexOptions.Compiled);

        // The rewritten expression is parsed as C#, so an owner name such as "gum-logo-256" would read as
        // a subtraction. Characters that cannot appear in an identifier are written as _xHHHH_.
        private static bool IsIdentifierName(string name)
        {
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (!(c == '_' || (c < 128 && (char.IsLetter(c) || (i > 0 && char.IsDigit(c))))))
                {
                    return false;
                }
            }
            return true;
        }

        private static string EncodeOwnerName(string name)
        {
            if (IsIdentifierName(name))
            {
                return name;
            }
            var builder = new System.Text.StringBuilder(name.Length + 8);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                AppendEncoded(builder, c, isNameChar: c == '_' || (c < 128 && (char.IsLetter(c) || (i > 0 && char.IsDigit(c)))));
            }
            return builder.ToString();
        }

        /// <summary>
        /// Undoes the encoding <see cref="ResolveOwnerPrefix"/> applies to an owner name that is not a valid
        /// identifier, so a path read out of the parsed expression names the real instance again.
        /// </summary>
        public static string DecodeOwnerName(string text)
        {
            return text.IndexOf("_x", System.StringComparison.Ordinal) < 0
                ? text
                : EncodedOwnerCharRegex.Replace(text, match => ((char)System.Convert.ToInt32(match.Groups[1].Value, 16)).ToString());
        }

        private static string? GetRootVariableType(string leftVariableName, InstanceSave? instanceLeft, StateSave stateSave)
        {
            return GetRootVariable(leftVariableName, instanceLeft, stateSave)?.Type;
        }


#nullable enable
        private static VariableSave? GetRootVariable(string leftVariableName, InstanceSave? instanceLeft, StateSave stateSave)
        {
            // Variable references need a state owned by an element (RecursiveVariableFinder requires it).
            var elementOwningInstance = instanceLeft?.ParentContainer ?? stateSave.ParentContainer!;
            return ObjectFinder.Self.GetRootVariable(leftVariableName, elementOwningInstance);
        }

        // The type of the variable a reference row writes: what the state says, else the element's root definition.
        private static string? GetLeftSideType(VariableSave? leftVariableOnState, string leftVariableName, InstanceSave? instanceLeft, StateSave stateSave)
        {
            return VariableSave.GetSimpleTypeName(leftVariableOnState?.Type ?? GetRootVariableType(leftVariableName, instanceLeft, stateSave));
        }

        private static string? GetCastType(string? leftSideType, string leftVariableName, InstanceSave? instanceLeft, StateSave stateSave) =>
            GetReferenceCastType(leftSideType, leftVariableName, instanceLeft?.ParentContainer ?? stateSave.ParentContainer);

        /// <summary>
        /// The type a reference's evaluated right side is cast to when it writes <paramref name="qualifiedLeftName"/>
        /// (declared as <paramref name="declaredType"/>) in <paramref name="owner"/>. A category state's value is the
        /// state's name, so it is a string whatever the category is called: a category can share its name with an enum
        /// (Orientation, or one that generated code nests in its element's class), which must not turn the name into that enum.
        /// </summary>
        public static string? GetReferenceCastType(string? declaredType, string qualifiedLeftName, ElementSave? owner)
        {
            if (owner == null || !qualifiedLeftName.EndsWith("State", StringComparison.Ordinal))
            {
                return declaredType;
            }

            return new VariableSave { Name = qualifiedLeftName }.IsState(owner) ? "string" : declaredType;
        }
#nullable restore

        public struct VariableReferenceAssignmentResult
        {
            public string? VariableName;
            public object? OldValue;
            public object? NewValue;

            /// <summary>
            /// True when <see cref="NewValue"/> is null because the reference evaluated to null for a nullable
            /// variable and null was written (see <c>propagateNull</c>), not because nothing was evaluated.
            /// </summary>
            public bool AssignsNull;
        }

        /// <summary>
        /// Evaluates a single reference line (e.g. <c>X = SomeOther.X</c>) against
        /// <paramref name="stateSave"/>, qualifying the left side with
        /// <paramref name="instanceLeft"/>'s name when present, and writes the result
        /// back into the state. Used by both state-level <c>VariableReferences</c>
        /// application and (tool-only) behavior <c>ToolOnlyVariableReferences</c>
        /// application. Returns the resulting variable name + old/new values so callers
        /// can fire change notifications. <paramref name="liveRoot"/> is the live <see
        /// cref="GraphicalUiElement"/> to search within for a right-side runtime-computed identifier
        /// such as <c>AbsoluteWidth</c>, when one is available (e.g. the tool's currently-rendered
        /// wireframe for this element); null when applying against pure save data with nothing
        /// rendered, in which case such identifiers are simply unresolvable.
        /// </summary>
        public static VariableReferenceAssignmentResult ApplyVariableReferencesOnSpecificOwner(InstanceSave? instanceLeft, string referenceString, StateSave stateSave, GraphicalUiElement? liveRoot = null)
        {
            return ApplyVariableReferencesOnSpecificOwner(instanceLeft, referenceString, stateSave, liveRoot, propagateNull: false, readFormsInputs: true);
        }

        // propagateNull: when true, a null result is written to a nullable variable instead of being skipped.
#nullable enable
        internal static VariableReferenceAssignmentResult ApplyVariableReferencesOnSpecificOwner(InstanceSave? instanceLeft, string referenceString, StateSave stateSave, GraphicalUiElement? liveRoot, bool propagateNull, bool readFormsInputs = false)
            => ApplyVariableReferencesOnSpecificOwner(instanceLeft, referenceString, stateSave, liveRoot, propagateNull, readFormsInputs, row: null);

        // row: the graph row for referenceString, whose parse is kept on it between evaluations (see TryReadReference).
        internal static VariableReferenceAssignmentResult ApplyVariableReferencesOnSpecificOwner(InstanceSave? instanceLeft, string referenceString, StateSave stateSave, GraphicalUiElement? liveRoot, bool propagateNull, bool readFormsInputs, ReferenceRow? row)
        {

            if (!TryReadReference(instanceLeft, referenceString, stateSave, liveRoot, readFormsInputs, row,
                out string left, out string right, out string? leftSideType, out object? value, out bool mismatchReported))
            {
                return new VariableReferenceAssignmentResult { NewValue = null, OldValue = null, VariableName = null };
            }

            object? valueBefore = null;
            string? effectiveLeft = null;
            // A null result is a value only for a nullable variable, only when the caller asks (live re-evaluation),
            // and only when the right side is a plain reference to a variable that exists and holds null
            // (MinWidth = Other.MinWidth). Any other null is a failed evaluation, which leaves the variable alone.
            bool assignsNull = value == null && !mismatchReported && propagateNull && leftSideType != null && leftSideType.EndsWith("?")
                && IsVariableOfCompatibleType(stateSave, right, leftSideType!);
            if (value != null || assignsNull)
            {
                if (instanceLeft == null)
                {
                    effectiveLeft = left;
                }
                else
                {
                    effectiveLeft = row?.WrittenName ?? $"{instanceLeft.Name}.{left}";
                }
                valueBefore = stateSave.GetValue(effectiveLeft);
                stateSave.SetValue(effectiveLeft, value, instanceLeft, assignsNull ? leftSideType : null);
            }

            return new VariableReferenceAssignmentResult
            {
                NewValue = value,
                OldValue = valueBefore,
                VariableName = effectiveLeft,
                AssignsNull = assignsNull
            };
        }

        // True when the text is a plain dotted variable name (no operators, no cross-element path) that exists and
        // whose type can be the target's: the same type, or int/float/double, ignoring nullability. A variable of a
        // mismatched type (a bool read into a float?) fails the cast, which is not a null to copy.
        private static bool IsVariableOfCompatibleType(StateSave stateSave, string right, string targetType)
        {
            string name = DecodeOwnerName(right).Trim();
            if (name.Length == 0)
            {
                return false;
            }
            foreach (char c in name)
            {
                if (!char.IsLetterOrDigit(c) && c != '_' && c != '.')
                {
                    return false;
                }
            }
            VariableSave? variable = new RecursiveVariableFinder(stateSave).GetVariable(name);
            if (variable == null)
            {
                return false;
            }
            string? sourceType = VariableSave.GetSimpleTypeName(GetRootVariableType(name, null, stateSave) ?? variable.Type);
            if (sourceType == null)
            {
                return false;
            }
            sourceType = sourceType.TrimEnd('?');
            targetType = targetType.TrimEnd('?');
            return sourceType == targetType || (IsNumericTypeName(sourceType) && IsNumericTypeName(targetType));
        }

        private static bool IsNumericTypeName(string type) => type == "int" || type == "float" || type == "double";

        // Where a reference reads a Forms-only property of an instance (Slider.Minimum): the live Forms control when
        // the instance has one (it holds the behavior default, what code set and its own clamping), else the value
        // the state stores, else the behavior's declared default (the tool has no Forms control, and a reference into
        // another element has no live instance). The evaluators read a state, so a value that differs from the state's
        // goes in a copy of it; the state itself, which the caller writes results to, is never changed.
        // Live re-evaluation does not come through here: it reads the control as it reads any live input.
        internal static StateSave WithFormsPropertyInputs(StateSave stateSave, string right, GraphicalUiElement? liveRoot)
        {
#if FRB
            return stateSave;
#else
            ElementSave? container = stateSave.ParentContainer;
            if (container == null || right.IndexOf('.') < 0)
            {
                return stateSave;
            }

            List<string> reads = new List<string>();
            VariableReferenceGraph.ScanReads(right, reads);

            List<VariableSave>? inputs = null;
            foreach (string read in reads)
            {
                int dot = read.IndexOf('.');
                if (dot <= 0)
                {
                    continue;
                }
                InstanceSave? instance = Gum.ProjectServices.FormsBehaviorChain.FindInstanceInElementOrBase(container, read.Substring(0, dot));
                if (instance == null || ObjectFinder.Self.GetElementSave(instance) is not ComponentSave component)
                {
                    continue;
                }

                string property = read.Substring(dot + 1);
                VariableSave? input = null;
                if (liveRoot?.GetGraphicalUiElementByName(instance.Name) is { } liveInstance
                    && liveInstance.TryReadFormsControlProperty(property, out object? live, out VariableSave? declaration))
                {
                    input = new VariableSave { Name = read, Type = declaration!.Type, Value = live, SetsValue = true };
                }
                else if (stateSave.GetValueRecursive(read) == null)
                {
                    object? declared = Gum.ProjectServices.FormsBehaviorChain.BuildFormsPropertyDefaultsFallback(component, instance)(read);
                    if (declared != null)
                    {
                        VariableSave? declarationOfProperty = Gum.ProjectServices.FormsBehaviorChain
                            .GetFormsPropertyDeclarations(component).FirstOrDefault(item => item.Name == property);
                        input = new VariableSave { Name = read, Type = declarationOfProperty?.Type ?? string.Empty, Value = declared, SetsValue = true };
                    }
                }

                if (input != null)
                {
                    (inputs ??= new List<VariableSave>()).Add(input);
                }
            }

            if (inputs == null)
            {
                return stateSave;
            }

            StateSave copy = new StateSave { Name = stateSave.Name, ParentContainer = container };
            foreach (VariableSave variable in stateSave.Variables)
            {
                if (!inputs.Any(item => item.Name == variable.Name))
                {
                    copy.Variables.Add(variable);
                }
            }
            copy.Variables.AddRange(inputs);
            return copy;
#endif
        }

        // The part of applying a reference line that both overloads of ApplyVariableReferencesOnSpecificOwner share:
        // split the line, find the left side's type and read the right side. Returns false for a comment or a line
        // that is not "left = right". A value that does not fit the left variable (see ReportedMismatch) comes back
        // null with mismatchReported set, so a caller does not treat that null as a value.
        private static bool TryReadReference(InstanceSave? instanceLeft, string referenceString, StateSave stateSave,
            GraphicalUiElement? liveRoot, bool readFormsInputs, ReferenceRow? row, out string left, out string right, out string? leftSideType,
            out object? value, out bool mismatchReported)
        {
            left = string.Empty;
            right = string.Empty;
            leftSideType = null;
            value = null;
            mismatchReported = false;

            // Without Gum.Expressions a live update evaluates the same graph row on every change, so its split and its
            // resolved right side are kept on the row (a graph row is never a comment and always has both sides). Changed
            // text builds a new graph with new rows, and an instance rename rewrites the text.
            // A design token row is resolved again each time instead: its token text is not a path (#8984).
            bool hasToken = CustomResolveDesignTokens != null && DesignTokenReferences.IsTokenReference(referenceString);
            bool useRowParse = row != null && CustomEvaluateExpression == null && !hasToken;
            string leftVariableName;
            if (useRowParse)
            {
                left = row!.Left;
                leftVariableName = row.WrittenName;
            }
            else
            {
                if (referenceString.StartsWith("//"))
                {
                    return false;
                }

                // splits the left and right side, so that we get two items. the first is the left side like "X" and the second is the right side like "SomeItem.X"
                string[] split = referenceString
                    .Split(equalsArray, 2, StringSplitOptions.RemoveEmptyEntries)
                    .Select(item => item.Trim()).ToArray();

                if (split.Length != 2)
                {
                    return false;
                }

                left = split[0];
                leftVariableName = instanceLeft == null
                    ? left
                    : instanceLeft.Name + "." + left;
                right = split[1];

                // A design token row is resolved by the tool. The runtime (no resolver) keeps the baked value and reports
                // nothing, as it does for a token that gives no value; the tool reports that one in the Errors tab.
                if (!TryResolveDesignTokens(ref right))
                {
                    return false;
                }
            }

            VariableSave? leftVariableOnState = null;
            List<VariableSave> stateVariables = stateSave.Variables;
            for (int i = 0; i < stateVariables.Count; i++)
            {
                if (stateVariables[i].Name == leftVariableName)
                {
                    leftVariableOnState = stateVariables[i];
                    break;
                }
            }

            // The type is looked up each time: an instance's base element, or a base of it, can change in place.
            leftSideType = GetLeftSideType(leftVariableOnState, leftVariableName, instanceLeft, stateSave);
            if (useRowParse)
            {
                right = row!.ResolvedRight ??= ResolveOwnerPrefix(referenceString.Substring(referenceString.IndexOf('=') + 1).Trim(),
                    instanceLeft?.Name, GetReferencableInstanceNames(stateSave.ParentContainer));
            }
            else
            {
                right = ResolveOwnerPrefix(right, instanceLeft?.Name, GetReferencableInstanceNames(stateSave.ParentContainer));
            }

            // Instance.Parent.X reads the parent's X. Resolved on every evaluation, since the parent can change.
            right = ResolveParentPaths(right, stateSave, liveRoot, out bool readsParentObject);
            if (readsParentObject)
            {
                // Parent is an object. Reading it as a value (the parent's name, before) is never done silently.
                if (IsFirstReport(liveRoot, stateSave, referenceString, leftVariableName))
                {
                    ReportNotApplied(referenceString, leftVariableName, stateSave, liveRoot,
                        "Parent is the parent object, not a value. Read one of its variables, such as Parent.Name or Parent.X.");
                }
                mismatchReported = true;
                return true;
            }

            // The state the right side reads. A Forms-only property the state does not hold, or that a live Forms
            // control holds a different value for, is put in a copy (see WithFormsPropertyInputs).
            StateSave readState = readFormsInputs ? WithFormsPropertyInputs(stateSave, right, liveRoot) : stateSave;

            // Without Gum.Expressions the plain lookup also says what type the source variable is; a negation yields a bool.
            string? sourceType = null;
            if (CustomEvaluateExpression == null && hasToken && TryReadTokenLiteral(right, leftSideType, out object? literal))
            {
                // A row that is one token became one literal, which a game applies without Gum.Expressions (#8984).
                value = literal;
                sourceType = leftSideType;
            }
            else if (CustomEvaluateExpression == null && !IsNegation(right))
            {
                bool hasConstant = TryParsePlainConstant(right, out string constantRead, out PlainArithmetic arithmetic);
                value = ReadPlainReference(readState, hasConstant ? constantRead : right, liveRoot, findSourceType: true, out sourceType);
                bool dividesByZero = false;
                if (hasConstant && value != null)
                {
                    // Null for a read the constant does not apply to, which then needs the package like any expression.
                    value = ApplyPlainConstant(value, arithmetic, out dividesByZero);
                    hasConstant = value != null || dividesByZero;
                }
                if (dividesByZero)
                {
                    // Reported in the words Gum.Expressions uses for the same row.
                    if (IsFirstReport(liveRoot, stateSave, referenceString, leftVariableName))
                    {
                        ReportNotApplied(referenceString, leftVariableName, stateSave, liveRoot,
                            $"{DecodeOwnerName(right)} divides by zero.");
                    }
                    mismatchReported = true;
                }
                else if (value == null && !IsPlainPath(right) && !hasConstant && !NamesElementWithoutFolder(right))
                {
                    ReportNeedsExpressions(referenceString, right, leftVariableName, stateSave, liveRoot);
                    mismatchReported = true;
                }
            }
            else if (CustomEvaluateExpression == null && NeedsExpressions(right))
            {
                ReportNeedsExpressions(referenceString, right, leftVariableName, stateSave, liveRoot);
                mismatchReported = true;
            }
            else
            {
                RejectedCastValue = null;
                EvaluationFailure = null;
                value = GetRightSideValue(readState, right, GetCastType(leftSideType, leftVariableName, instanceLeft, stateSave), liveRoot);
                sourceType = CustomEvaluateExpression == null ? "bool" : null;
                object? rejectedValue = RejectedCastValue;
                string? evaluationFailure = EvaluationFailure;
                RejectedCastValue = null;
                EvaluationFailure = null;
                if (value == null && CustomEvaluateExpression != null && rejectedValue != null && leftSideType != null
                    && ReportedRejectedCast(referenceString, right, leftVariableName, leftSideType, rejectedValue, stateSave, liveRoot))
                {
                    // Gum.Expressions evaluated the right side but refused to cast it to the left side's type.
                    mismatchReported = true;
                }
                else if (value == null && CustomEvaluateExpression != null && evaluationFailure != null)
                {
                    // Gum.Expressions could not evaluate it (a parse error, a division by zero). Never silent.
                    if (IsFirstReport(liveRoot, stateSave, referenceString, leftVariableName))
                    {
                        ReportNotApplied(referenceString, leftVariableName, stateSave, liveRoot,
                            $"{DecodeOwnerName(right)} {evaluationFailure}.");
                    }
                    mismatchReported = true;
                }
            }

            // With Gum.Expressions the evaluator converts what it can and refuses the rest (reported above).
            if (CustomEvaluateExpression == null && !mismatchReported
                && ReportedMismatch(referenceString, right, left, leftVariableName, leftSideType, sourceType, value, leftVariableOnState, instanceLeft, stateSave, liveRoot))
            {
                value = null;
                mismatchReported = true;
            }

            // A float or double variable never takes a NaN or infinity from a reference (#6457). The setters of X, Y, Width,
            // Height, Rotation and FontScale throw on one under FULL_DIAGNOSTICS and take it silently otherwise, and no other
            // float has a use for it, so the one check sits here, in front of both. A nullable float is left alone: infinity
            // is a usable MaxWidth. A live update's state holds only the changed and input variables, so a variable that is
            // not on a standard element (Z, a custom variable) takes its type from the element's own declaration.
            if (value != null && !mismatchReported && IsNonFiniteNumber(value))
            {
                string? numberType = leftSideType ?? GetDeclaredType(leftVariableName, instanceLeft, stateSave);
                if (numberType != null && (numberType == "float" || numberType == "double")
                    && ReportedRejectedCast(referenceString, right, leftVariableName, numberType, value, stateSave, liveRoot))
                {
                    value = null;
                    mismatchReported = true;
                }
            }

            if (value == null && !mismatchReported
                && ReportedTrimmedSource(referenceString, leftVariableName, stateSave, liveRoot))
            {
                mismatchReported = true;
            }
            return true;
        }

        // A row reading an element that gumcli pack --shake left out of the bundle finds nothing to read. That is
        // reported once per row and owner rather than skipped silently, naming the --keep that brings it back.
        private static bool ReportedTrimmedSource(string referenceString, string leftVariableName, StateSave stateSave,
            GraphicalUiElement? liveRoot)
        {
            List<string>? trimmed = ObjectFinder.Self.GumProjectSave?.TrimmedElements;
            if (trimmed == null || trimmed.Count == 0)
            {
                return false;
            }

            foreach (string elementName in trimmed)
            {
                if (ReferenceDependencies.RowReadsElement(referenceString, ElementReference.ComponentSubfolder + "/" + elementName)
                    || ReferenceDependencies.RowReadsElement(referenceString, ElementReference.ScreenSubfolder + "/" + elementName))
                {
                    if (IsFirstReport(liveRoot, stateSave, referenceString, leftVariableName))
                    {
                        ReportNotApplied(referenceString, leftVariableName, stateSave, liveRoot,
                            $"it reads {elementName}, which gumcli pack --shake trimmed; pack with --keep {elementName}.");
                    }
                    return true;
                }
            }
            return false;
        }

#nullable enable
        // For the direct path of plain rows: whether anything declares readName for the element that owns owner. A name
        // nothing declares (Index, unless authored) has no authored value, so the lookup of one can be skipped.
        internal static bool IsDeclared(StateSave owner, string readName) => FindSourceType(owner, readName) != null;

        // For the direct path of plain rows (GraphicalUiElement.TryApplyPlainRows): whether value, read for readName,
        // has the type its source declares. One that does not (a fractional live FontSize, declared int) goes to the
        // general path, which decides and reports.
        internal static bool IsPlainValueWrittenAsIs(StateSave owner, string readName, object value)
        {
            string? declaredType = FindSourceType(owner, readName);
            return declaredType == null || SameBaseType(declaredType, TypeNameOf(value));
        }

        // For the direct path of plain rows: true, after reporting once the same as the general path, when value is a NaN
        // or infinity that the row's float or double target refuses (#6457). A nullable target (MaxWidth) takes it. The
        // target's type is looked up on each call, nothing is kept.
        internal static bool PlainRowRefusesNonFinite(ReferenceRow row, StateSave owner, GraphicalUiElement liveRoot, object value)
        {
            if (!IsNonFiniteNumber(value))
            {
                return false;
            }
            // An instance's variable is looked up on its own type by its short name, which splits no string.
            ElementSave? instanceType = row.Instance == null ? null : ObjectFinder.Self.GetElementSave(row.Instance);
            string? numberType = (instanceType == null ? null : ObjectFinder.Self.GetRootVariable(row.Left, instanceType)?.Type)
                ?? GetRootVariableType(row.WrittenName, row.Instance, owner) ?? GetDeclaredType(row.WrittenName, row.Instance, owner);
            if (numberType != "float" && numberType != "double")
            {
                return false;
            }
            string right = row.ResolvedRight ??= ResolveOwnerPrefix(row.Line.Substring(row.Line.IndexOf('=') + 1).Trim(),
                row.Instance?.Name, GetReferencableInstanceNames(owner.ParentContainer));
            return ReportedRejectedCast(row.Line, right, row.WrittenName, numberType, value, owner, liveRoot);
        }
#nullable restore

        private static bool IsNonFiniteNumber(object value)
        {
            if (value is float single)
            {
                return float.IsNaN(single) || float.IsInfinity(single);
            }
            return value is double precise && (double.IsNaN(precise) || double.IsInfinity(precise));
        }

        // The type the element (or the base it derives from) declares for a variable on its default state, for a
        // variable no standard element defines. Null when nothing declares it. Plain loops, since a live row calls this.
        private static string? GetDeclaredType(string variableName, InstanceSave? instanceLeft, StateSave stateSave)
        {
            // The owner whose rows run comes first: an inherited row's instance belongs to the base, but the owner (and the
            // declarations it adds) is the derived element, and walking its bases reaches the instance's own container.
            ElementSave? element = stateSave.ParentContainer ?? instanceLeft?.ParentContainer;
            for (int depth = 0; element != null && depth < 32; depth++)
            {
                List<VariableSave>? variables = element.DefaultState?.Variables;
                if (variables != null)
                {
                    for (int i = 0; i < variables.Count; i++)
                    {
                        if (variables[i].Name == variableName && variables[i].Type != null)
                        {
                            return variables[i].Type;
                        }
                    }
                }
                element = ObjectFinder.Self.GetBaseElement(element);
            }
            return null;
        }

        // True, after reporting once per row, when a value cannot be applied to the left side's type: Gum.Expressions evaluated
        // the right side but refused to cast it (#6463: a bool or text into a number, an enum into a number, a name that is no
        // value of the enum, a float or double the target cannot hold, #6456), or the value is a NaN or infinity for a float
        // or double variable (#6457). The variable keeps its value, the same as for a mismatch without the package, so a
        // reference is never silently dropped.
        private static bool ReportedRejectedCast(string referenceString, string right, string leftVariableName,
            string leftSideType, object rejectedValue, StateSave stateSave, GraphicalUiElement? liveRoot)
        {
            if (IsFirstReport(liveRoot, stateSave, referenceString, leftVariableName))
            {
                string valueType = TypeNameOf(rejectedValue);
                string shownRight = DecodeOwnerName(right);
                string detail;
                string targetType = StripNullable(leftSideType);
                if ((rejectedValue is float || rejectedValue is double) && IsNumericTypeName(targetType))
                {
                    detail = $"{shownRight} is {Convert.ToString(rejectedValue, System.Globalization.CultureInfo.InvariantCulture)}, " +
                        $"which does not fit the {targetType} {leftVariableName}.";
                }
                else if (rejectedValue is string name && !IsPrimitiveTypeName(targetType))
                {
                    detail = $"{shownRight} is \"{name}\", which is not a value of the {targetType} {leftVariableName}.";
                }
                else
                {
                    detail = $"{shownRight} is {Article(valueType)} {valueType} and {leftVariableName} is {Article(targetType)} {targetType}, which cannot be converted.";
                }
                ReportNotApplied(referenceString, leftVariableName, stateSave, liveRoot, detail);
            }
            return true;
        }

        // Arithmetic, a comparison or a literal: only Gum.Expressions evaluates it. Never silent.
        private static void ReportNeedsExpressions(string referenceString, string right, string leftVariableName, StateSave stateSave,
            GraphicalUiElement? liveRoot)
        {
            if (IsFirstReport(liveRoot, stateSave, referenceString, leftVariableName))
            {
                ReportNotApplied(referenceString, leftVariableName, stateSave, liveRoot,
                    $"{DecodeOwnerName(right)} is an expression. Add the Gum.Expressions package and call " +
                    "GumExpressionService.Initialize() to evaluate it.");
            }
        }

        // The one wording of a reference that was not applied; the caller says why in detail.
        private static void ReportNotApplied(string referenceString, string leftVariableName, StateSave stateSave,
            GraphicalUiElement? liveRoot, string detail)
        {
            object? owner = liveRoot?.Tag ?? stateSave.ParentContainer;
            string where = owner == null ? string.Empty : $" in {owner}";
            string message = $"Variable reference '{referenceString}' was not applied{where}: {detail} {leftVariableName} keeps its current value.";

            // A project loaded from files is applied as data first, then each built element applies the same rows live. A
            // live owner does not repeat the exact message the data pass already printed for that element; one with a
            // different value does.
            ElementSave? element = stateSave.ParentContainer;
            if (element != null)
            {
                HashSet<string> printed = PrintedWithoutOwner.GetOrCreateValue(element);
                lock (printed)
                {
                    if (liveRoot == null)
                    {
                        printed.Add(message);
                    }
                    else if (printed.Contains(message))
                    {
                        return;
                    }
                }
            }
            ReportDiagnostic(message);
        }

        private static string TypeNameOf(object value)
        {
            return value is int ? "int"
                : value is float ? "float"
                : value is double ? "double"
                : value is string ? "string"
                : value is bool ? "bool"
                : value.GetType().Name;
        }

        // True when truncating the value gives an int without overflowing; shared with Gum.Expressions' CastTo (#6456). Both
        // bounds are exclusive (2^31 and -2^31 - 1) so a fraction such as -2147483648.5 still truncates to int.MinValue. NaN
        // fails both comparisons. A float widens to a double exactly, so one overload serves both.
        internal static bool IsInIntRange(double value) => value > -2147483649.0 && value < 2147483648.0;

        // True for what the plain lookup reads by name: a variable path such as Other.Width or Components/Styles.Red,
        // or a reserved global:: name. Anything else (an operator, a literal, a call) needs Gum.Expressions.
        private static bool IsPlainPath(string right)
        {
            if (right.Length == 0 || !(char.IsLetter(right[0]) || right[0] == '_'))
            {
                return false;
            }
            for (int i = 1; i < right.Length; i++)
            {
                char c = right[i];
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == '/' || c == ':'))
                {
                    return false;
                }
            }
            int lastSlash = right.LastIndexOf('/');
            if (lastSlash < 0)
            {
                return true;
            }
            System.Text.RegularExpressions.Match elementPath = VariableReferenceGraph.ElementPath.Match(right);
            return elementPath.Success && elementPath.Index == 0 && lastSlash < elementPath.Length;
        }

        // True for an existing element's name with its Components/, Screens/ or Standards/ left out (Folder/Button.Width). The
        // package cannot read that either, so it stays silent like any missing variable.
        private static bool NamesElementWithoutFolder(string right)
        {
            int slash = right.LastIndexOf('/');
            int dot = slash < 0 ? -1 : right.IndexOf('.', slash);
            return dot > 0 && ObjectFinder.Self.GetElementSave(right.Substring(0, dot)) != null;
        }

        // True when only Gum.Expressions can give the right side a value: after any leading negations it is not a plain
        // path, and without negations it is not a plain path plus or minus a number either. Without the package such a
        // row never applies (TryReadReference reports it), so live updates skip it.
        internal static bool NeedsExpressions(string right)
        {
            int index = 0;
            while (index < right.Length && (right[index] == '!' || char.IsWhiteSpace(right[index])))
            {
                index++;
            }
            // The plain path first, so a row without a constant pays nothing for the constant's parse.
            return !IsPlainPath(index == 0 ? right : right.Substring(index))
                && !(index == 0 && TryParsePlainConstant(right, out _, out _));
        }

        internal enum PlainConstantKind { Int, Float, Double }

        // The operator and number of a row that applies one of them to a plain read, see TryParsePlainConstant.
        internal readonly struct PlainArithmetic
        {
            public PlainArithmetic(char op, double number, PlainConstantKind kind)
            {
                Operator = op;
                Number = number;
                Kind = kind;
            }

            /// <summary>'+', '-', '*' or '/'.</summary>
            public char Operator { get; }
            /// <summary>The unsigned number the row writes, as parsed.</summary>
            public double Number { get; }
            public PlainConstantKind Kind { get; }
        }

        // The one arithmetic Gum applies without Gum.Expressions: a plain path, one of + - * /, then an unsigned number
        // written as an int (50), a decimal with digits on both sides of a '.' (0.5, a double in C#), or either ending in
        // f (a float), as in "GraphicalUiElement.CanvasHeight - 50". Called once per row (graph build and the first live
        // apply), never per update.
        internal static bool TryParsePlainConstant(string right, out string read, out PlainArithmetic arithmetic)
        {
            read = string.Empty;
            arithmetic = default;
            int pathEnd = 0;
            // A '/' followed by a name may be an element path (Components/Styles.Width), which IsPlainPath checks below.
            while (pathEnd < right.Length && (char.IsLetterOrDigit(right[pathEnd]) || right[pathEnd] == '_'
                || right[pathEnd] == '.' || right[pathEnd] == ':'
                || (right[pathEnd] == '/' && pathEnd + 1 < right.Length && (char.IsLetter(right[pathEnd + 1]) || right[pathEnd + 1] == '_'))))
            {
                pathEnd++;
            }
            int index = pathEnd;
            while (index < right.Length && (right[index] == ' ' || right[index] == '\t'))
            {
                index++;
            }
            if (pathEnd == 0 || index >= right.Length
                || (right[index] != '+' && right[index] != '-' && right[index] != '*' && right[index] != '/'))
            {
                return false;
            }
            char op = right[index];
            index++;
            while (index < right.Length && (right[index] == ' ' || right[index] == '\t'))
            {
                index++;
            }
            int numberStart = index;
            int end = right.Length;
            bool isFloatLiteral = end > numberStart && (right[end - 1] == 'f' || right[end - 1] == 'F');
            if (isFloatLiteral)
            {
                end--;
            }
            if (end == numberStart)
            {
                return false;
            }
            int dot = -1;
            for (int i = numberStart; i < end; i++)
            {
                if (right[i] == '.' && dot < 0 && i > numberStart && i < end - 1)
                {
                    dot = i;
                }
                else if (right[i] < '0' || right[i] > '9')
                {
                    return false;
                }
            }
            string path = right.Substring(0, pathEnd);
            if (!IsPlainPath(path))
            {
                return false;
            }
            string number = right.Substring(numberStart, end - numberStart);
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            double parsed;
            PlainConstantKind kind;
            if (isFloatLiteral)
            {
                parsed = float.Parse(number, System.Globalization.NumberStyles.AllowDecimalPoint, invariant);
                kind = PlainConstantKind.Float;
            }
            else if (dot < 0)
            {
                // An int literal beyond int is a uint or long in C#; only Gum.Expressions follows that.
                if (!int.TryParse(number, System.Globalization.NumberStyles.None, invariant, out int whole))
                {
                    return false;
                }
                parsed = whole;
                kind = PlainConstantKind.Int;
            }
            else
            {
                parsed = double.Parse(number, System.Globalization.NumberStyles.AllowDecimalPoint, invariant);
                kind = PlainConstantKind.Double;
            }
            read = path;
            arithmetic = new PlainArithmetic(op, parsed, kind);
            return true;
        }

        // What Gum.Expressions (C#) gives for value (op) number, in the value's own type, or null when only the package
        // can compute it: a read that is no number, or an int read with a float or double number (a float or double in
        // C#). dividesByZero is set for what the package reports as dividing by zero: an int divided by 0, or a float or
        // double division whose result is NaN or infinite. A float read with an int or float number is float arithmetic;
        // with a double number C# computes in double and the package casts the result back to float.
        internal static object? ApplyPlainConstant(object value, PlainArithmetic arithmetic, out bool dividesByZero)
        {
            dividesByZero = false;
            double number = arithmetic.Number;
            switch (value)
            {
                case float single:
                    if (arithmetic.Kind == PlainConstantKind.Double)
                    {
                        double wide = Compute(single, number, arithmetic.Operator);
                        dividesByZero = arithmetic.Operator == '/' && !double.IsFinite(wide);
                        return dividesByZero ? null : (float)wide;
                    }
                    float narrow = Compute(single, (float)number, arithmetic.Operator);
                    dividesByZero = arithmetic.Operator == '/' && !float.IsFinite(narrow);
                    return dividesByZero ? null : narrow;
                case double precise:
                    double result = Compute(precise, number, arithmetic.Operator);
                    dividesByZero = arithmetic.Operator == '/' && !double.IsFinite(result);
                    return dividesByZero ? null : result;
                case int whole when arithmetic.Kind == PlainConstantKind.Int:
                    int divisor = (int)number;
                    if (arithmetic.Operator == '/' && divisor == 0)
                    {
                        dividesByZero = true;
                        return null;
                    }
                    return arithmetic.Operator switch
                    {
                        '+' => unchecked(whole + divisor),
                        '-' => unchecked(whole - divisor),
                        '*' => unchecked(whole * divisor),
                        _ => whole / divisor
                    };
                default:
                    return null;
            }
        }

        private static float Compute(float left, float right, char op) => op switch
        {
            '+' => left + right,
            '-' => left - right,
            '*' => left * right,
            _ => left / right
        };

        private static double Compute(double left, double right, char op) => op switch
        {
            '+' => left + right,
            '-' => left - right,
            '*' => left * right,
            _ => left / right
        };

        private static bool IsNegation(string right)
        {
            int index = 0;
            while (index < right.Length && char.IsWhiteSpace(right[index]))
            {
                index++;
            }
            return index < right.Length && right[index] == '!';
        }

        // Without Gum.Expressions nothing converts the right side's value, so a value of another type reaches the
        // variable's setter as is and throws (or, into a string, silently blanks it). Compares the declared types, because
        // a live read can hand a float to an int variable (FontSize) that creation would reject. A mismatch keeps the
        // variable's value and is reported once per broken row (see IsFirstReport). What the setters already take stays:
        // a FontSize takes an int or a float, and an enum takes an int.
        private static bool ReportedMismatch(string referenceString, string right, string left, string leftVariableName,
            string? leftSideType, string? sourceType, object? value, VariableSave? leftVariableOnState, InstanceSave? instanceLeft,
            StateSave stateSave, GraphicalUiElement? liveRoot)
        {
            if (value == null || leftSideType == null)
            {
                return false;
            }

            // The common case, a valid row, must not allocate: compare in place and only build strings for an error.
            string? valueType = sourceType;
            if (string.IsNullOrEmpty(valueType))
            {
                valueType = TypeNameOf(value);
            }
            if (SameBaseType(valueType, leftSideType))
            {
                return false;
            }

            string targetType = StripNullable(leftSideType);
            valueType = StripNullable(valueType);

            bool targetIsEnum = false;
            if (IsPrimitiveTypeName(targetType))
            {
                if (left == "FontSize" && (valueType == "int" || valueType == "float"))
                {
                    return false;
                }
            }
            else
            {
                // A state name or a type this does not know is left to the setter. Only an enum is judged.
                VariableSave? rootVariable = leftVariableOnState ?? GetRootVariable(leftVariableName, instanceLeft, stateSave);
                targetIsEnum = (leftVariableOnState?.Value ?? rootVariable?.Value) is Enum;
                if (!targetIsEnum || valueType == "int")
                {
                    return false;
                }
            }

            if (IsFirstReport(liveRoot, stateSave, referenceString, leftVariableName))
            {
                bool expressionsConverts = (IsNumericTypeName(valueType) && IsNumericTypeName(targetType))
                    || targetType == "string"
                    || (targetIsEnum && valueType == "string");
                string reason = expressionsConverts
                    ? ". Add the Gum.Expressions package and call GumExpressionService.Initialize() to convert between them."
                    : ", which cannot be converted.";
                ReportNotApplied(referenceString, leftVariableName, stateSave, liveRoot,
                    $"{DecodeOwnerName(right)} is {Article(valueType)} {valueType} and {leftVariableName} is {Article(targetType)} {targetType}{reason}");
            }
            return true;
        }

        private static bool SameBaseType(string first, string second)
        {
            int firstLength = first.Length > 0 && first[first.Length - 1] == '?' ? first.Length - 1 : first.Length;
            int secondLength = second.Length > 0 && second[second.Length - 1] == '?' ? second.Length - 1 : second.Length;
            if (firstLength == secondLength)
            {
                return string.CompareOrdinal(first, 0, second, 0, firstLength) == 0;
            }
            // An enum can be stored with or without its namespace (Gum.Forms.Controls.Orientation).
            return firstLength > secondLength
                ? IsQualifiedForm(first, firstLength, second, secondLength)
                : IsQualifiedForm(second, secondLength, first, firstLength);
        }

        private static bool IsQualifiedForm(string qualified, int qualifiedLength, string name, int nameLength)
        {
            int start = qualifiedLength - nameLength;
            return nameLength > 0 && qualified[start - 1] == '.' && string.CompareOrdinal(qualified, start, name, 0, nameLength) == 0;
        }

        private static string StripNullable(string type) => type.TrimEnd('?');

        private static bool IsPrimitiveTypeName(string type) =>
            type == "int" || type == "float" || type == "double" || type == "string" || type == "bool";

        private static string Article(string typeName) => "AEIOUaeiou".IndexOf(typeName[0]) >= 0 ? "an" : "a";

        // A broken row is evaluated again every time a variable it reads changes, which can be every frame. Each owner
        // (the live element, or with none the element the state belongs to) reports a given row once: a new owner reports
        // again, and ApplyAllVariableReferences starts over. The check sits here, in front of the shared error channel,
        // so other users of PropertyAssignmentError are unaffected.
        private static readonly ConditionalWeakTable<GraphicalUiElement, HashSet<(string Line, string Variable)>> ReportedByOwner =
            new ConditionalWeakTable<GraphicalUiElement, HashSet<(string Line, string Variable)>>();

        private static readonly HashSet<(string Owner, string Line, string Variable)> ReportedWithoutOwner =
            new HashSet<(string Owner, string Line, string Variable)>();

        // The messages the owner-less (data) reports printed, per element. A reloaded project has new elements, so it
        // reports again.
        private static readonly ConditionalWeakTable<ElementSave, HashSet<string>> PrintedWithoutOwner =
            new ConditionalWeakTable<ElementSave, HashSet<string>>();

        // Set by each platform's SystemManagers to CustomSetPropertyOnRenderable.RaisePropertyAssignmentError, which
        // writes the [Gum] line to Console.Error and raises PropertyAssignmentError. GumRuntime sits below that class.
        internal static Action<string>? ReportPropertyAssignmentError;

        // Above zero while a caller applies references only to read the result and roll it back (FontReferenceCollector).
        // Such a read reports nothing and records nothing, so the real apply still reports.
        [ThreadStatic]
        internal static int QuietReadDepth;

        private static bool IsFirstReport(GraphicalUiElement? liveRoot, StateSave stateSave, string referenceString, string variableName)
        {
            if (QuietReadDepth > 0)
            {
                return false;
            }
            if (liveRoot != null)
            {
                return IsFirstReport(liveRoot, referenceString, variableName);
            }

            lock (ReportedWithoutOwner)
            {
                return ReportedWithoutOwner.Add((stateSave.ParentContainer?.Name ?? string.Empty, referenceString, variableName));
            }
        }

        // Also used by a platform that reports a value it cannot apply on every font or layout update (Skia's .fnt
        // CustomFontFile), so an element reports a given line once.
        internal static bool IsFirstReport(GraphicalUiElement owner, string line, string variableName)
        {
            HashSet<(string Line, string Variable)> reported = ReportedByOwner.GetOrCreateValue(owner);
            lock (reported)
            {
                return reported.Add((line, variableName));
            }
        }

        // The [Gum] diagnostic channel for code below the platform dispatcher: variable references, circular
        // instances, hot reload and binding paths all report through it.
        internal static void ReportDiagnostic(string message)
        {
            if (ReportPropertyAssignmentError != null)
            {
                ReportPropertyAssignmentError(message);
            }
            else
            {
                RaisePropertyAssignmentError(null, message);
            }
        }

        // Every platform's CustomSetPropertyOnRenderable.RaisePropertyAssignmentError raises its event through this, so
        // a project that never subscribes still sees the [Gum] line, and a subscriber that throws never breaks the
        // caller that is reporting.
        internal static void RaisePropertyAssignmentError(Action<string>? subscribers, string message)
        {
            Console.Error.WriteLine($"[Gum] {message}");
            try
            {
                subscribers?.Invoke(message);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Console.Error.WriteLine($"[Gum] A PropertyAssignmentError subscriber threw while reporting '{message}': {exception}");
            }
        }
#nullable restore

        private static object? GetRightSideValue(StateSave stateSave, string right, string? leftSideType, GraphicalUiElement? liveRoot = null)
        {
            if(CustomEvaluateExpression != null)
            {
                return CustomEvaluateExpression(stateSave, right, leftSideType, liveRoot);
            }
            else if (IsNegation(right))
            {
                // Without the package a ! goes before a plain path; before anything longer (!A && B) it needs the package.
                return !NeedsExpressions(right) && GetRightSideValue(stateSave, right.TrimStart().Substring(1).Trim(), leftSideType, liveRoot) is bool value
                    ? !value
                    : null;
            }
            else
            {
                if (TryParsePlainConstant(right, out string constantRead, out PlainArithmetic arithmetic))
                {
                    object? read = ReadPlainReference(stateSave, constantRead, liveRoot, findSourceType: false, out _);
                    return read == null ? null : ApplyPlainConstant(read, arithmetic, out _);
                }
                return ReadPlainReference(stateSave, right, liveRoot, findSourceType: false, out _);
            }
        }

        // The lookup used without Gum.Expressions: the right side is a dotted variable name, or a name read from the running
        // game (LiveReferenceNames) through liveRoot, the live element of stateSave. sourceType, when asked for, is the
        // declared type of what was read (null when it cannot be found).
#nullable enable
        private static object? ReadPlainReference(StateSave stateSave, string right, GraphicalUiElement? liveRoot, bool findSourceType, out string? sourceType)
        {
            sourceType = null;

            // assume the owner of the right-side is the StateSave that was passed in...
            var ownerOfRightSideVariable = stateSave;
            right = DecodeOwnerName(right);

            // Read the same way, and in the same order, as Gum.Expressions reads them (EvaluatedSyntax).
            if (LiveReferenceNames.TryResolveLocalizationValue(right, out object? liveValue))
            {
                sourceType = "int";
                return liveValue;
            }
            if (LiveReferenceNames.TryResolveCanvasValue(right, out liveValue))
            {
                sourceType = "float";
                return liveValue;
            }
            // An element path (Components/Other.AbsoluteX) names another element, which liveRoot does not show.
            bool readsThisElement = right.IndexOf('/') < 0;
            if (readsThisElement && LiveReferenceNames.TryResolveAbsoluteValue(liveRoot, right, out liveValue))
            {
                sourceType = "float";
                return liveValue;
            }
            if (readsThisElement && LiveReferenceNames.TryResolveParentValue(liveRoot, right, out liveValue))
            {
                // Judged by the value's own type (ReportedMismatch).
                return liveValue;
            }
            if (readsThisElement && LiveReferenceNames.TryResolveTextureValue(liveRoot, stateSave, right, out liveValue))
            {
                // Judged by the value's own type (ReportedMismatch).
                return liveValue;
            }
            if (readsThisElement && LiveReferenceNames.TryResolveInstanceName(stateSave, right, out liveValue))
            {
                sourceType = "string";
                return liveValue;
            }
            // ...but call this to change that in case the right-side is a variable belonging to some other component
            GetRightSideAndState(ref right, ref ownerOfRightSideVariable);

            // A read of the element's own variables through its qualified name still reads the state
            // being evaluated, which may hold values newer than the saved ones (live re-evaluation).
            if (ownerOfRightSideVariable != stateSave
                && ownerOfRightSideVariable.ParentContainer == stateSave.ParentContainer)
            {
                ownerOfRightSideVariable = stateSave;
            }

            // What new RecursiveVariableFinder(state).GetValue reads, without the finder.
            var value = ownerOfRightSideVariable.GetValueRecursive(right);
            // An authored Index variable wins over the position.
            if (value == null && readsThisElement && LiveReferenceNames.TryResolveSiblingIndex(liveRoot, stateSave, right, out liveValue))
            {
                sourceType = "int";
                return liveValue;
            }
            if (findSourceType && value != null)
            {
                sourceType = FindSourceType(ownerOfRightSideVariable, right);
            }
            return value;
        }

        // The declared type of the variable a reference reads. Live re-evaluation seeds its state with untyped
        // values, so the type comes from the element's own definition. That lookup allocates, and a live update runs
        // it for every row every time a variable changes, so each element remembers what it found.
        private static readonly ConditionalWeakTable<ElementSave, Dictionary<string, string?>> SourceTypesByElement =
            new ConditionalWeakTable<ElementSave, Dictionary<string, string?>>();

        private static string? FindSourceType(StateSave owner, string variableName)
        {
            ElementSave? element = owner.ParentContainer;
            if (element == null)
            {
                string? authoredType = new RecursiveVariableFinder(owner).GetVariable(variableName)?.Type;
                return string.IsNullOrEmpty(authoredType) ? null : VariableSave.GetSimpleTypeName(authoredType);
            }

            Dictionary<string, string?> cache = SourceTypesByElement.GetOrCreateValue(element);
            lock (cache)
            {
                if (cache.TryGetValue(variableName, out string? cached))
                {
                    return cached;
                }
            }

            string? type = ObjectFinder.Self.GetRootVariable(variableName, element)?.Type;
            if (string.IsNullOrEmpty(type))
            {
                type = new RecursiveVariableFinder(owner).GetVariable(variableName)?.Type;
            }
            type = string.IsNullOrEmpty(type) ? null : VariableSave.GetSimpleTypeName(type);
            lock (cache)
            {
                cache[variableName] = type;
            }
            return type;
        }
#nullable restore

        /// <summary>
        /// Read-only counterpart to <see cref="GetRightSideValue"/>: enumerates every value the
        /// right side could resolve to (all ternary branches) instead of applying just the one
        /// selected by the condition's current value. Falls back to a single-item sequence
        /// wrapping <see cref="GetRightSideValue"/> when <see cref="CustomEvaluateExpressionAllBranches"/>
        /// is unset (no Roslyn evaluator wired up).
        /// </summary>
        private static IEnumerable<object> GetAllRightSideValues(StateSave stateSave, string right, string? leftSideType, GraphicalUiElement? liveRoot = null)
        {
            if (CustomEvaluateExpressionAllBranches != null)
            {
                foreach (var value in CustomEvaluateExpressionAllBranches(stateSave, right, leftSideType, liveRoot))
                {
                    yield return value;
                }
            }
            else
            {
                var value = GetRightSideValue(stateSave, right, leftSideType, liveRoot);
                if (value != null)
                {
                    yield return value;
                }
            }
        }

        /// <summary>
        /// Parses a single <c>VariableReferences</c> row (e.g.
        /// <c>Font = IsLocaleZh ? "NotoSansCJK" : "Arial"</c>) and returns the qualified left-hand
        /// variable name plus every value its right side could resolve to (all ternary branches).
        /// Read-only counterpart to <see cref="ApplyVariableReferencesOnSpecificOwner(InstanceSave, string, StateSave, GraphicalUiElement)"/>
        /// for callers that need every possible value rather than applying just one - namely font
        /// bulk-generation (see issue #4042). Returns null for a comment row or a malformed
        /// (non "Left = Right") reference string.
        /// </summary>
        public static (string VariableName, IEnumerable<object> Values)? GetAllVariableReferenceBranches(InstanceSave? instanceLeft, string referenceString, StateSave stateSave, GraphicalUiElement? liveRoot = null)
        {
            if (referenceString.StartsWith("//"))
            {
                return null;
            }

            var split = referenceString
                .Split(equalsArray, 2, StringSplitOptions.RemoveEmptyEntries)
                .Select(item => item.Trim()).ToArray();

            if (split.Length != 2)
            {
                return null;
            }

            var left = split[0];
            var leftVariableName = instanceLeft == null ? left : instanceLeft.Name + "." + left;

            var variableOnState = stateSave.Variables.FirstOrDefault(item => item.Name == leftVariableName);
            string? leftSideType = GetLeftSideType(variableOnState, leftVariableName, instanceLeft, stateSave);

            string tokenResolved = split[1];
            if (!TryResolveDesignTokens(ref tokenResolved))
            {
                return null;
            }
            var right = ResolveOwnerPrefix(tokenResolved, instanceLeft?.Name, GetReferencableInstanceNames(stateSave.ParentContainer));
            var values = GetAllRightSideValues(stateSave, right, GetCastType(leftSideType, leftVariableName, instanceLeft, stateSave), liveRoot).ToList();

            return (leftVariableName, values);
        }

        public static void GetRightSideAndState(ref string right, ref StateSave stateSave)
        {
            var isExternalElement = right.Contains("/");

            if (isExternalElement)
            {
                var firstDot = right.IndexOf('.');
                if (firstDot < 0)
                {
                    // A division such as "10 / 2", or an element path naming no variable: nothing to look up.
                    return;
                }

                ElementSave? element = GetElementByQualifiedName(right.Substring(0, firstDot));
                if (element != null)
                {
                    stateSave = GetRightSide(ref right, firstDot, element);
                }
            }
        }

        /// <summary>
        /// The element a reference's element segment, such as <c>Components/Styles</c>, names, found the way
        /// rows are evaluated (through <see cref="ObjectFinder"/>), or null.
        /// </summary>
        internal static ElementSave? GetElementByQualifiedName(string qualifiedElementName)
        {
            if (TryStripPrefix(qualifiedElementName, ElementReference.ComponentSubfolder, out var componentName))
            {
                return ObjectFinder.Self.GetComponent(componentName);
            }
            if (TryStripPrefix(qualifiedElementName, ElementReference.ScreenSubfolder, out var screenName))
            {
                return ObjectFinder.Self.GetScreen(screenName);
            }
            if (TryStripPrefix(qualifiedElementName, ElementReference.StandardSubfolder, out var standardName))
            {
                return ObjectFinder.Self.GetStandardElement(standardName);
            }
            return null;
        }

        private static bool TryStripPrefix(string qualifiedElementName, string subfolder, out string elementName)
        {
            var prefix = subfolder + "/";
            if (qualifiedElementName.StartsWith(prefix))
            {
                elementName = qualifiedElementName.Substring(prefix.Length);
                return true;
            }
            elementName = string.Empty;
            return false;
        }

        private static StateSave GetRightSide(ref string right, int firstDot, ElementSave element)
        {
            StateSave stateSave = element.DefaultState!;
            right = right.Substring(firstDot + 1);

            if (right.Contains("."))
            {
                var dotAfterInstance = right.IndexOf(".");
                var instanceName = right.Substring(0, dotAfterInstance);
                var instance = element.GetInstance(instanceName);

                if(instance != null)
                {
                    // we found the variable on the instance
                    // do nothing to right, it's got what we need there already
                }
                else
                {
                    GetRightSideAndState(ref right, ref stateSave);
                }
            }

            return stateSave;
        }

        public static void SetGraphicalUiElement(this ElementSave elementSave, GraphicalUiElement toReturn, ISystemManagers systemManagers)
        {
#if FULL_DIAGNOSTICS
            if (elementSave == null)
            {
                throw new ArgumentNullException(nameof(elementSave), "elementSave parameter is required");
            }
            if(elementSave.DefaultState == null)
            {
                throw new ArgumentException($"The element {elementSave} must have a DefaultState set.");
            }
#endif
            // Issue #4665: this method recurses into itself for every child instance (via
            // CreateChildrenRecursively below), and building a tree of any size sets every
            // variable on every element - including font properties, and anything a stacking/
            // auto-sized parent must re-layout for - one at a time, fully unsuspended. Wrap the
            // whole build in the same suspend/resume WireframeObjectManager.RefreshAll already
            // uses when the tool builds a GraphicalUiElement tree, so a whole tree's worth of
            // font realization and layout recalculation batches into a single pass instead of
            // once per property/child. Only the outermost call (not already suspended) toggles
            // the flag and flushes, matching ApplyState's own reentrancy-safety.
            bool wasSuspended = GraphicalUiElement.IsAllLayoutSuspended;
            if (!wasSuspended)
            {
                GraphicalUiElement.IsAllLayoutSuspended = true;
            }

            // The flag is thread-wide, so it must be cleared even when the build throws (a component
            // constructor, a custom variable setter). Otherwise every later build on this thread
            // skips its own layout flush and no layout is applied again (#6066).
            GraphicalUiElement.BuildDepth++;
            try
            {
                // We need to set categories and states first since those are used below;
                toReturn.AddStatesAndCategoriesRecursivelyToGue(elementSave);

                if (toReturn.RenderableComponent == null)
                {
                    // This could have already been created by the type that is instantiated, so don't do this to double-create
                    toReturn.CreateGraphicalComponent(elementSave, systemManagers);
                }

                toReturn.AddExposedVariablesRecursively(elementSave);

                toReturn.CreateChildrenRecursively(elementSave, systemManagers);


                toReturn.Tag = elementSave;
                toReturn.ElementSave = elementSave;

    #if !FRB
                // A screen only holds its children, so by default it must not claim the cursor over its empty
                // area (#8682). Set before the screen's own variables, so a HasEvents its file (or a base
                // screen) sets still wins, as does custom code that runs later (#8750).
                if (elementSave is ScreenSave && toReturn is InteractiveGue screenVisual)
                {
                    screenVisual.HasEvents = false;
                }
    #endif

                toReturn.SetInitialState();

                toReturn.AfterFullCreation();

                // Forms controls (e.g. RadioButton, CheckBox) apply their default IsChecked visual
                // inside AfterFullCreation, but a parent's SetInitialState can override that category
                // state afterward. Notify the root and walk its subtree so Forms controls can
                // re-assert their state. The root is included so a Forms-behavior component built
                // directly (not as an instance in a parent) still gets its own FormsProperty
                // defaults applied.
                InitialFormsPropertiesNotifier?.Invoke(toReturn, true);
                GraphicalUiElement.FormsPropertyObserver?.HandleBuilt(toReturn);
                InitialStateAppliedNotifier?.Invoke(toReturn);
                NotifyFormsControlsOfInitialStateApplied(toReturn, toReturn);
            }
            finally
            {
                GraphicalUiElement.BuildDepth--;
                if (!wasSuspended)
                {
                    GraphicalUiElement.IsAllLayoutSuspended = false;
                }
            }

            // Rows reading AbsoluteWidth and the like were applied while layout was suspended and read zero (8026).
            // Tracked by the outermost build, suspended by the caller or not, they run after every later layout (8890).
            if (GraphicalUiElement.BuildDepth == 0)
            {
                toReturn.TrackLiveLayoutReferences();
            }

            if (!wasSuspended)
            {
                toReturn.UpdateFontRecursive();
                toReturn.UpdateLayout();
            }
        }

        /// <summary>
        /// Invoked for every GraphicalUiElement after its owning element's SetInitialState has run,
        /// giving a hosting layer (like Gum.Forms) a chance to re-sync any Forms control state that
        /// was overridden by parent-level variable application. Set by <c>FormsUtilities</c>.
        /// </summary>
        public static Action<GraphicalUiElement>? InitialStateAppliedNotifier;

        /// <summary>
        /// Invoked with an element that was just built (second argument true) and with each of
        /// its own instances (false), so a hosting layer (like Gum.Forms) can apply the values the
        /// project authored for a Forms control. A descendant owned by a nested element is not
        /// passed: that element's own build already did, and doing it again would overwrite what
        /// code set on the control since. Set by <c>FormsUtilities</c>.
        /// </summary>
        public static Action<GraphicalUiElement, bool>? InitialFormsPropertiesNotifier;

        private static void NotifyFormsControlsOfInitialStateApplied(GraphicalUiElement builtElement, GraphicalUiElement element)
        {
            var notifier = InitialStateAppliedNotifier;
            var propertiesNotifier = InitialFormsPropertiesNotifier;
            IFormsPropertyObserver? observer = GraphicalUiElement.FormsPropertyObserver;
            if (notifier == null && propertiesNotifier == null && observer == null) return;

            if (element.Children != null)
            {
                foreach (var child in element.Children)
                {
                    if (child is GraphicalUiElement gueChild)
                    {
                        if (gueChild.ElementGueContainingThis == builtElement)
                        {
                            propertiesNotifier?.Invoke(gueChild, false);
                            observer?.HandleContainerBuilt(gueChild);
                        }
                        notifier?.Invoke(gueChild);
                        NotifyFormsControlsOfInitialStateApplied(builtElement, gueChild);
                    }
                }
            }
        }

        public static void CreateChildrenRecursively(GraphicalUiElement graphicalUiElement, ElementSave elementSave, ISystemManagers systemManagers)
        {
            bool isScreen = elementSave is ScreenSave;

            foreach (var instance in elementSave.Instances)
            {
                var childGue = instance.ToGraphicalUiElement(systemManagers);

                if (childGue != null)
                {
                    if (!isScreen)
                    {
                        childGue.Parent = graphicalUiElement;
                    }
                    childGue.ElementGueContainingThis = graphicalUiElement;
                }
            }
        }

        /// <summary>
        /// Clears every element-type registration: the process-wide ones and the current service's.
        /// The next <c>SystemManagers.Initialize</c> registers the standard runtimes again, so Reset
        /// followed by Initialize returns the registry to stock and drops any host registration for a
        /// standard type.
        /// </summary>
        public static void Reset()
        {
            ElementTypeRegistry.Base.Clear();
            ReadLayer?.Clear();
        }
    }

#if !FRB
    /// <summary>
    /// Cuts a standard element's default state, applied to a runtime that was just constructed, down to the
    /// variables whose value differs from what that runtime's constructor produced (#8615). The cut is computed
    /// once per standard element and runtime type, and recomputed when the state, the registered runtime types
    /// or a static value a constructor reads changes. Only <see cref="GraphicalUiElement.SetInitialState"/> uses
    /// it; every other apply of the state sets every variable.
    /// </summary>
    internal static class StandardDefaultDelta
    {
        // Tests compare builds with and without the cut.
        internal static bool IsEnabled { get; set; } = true;

        // Tests turn one invalidation off to prove a test catches its absence.
        internal static bool CheckFingerprint = true, CheckRegistrations = true, CheckConstructorInputs = true;

        [ThreadStatic]
        private static bool _probing;
        internal static bool IsProbing => _probing;

        // Screens can be built on a loading thread while the game thread builds, so every access is locked.
        private static readonly object _lock = new object();
        private static readonly Dictionary<(StandardElementSave, Type), Entry> _cache = new Dictionary<(StandardElementSave, Type), Entry>();
        private static GumProjectSave? _cachedFor;
        private static readonly Dictionary<Type, (Func<object?[]> Capture, Func<object?[], bool> Matches)> _constructorInputs =
            new Dictionary<Type, (Func<object?[]>, Func<object?[], bool>)>();

        internal static int DeltaApplies;
        // Tests that read ComputeLog turn this on; while it is off, Compute builds no log strings.
        internal static bool IsComputeLogEnabled;
        internal static readonly List<string> ComputeLog = new List<string>();

        // Setting these does more than store a value a getter returns: it translates (Text), parses BBCode,
        // loads a font, texture, shader or animation, or creates a render target. They are always applied.
        private static readonly HashSet<string> AlwaysApplied = new HashSet<string>
        {
            "Text", "TextNoTranslate",
            "SourceFile", "SourceShaderFile", "ShaderParameters", "IsRenderTarget",
            "CurrentChainName", "Current Chain Name", "Animate",
        };

        // On Text, every font input reloads the font (CustomSetPropertyOnRenderable.TrySetPropertyOnText).
        private static readonly HashSet<string> AlwaysAppliedOnText = new HashSet<string>
        {
            "Font", "FontSize", "IsBold", "IsItalic", "UseCustomFont", "CustomFontFile", "UseFontSmoothing",
            "OutlineThickness", "FontScale", "Font Scale", "LineHeightMultiplier", "HasDropshadow",
            "DropshadowAlpha", "DropshadowRed", "DropshadowGreen", "DropshadowBlue", "DropshadowBlur",
            "DropshadowOffsetX", "DropshadowOffsetY", "Typeface",
        };

        internal static bool IsAlwaysApplied(string? standardName, string variableName) =>
            AlwaysApplied.Contains(variableName) || (standardName == "Text" && AlwaysAppliedOnText.Contains(variableName));

        /// <summary>
        /// Declares the static values <paramref name="runtimeType"/>'s constructor reads (TextRuntime.DefaultFont, ...).
        /// A cut computed for that type is recomputed once <paramref name="matches"/> says the captured values changed.
        /// </summary>
        internal static void RegisterConstructorInputs(Type runtimeType, Func<object?[]> capture, Func<object?[], bool> matches)
        {
            lock (_lock)
            {
                _constructorInputs[runtimeType] = (capture, matches);
            }
        }

        internal static bool WatchesConstructorInputsOf(Type runtimeType)
        {
            lock (_lock)
            {
                for (Type? t = runtimeType; t != null; t = t.BaseType)
                {
                    if (_constructorInputs.ContainsKey(t))
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        internal static void Invalidate()
        {
            lock (_lock)
            {
                _cache.Clear();
                _cachedFor = null;
            }
        }

        private sealed class Entry
        {
            public StateSave? Delta;
            public VariableSave[] Variables = Array.Empty<VariableSave>();
            public object?[] Values = Array.Empty<object?>();
            public string?[] Names = Array.Empty<string?>();
            public bool[] SetsValue = Array.Empty<bool>();
            public string?[] ExposedAs = Array.Empty<string?>();
            public VariableListSave[] Lists = Array.Empty<VariableListSave>();
            public int RegistrationVersion;
            public object? RegistrationLayer;
            public object?[]? InputsAtProbe;
            public Func<object?[], bool>? InputsMatch;

            // Compares the state's own objects by reference: an edit replaces a variable's Value (or the variable),
            // so any edit, by the tool or by game code, is seen without a notification.
            public bool IsCurrent(StateSave state)
            {
                if (CheckRegistrations && (RegistrationVersion != ElementTypeRegistry.Version ||
                    !ReferenceEquals(RegistrationLayer, GumContext.Current?.ElementTypes)))
                {
                    return false;
                }
                if (CheckConstructorInputs && InputsMatch != null && !InputsMatch(InputsAtProbe!))
                {
                    return false;
                }
                if (!CheckFingerprint)
                {
                    return true;
                }
                List<VariableSave> variables = state.Variables;
                if (variables.Count != Variables.Length || state.VariableLists.Count != Lists.Length)
                {
                    return false;
                }
                for (int i = 0; i < Variables.Length; i++)
                {
                    VariableSave variable = variables[i];
                    if (!ReferenceEquals(variable, Variables[i]) || !ReferenceEquals(variable.Value, Values[i]) ||
                        !ReferenceEquals(variable.Name, Names[i]) || variable.SetsValue != SetsValue[i] ||
                        !ReferenceEquals(variable.ExposedAsName, ExposedAs[i]))
                    {
                        return false;
                    }
                }
                for (int i = 0; i < Lists.Length; i++)
                {
                    if (!ReferenceEquals(state.VariableLists[i], Lists[i]))
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        /// <summary>
        /// The state to apply in place of <paramref name="state"/> to a just-constructed <paramref name="runtime"/>,
        /// or null to apply the whole state.
        /// </summary>
        internal static StateSave? TryGetDelta(StandardElementSave element, StateSave state, GraphicalUiElement runtime)
        {
            if (!IsEnabled || state != element.DefaultState)
            {
                return null;
            }
            lock (_lock)
            {
                // A project load or hot reload brings new element objects; the old entries are dropped with it.
                GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
                if (!ReferenceEquals(project, _cachedFor))
                {
                    _cache.Clear();
                    _cachedFor = project;
                }
                var key = (element, runtime.GetType());
                if (!_cache.TryGetValue(key, out Entry? entry) || !entry.IsCurrent(state))
                {
                    entry = Compute(element, state, runtime.GetType());
                    _cache[key] = entry;
                }
                if (entry.Delta != null)
                {
                    DeltaApplies++;
                }
                return entry.Delta;
            }
        }

        private static Entry Compute(StandardElementSave element, StateSave state, Type runtimeType)
        {
            var entry = new Entry
            {
                Variables = state.Variables.ToArray(),
                Lists = state.VariableLists.ToArray(),
                RegistrationVersion = ElementTypeRegistry.Version,
                RegistrationLayer = GumContext.Current?.ElementTypes,
            };
            entry.Values = entry.Variables.Select(v => v.Value).ToArray();
            entry.Names = entry.Variables.Select(v => v.Name).ToArray();
            entry.SetsValue = entry.Variables.Select(v => v.SetsValue).ToArray();
            entry.ExposedAs = entry.Variables.Select(v => v.ExposedAsName).ToArray();

            for (Type? t = runtimeType; t != null && entry.InputsMatch == null; t = t.BaseType)
            {
                if (_constructorInputs.TryGetValue(t, out var inputs))
                {
                    entry.InputsAtProbe = inputs.Capture();
                    entry.InputsMatch = inputs.Matches;
                }
            }

            List<GraphicalUiElement> probes = GetProbes(element, runtimeType);
            if (probes.Count == 0)
            {
                if (IsComputeLogEnabled)
                {
                    ComputeLog.Add($"{element.Name}/{runtimeType.FullName}: not eligible, whole state applies");
                }
                return entry;
            }

            var delta = new StateSave
            {
                Name = state.Name,
                ParentContainer = state.ParentContainer,
            };
            bool isText = element.Name == "Text";
            var snapshots = new ProbeSnapshot[probes.Count];
            for (int i = 0; i < snapshots.Length; i++)
            {
                snapshots[i] = new ProbeSnapshot();
            }
            int dropped = 0;
            foreach (VariableSave variable in state.Variables)
            {
                if (!variable.IsAppliedWhenStateApplies(state))
                {
                    continue; // ApplyState skips these too
                }
                if (IsChangeToProbes(variable, probes, snapshots, isText))
                {
                    delta.Variables.Add(variable);
                    ApplyToProbes(variable, probes, snapshots, isText);
                }
                else
                {
                    dropped++;
                }
            }
            delta.VariableLists.AddRange(state.VariableLists);
            entry.Delta = delta;
            if (IsComputeLogEnabled)
            {
                ComputeLog.Add($"{element.Name}/{runtimeType.FullName}: kept={delta.Variables.Count} dropped={dropped} lists={delta.VariableLists.Count} [{string.Join(",", delta.Variables.Select(v => v.Name))}]");
            }
            return entry;
        }

        // What a by-name build constructs for this standard up to SetInitialState, and what `new T()` (generated
        // code) constructs, for the registered type or a base type of it. Empty when neither describes the runtime.
        private static List<GraphicalUiElement> GetProbes(StandardElementSave element, Type runtimeType)
        {
            List<GraphicalUiElement> probes = new List<GraphicalUiElement>();
            _probing = true;
            try
            {
                GraphicalUiElement registered = ElementSaveExtensions.CreateGueForElement(element);
                Type registeredType = registered.GetType();
                if (registeredType == runtimeType)
                {
                    if (!registered.IsFullyCreated)
                    {
                        element.SetGraphicalUiElement(registered, ISystemManagers.Default);
                    }
                    probes.Add(registered);
                }
                if (runtimeType == registeredType || (registeredType.IsSubclassOf(runtimeType) &&
                    runtimeType != typeof(GraphicalUiElement) && runtimeType != typeof(InteractiveGue)))
                {
                    GraphicalUiElement? constructed = TryConstruct(runtimeType);
                    if (constructed != null)
                    {
                        probes.Add(constructed);
                    }
                    else if (runtimeType != registeredType)
                    {
                        probes.Clear();
                    }
                }
            }
            catch (Exception exception)
            {
                if (IsComputeLogEnabled)
                {
                    ComputeLog.Add($"{element.Name}/{runtimeType.Name}: probe threw {exception.GetType().Name}: {exception.Message}");
                }
                probes.Clear();
            }
            finally
            {
                _probing = false;
            }
            return probes;
        }

        private static bool IsChangeToProbes(VariableSave variable, List<GraphicalUiElement> probes, ProbeSnapshot[] snapshots, bool isText)
        {
            string name = variable.Name;
            if (!string.IsNullOrEmpty(variable.SourceObject) || !string.IsNullOrEmpty(variable.ExposedAsName) ||
                IsAlwaysApplied(isText ? "Text" : null, name))
            {
                return true;
            }
            foreach (GraphicalUiElement probe in probes)
            {
                object? held;
                try
                {
                    // A name the runtime has no member for (IsOverrideInCodeGen, a legacy variable) is applied as
                    // before, since nothing shows what its setter does.
                    if (!probe.TryGetProperty(name, out held))
                    {
                        return true;
                    }
                }
                catch
                {
                    return true;
                }
                if (!ValuesMatch(held, variable.Value))
                {
                    return true;
                }
            }
            // The getter matching is not enough: a setter can also write the renderable something other than what
            // the constructor left there (raylib's CircleRuntime.Blend stores Normal but sets the LineCircle's Blend
            // to null). So the variable is set on each probe, and it is dropped only if nothing readable changed.
            // A dropped variable left the probe as it was, so its snapshot is still the "before" of the next one.
            for (int i = 0; i < probes.Count; i++)
            {
                GraphicalUiElement probe = probes[i];
                ProbeSnapshot snapshot = snapshots[i];
                try
                {
                    if (!snapshot.IsValid)
                    {
                        snapshot.Take(probe);
                    }
                    probe.SetProperty(name, variable.Value);
                    if (!snapshot.Matches(probe))
                    {
                        snapshot.IsValid = false;
                        return true;
                    }
                }
                catch
                {
                    snapshot.IsValid = false;
                    return true;
                }
            }
            return false;
        }

        // A kept variable is set on the probes too, so each later variable is judged against what the real build
        // holds at that point. Variables whose setters load files or translate are left off the probes.
        private static void ApplyToProbes(VariableSave variable, List<GraphicalUiElement> probes, ProbeSnapshot[] snapshots, bool isText)
        {
            if (!string.IsNullOrEmpty(variable.SourceObject) || !string.IsNullOrEmpty(variable.ExposedAsName) ||
                IsAlwaysApplied(isText ? "Text" : null, variable.Name))
            {
                return;
            }
            for (int i = 0; i < probes.Count; i++)
            {
                snapshots[i].IsValid = false;
                try
                {
                    probes[i].SetProperty(variable.Name, variable.Value);
                }
                catch
                {
                    // The probe only guides later variables; a setter that throws here throws in the real build too.
                }
            }
        }

        // Every readable value-typed or string property of a probe, its renderable and the renderable's children, in
        // a fixed order, so a later read compares position by position. Each object's type and the child count are
        // recorded too, so a setter that replaces the renderable or its children counts as a change.
        private sealed class ProbeSnapshot
        {
            private readonly List<object?> _values = new List<object?>();
            private int _index;
            private bool _matches;
            public bool IsValid;

            public void Take(GraphicalUiElement probe)
            {
                _values.Clear();
                Walk(probe, record: true);
                IsValid = true;
            }

            public bool Matches(GraphicalUiElement probe)
            {
                _index = 0;
                _matches = true;
                Walk(probe, record: false);
                return _matches && _index == _values.Count;
            }

            private void Walk(GraphicalUiElement probe, bool record)
            {
                Visit(probe, record);
                if (probe.RenderableComponent is IRenderableIpso renderable)
                {
                    Visit(renderable, record);
                    int count = 0;
                    foreach (IRenderableIpso child in renderable.Children)
                    {
                        Visit(child, record);
                        count++;
                    }
                    Add(count, record);
                }
            }

            private void Visit(object target, bool record)
            {
                if (!record && !_matches)
                {
                    return;
                }
                Type type = target.GetType();
                Add(type, record);
                foreach (System.Reflection.PropertyInfo property in GetSnapshotProperties(type))
                {
                    if (!record && !_matches)
                    {
                        return;
                    }
                    object? value;
                    try
                    {
                        value = property.GetValue(target);
                    }
                    catch
                    {
                        value = "throws";
                    }
                    Add(value, record);
                }
            }

            private void Add(object? value, bool record)
            {
                if (record)
                {
                    _values.Add(value);
                }
                else if (!_matches)
                {
                    return;
                }
                else if (_index >= _values.Count || !Equals(_values[_index], value))
                {
                    _matches = false;
                }
                else
                {
                    _index++;
                }
            }
        }

        // Probes are standard runtimes and their renderables, a handful of types, so the filtered list is kept per type.
        private static readonly Dictionary<Type, System.Reflection.PropertyInfo[]> _snapshotProperties =
            new Dictionary<Type, System.Reflection.PropertyInfo[]>();

        [UnconditionalSuppressMessage("Trimming", "IL2070",
            Justification = "Reads properties of standard runtimes and their renderables; a trimmed property is one nothing reads, so it cannot show a difference.")]
        private static System.Reflection.PropertyInfo[] GetSnapshotProperties(Type type)
        {
            if (!_snapshotProperties.TryGetValue(type, out System.Reflection.PropertyInfo[]? properties))
            {
                properties = type.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                    .Where(property => property.CanRead && property.GetIndexParameters().Length == 0 &&
                        (property.PropertyType.IsValueType || property.PropertyType == typeof(string)))
                    .ToArray();
                _snapshotProperties[type] = properties;
            }
            return properties;
        }

        [UnconditionalSuppressMessage("Trimming", "IL2070",
            Justification = "Only registered standard runtime types and their bases reach here; their constructors are preserved at registration.")]
        private static GraphicalUiElement? TryConstruct(Type type)
        {
            foreach (System.Reflection.ConstructorInfo constructor in type.GetConstructors())
            {
                System.Reflection.ParameterInfo[] parameters = constructor.GetParameters();
                if (parameters.All(p => p.IsOptional))
                {
                    return (GraphicalUiElement)constructor.Invoke(parameters.Select(p => p.DefaultValue is DBNull ? null : p.DefaultValue).ToArray());
                }
            }
            return null;
        }

        // Compares by value: an enum stored as an int equals the enum member with that value, and numbers compare
        // across numeric types.
        internal static bool ValuesMatch(object? held, object? stored)
        {
            if (ElementSaveExtensions.ValueEquality(held, stored))
            {
                return true;
            }
            if (held == null || stored == null)
            {
                return false;
            }
            if (IsNumberOrEnum(held) && IsNumberOrEnum(stored))
            {
                return ToDouble(held) == ToDouble(stored);
            }
            return false;
        }

        private static bool IsNumberOrEnum(object value) => value is Enum || value is int || value is float ||
            value is double || value is long || value is short || value is byte || value is decimal;

        private static double ToDouble(object value) => value is Enum ? Convert.ToInt64(value) : Convert.ToDouble(value);
    }
#endif

}

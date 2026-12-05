using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.Wireframe;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CSharp.RuntimeBinder;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Expressions;

/// <summary>
/// Roslyn-based expression evaluator for Gum variable references.
/// Parses and evaluates right-side expressions such as "OtherInstance.Width + 10".
/// </summary>
public class EvaluatedSyntax
{
    #region Fields/Properties

    private const string DividesByZero = "divides by zero";

    /// <summary>
    /// Why the last evaluation on this thread produced no value although every name it read exists (a division by
    /// zero, an operator the operands do not support), or null. Callers clear it before evaluating.
    /// </summary>
    [ThreadStatic]
    internal static string? Failure;

    public string? EvaluatedType { get; set; }
    public SyntaxNode? SyntaxNode { get; set; }

    public object? Value { get; set; }

    #endregion

    public override string ToString()
    {
        if (SyntaxNode == null)
        {
            return "<no syntax>";
        }
        else
        {
            return $"{SyntaxNode.ToString()} = {Value}";
        }
    }

    #region Parse

    /// <summary>
    /// Evaluates a parsed right-side expression, resolving unqualified identifiers against
    /// <paramref name="stateForUnqualifiedRightSide"/>.
    /// </summary>
    /// <param name="syntaxNode">The Roslyn syntax node for the right side of an assignment.</param>
    /// <param name="stateForUnqualifiedRightSide">State used to resolve identifiers. Note that this
    /// is <b>not</b> the source of truth: <see cref="Gum.DataTypes.RecursiveVariableFinder"/> re-derives
    /// values <i>by name</i> through this state's <c>ParentContainer</c>, and <c>GetVariableRecursive</c>
    /// routes any non-default state to the owning element's <c>DefaultState</c>. Consequently an
    /// <i>empty</i> state owned by a real element still resolves that element's authored values —
    /// passing one will silently defeat a "what would this resolve to with nothing authored?"
    /// comparison. To evaluate with nothing authored, use
    /// <see cref="FromSyntaxNodeUsingDefaultsOnly"/> instead of hand-rolling a throwaway state.</param>
    /// <param name="fallback">Optional resolver consulted when a bare identifier
    /// or member-access lookup against <paramref name="stateForUnqualifiedRightSide"/>
    /// returns null. The Forms-property-promotion apply pipeline uses this to fall
    /// back to a linked behavior's <c>FormsProperty.Value</c> declarations when no
    /// state authors a value (mirrors WPF DependencyProperty default values).</param>
    /// <param name="liveRoot">Optional live, already-laid-out <see cref="GraphicalUiElement"/>
    /// used to resolve the runtime-computed <c>AbsoluteX</c>/<c>AbsoluteY</c>/<c>AbsoluteLeft</c>/
    /// <c>AbsoluteTop</c>/<c>AbsoluteRight</c>/<c>AbsoluteBottom</c>/<c>AbsoluteWidth</c>/
    /// <c>AbsoluteHeight</c> identifiers. These only exist on a live object post-layout, not on
    /// authored <see cref="StateSave"/> data, so <see cref="RecursiveVariableFinder"/> can never
    /// resolve them; when null (the default), those identifiers are simply unresolvable, same as
    /// any other unknown identifier. The instance path is resolved against <paramref
    /// name="liveRoot"/> via <see cref="GraphicalUiElement.GetGraphicalUiElementByName(string)"/>,
    /// so it is scoped to <paramref name="liveRoot"/>'s own element (does not cross into a
    /// different element for a cross-element reference).</param>
    public static EvaluatedSyntax? FromSyntaxNode(SyntaxNode syntaxNode, StateSave stateForUnqualifiedRightSide, Func<string, object?>? fallback = null, GraphicalUiElement? liveRoot = null)
    {
        return Evaluate(syntaxNode, stateForUnqualifiedRightSide, fallback, liveRoot);
    }

    /// <summary>
    /// Evaluates a parsed right-side expression as if <b>nothing were authored</b>: every identifier
    /// resolves through <paramref name="fallback"/> (e.g. a behavior's <c>FormsProperty.Value</c>
    /// defaults) rather than any real element's state. Use this to answer "what would this resolve to
    /// with nothing authored?" — for instance, to compare an authored result against the resting
    /// wireframe value and skip materializing a redundant assignment.
    /// </summary>
    /// <remarks>
    /// This exists because <see cref="FromSyntaxNode"/> cannot be made to ignore authored data simply
    /// by passing an empty state: <see cref="Gum.DataTypes.RecursiveVariableFinder"/> resolves by name
    /// through the state's <c>ParentContainer</c>, so an empty state owned by a real element leaks that
    /// element's authored values. The isolation is achieved by owning the state with a throwaway empty
    /// element (no instances, no base type) whose only state <i>is</i> its <c>DefaultState</c> — so
    /// <c>GetVariableRecursive</c> never short-circuits to a different state's authored values, finds
    /// nothing, and falls through to <paramref name="fallback"/>. The element must be a fresh throwaway
    /// (not the real one), its state must be the element's default state, and the state's
    /// <c>ParentContainer</c> must be non-null, or <c>RecursiveVariableFinder</c>/<c>GetValueRecursive</c>
    /// throw. Encapsulating all of that here keeps the constraint impossible to get subtly wrong at a
    /// call site (see issue #3082).
    /// </remarks>
    /// <param name="syntaxNode">The Roslyn syntax node for the right side of an assignment.</param>
    /// <param name="fallback">Resolver consulted for every identifier, since no state authors any value.</param>
    public static EvaluatedSyntax? FromSyntaxNodeUsingDefaultsOnly(SyntaxNode syntaxNode, Func<string, object?>? fallback)
    {
        ComponentSave restingOwner = new ComponentSave();
        StateSave restingState = new StateSave { ParentContainer = restingOwner };
        restingOwner.States.Add(restingState);
        return Evaluate(syntaxNode, restingState, fallback);
    }

    /// <summary>
    /// Enumerates every value <paramref name="syntaxNode"/> could resolve to, by evaluating
    /// <b>both</b> branches of each <see cref="ConditionalExpressionSyntax"/> instead of picking
    /// one via the condition's current value. Nested ternaries are cross-multiplied (a ternary
    /// inside a branch of another ternary yields the product of both, in evaluation order).
    /// A non-conditional expression yields its single <see cref="Evaluate"/> result, same as
    /// <see cref="FromSyntaxNode"/>. Used by font bulk-generation to pregenerate every branch of
    /// a conditional Font-affecting expression rather than only the one active at collection time
    /// (see issue #4042) - ternary detection only looks at the top-level shape of the expression
    /// (unwrapping parentheses), not inside binary/member-access operands, so e.g.
    /// <c>"prefix" + (A ? "x" : "y")</c> is not branch-enumerated.
    /// </summary>
    public static IEnumerable<EvaluatedSyntax> EnumerateAllBranches(SyntaxNode syntaxNode, StateSave stateForUnqualifiedRightSide, Func<string, object?>? fallback = null, GraphicalUiElement? liveRoot = null)
    {
        if (syntaxNode is ParenthesizedExpressionSyntax parenthesizedExpressionSyntax)
        {
            var child = parenthesizedExpressionSyntax.ChildNodes().FirstOrDefault();
            if (child != null)
            {
                foreach (var branch in EnumerateAllBranches(child, stateForUnqualifiedRightSide, fallback, liveRoot))
                {
                    yield return branch;
                }
            }
            yield break;
        }

        if (syntaxNode is ConditionalExpressionSyntax conditional)
        {
            foreach (var branch in EnumerateAllBranches(conditional.WhenTrue, stateForUnqualifiedRightSide, fallback, liveRoot))
            {
                yield return branch;
            }
            foreach (var branch in EnumerateAllBranches(conditional.WhenFalse, stateForUnqualifiedRightSide, fallback, liveRoot))
            {
                yield return branch;
            }
            yield break;
        }

        var evaluated = Evaluate(syntaxNode, stateForUnqualifiedRightSide, fallback, liveRoot);
        if (evaluated != null)
        {
            yield return evaluated;
        }
    }

    /// <summary>
    /// Describes the first invalid function call in <paramref name="syntaxNode"/> (an unsupported
    /// function name, or the wrong number of arguments), or null if every call is valid. Evaluation
    /// itself just yields no value for these, so tool-side validation uses this to say why.
    /// </summary>
    public static string? GetFunctionCallProblem(SyntaxNode syntaxNode)
    {
        foreach (var invocation in syntaxNode.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
        {
            if (!TryGetFunctionName(invocation, out string name))
            {
                return DescribeUnknownFunction(invocation);
            }

            int expected = ExpressionFunctions.GetArgumentCount(name);
            int actual = invocation.ArgumentList.Arguments.Count;
            if (expected != actual)
            {
                return $"{name} expects {expected} argument{(expected == 1 ? "" : "s")} but got {actual}";
            }
        }

        return null;
    }

    // Gum functions are plain names like Max(a, b). A qualified callee such as Math.Max is not one.
    private static bool TryGetFunctionName(InvocationExpressionSyntax invocation, out string name)
    {
        name = invocation.Expression is IdentifierNameSyntax identifier ? identifier.Identifier.ValueText : string.Empty;
        return ExpressionFunctions.IsFunction(name);
    }

    private static string DescribeUnknownFunction(InvocationExpressionSyntax invocation)
    {
        string callee = invocation.Expression.ToString();
        string supported = $"Supported functions: {string.Join(", ", ExpressionFunctions.Names)}";

        if (invocation.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "Math" } } memberAccess
            && ExpressionFunctions.IsFunction(memberAccess.Name.Identifier.ValueText))
        {
            string bareName = memberAccess.Name.Identifier.ValueText;
            return $"Unknown function '{callee}'. Gum functions have no Math. prefix, write {bareName}(...). {supported}";
        }

        return $"Unknown function '{callee}'. {supported}";
    }

    /// <summary>
    /// True if <paramref name="identifier"/> is the name being called in a function call such as the
    /// <c>Sin</c> in <c>Sin(Angle)</c>, rather than a variable. Code that rewrites or collects the
    /// variables an expression reads must skip these.
    /// </summary>
    public static bool IsFunctionName(IdentifierNameSyntax identifier) =>
        identifier.Parent is InvocationExpressionSyntax invocation && invocation.Expression == identifier;

    private static EvaluatedSyntax? Evaluate(SyntaxNode syntaxNode, StateSave stateForUnqualifiedRightSide, Func<string, object?>? fallback = null, GraphicalUiElement? liveRoot = null)
    {
        if (syntaxNode is BinaryExpressionSyntax binaryExpressionSytax)
        {
            var leftSyntax = binaryExpressionSytax.Left;
            var rightSyntax = binaryExpressionSytax.Right;

            var leftEvaluated = Evaluate(leftSyntax, stateForUnqualifiedRightSide, fallback, liveRoot);
            var rightEvaluated = Evaluate(rightSyntax, stateForUnqualifiedRightSide, fallback, liveRoot);

            var value = Combine(leftEvaluated, rightEvaluated, binaryExpressionSytax.OperatorToken);

            return FromSyntaxAndValue(syntaxNode, value);
        }
        else if (syntaxNode is ParenthesizedExpressionSyntax parenthesizedExpressionSyntax)
        {
            var childNodes = parenthesizedExpressionSyntax.ChildNodes();

            if (childNodes == null || childNodes.Count() == 0)
            {
                return null;
            }

            foreach (var item in childNodes)
            {
                var evaluatedSyntax = Evaluate(item, stateForUnqualifiedRightSide, fallback, liveRoot);
                if (evaluatedSyntax != null)
                {
                    return evaluatedSyntax;
                }
            }

        }
        else if (syntaxNode is IdentifierNameSyntax or VariableDeclarationSyntax)
        {
            var identifierText = GumRuntime.ElementSaveExtensions.DecodeOwnerName(syntaxNode.ToString());

            if (TryResolveAbsoluteValue(liveRoot, identifierText, out var absoluteValue))
            {
                return FromSyntaxAndValue(syntaxNode, absoluteValue);
            }

            var rfv = new RecursiveVariableFinder(stateForUnqualifiedRightSide) { Fallback = fallback };

            var value = rfv.GetValue(identifierText);

            if (value == null && TryResolveSiblingIndex(liveRoot, stateForUnqualifiedRightSide, identifierText, out var siblingIndex))
            {
                value = siblingIndex;
            }

            return FromSyntaxAndValue(syntaxNode, value);
        }
        else if (syntaxNode is MemberAccessExpressionSyntax memberAccess)
        {
            // we just need to evaluate the right-side
            var rightSideToEvaluate = GumRuntime.ElementSaveExtensions.DecodeOwnerName(memberAccess.ToString());

            if (TryResolveLocalizationValue(rightSideToEvaluate, out var localizationValue))
            {
                return FromSyntaxAndValue(syntaxNode, localizationValue);
            }

            if (TryResolveCanvasValue(rightSideToEvaluate, out var canvasValue))
            {
                return FromSyntaxAndValue(syntaxNode, canvasValue);
            }

            StateSave? stateForRfv = stateForUnqualifiedRightSide;
            var isCrossElement = rightSideToEvaluate.StartsWith("global::");

            if (isCrossElement)
            {
                ConvertGlobalToElementNameWithSlashes(rightSideToEvaluate, out string? elementName, out string? elementType);

                if (elementName == null)
                {
                    // Not an element path, or an element path with no variable after it
                    // (e.g. "Components/Button"), so there is nothing to resolve.
                    return null;
                }

                var element = ObjectFinder.Self.GetElementSave(elementName);
                // A reference qualified with its own element's name still reads the state being
                // evaluated, which a preview may have changed from the stored default.
                bool isOwnElement = element != null && element == stateForUnqualifiedRightSide.ParentContainer;
                stateForRfv = isOwnElement ? stateForUnqualifiedRightSide : element?.DefaultState;
                rightSideToEvaluate = rightSideToEvaluate.Substring(($"global::{elementType}." + elementName).Length + 1);
            }

            // liveRoot is scoped to stateForUnqualifiedRightSide's own element; a cross-element
            // reference (global::) targets a different element's live tree, which liveRoot doesn't
            // represent, so Absolute* resolution only applies to same-element references.
            if (!isCrossElement && TryResolveAbsoluteValue(liveRoot, rightSideToEvaluate, out var absoluteValue))
            {
                return FromSyntaxAndValue(syntaxNode, absoluteValue);
            }

            if (stateForRfv == null)
            {
                return null;
            }
            else
            {
                var rfv = new RecursiveVariableFinder(stateForRfv) { Fallback = fallback };

                var value = rfv.GetValue(rightSideToEvaluate);

                if (value == null && !isCrossElement && TryResolveSiblingIndex(liveRoot, stateForUnqualifiedRightSide, rightSideToEvaluate, out var siblingIndex))
                {
                    value = siblingIndex;
                }

                return FromSyntaxAndValue(syntaxNode, value);
            }

        }
        else if (syntaxNode is ConditionalExpressionSyntax conditional)
        {
            var conditionEvaluated = Evaluate(conditional.Condition, stateForUnqualifiedRightSide, fallback, liveRoot);
            if (conditionEvaluated?.Value is bool conditionValue)
            {
                var branch = conditionValue ? conditional.WhenTrue : conditional.WhenFalse;
                var branchEvaluated = Evaluate(branch, stateForUnqualifiedRightSide, fallback, liveRoot);
                if (branchEvaluated != null)
                {
                    return FromSyntaxAndValue(syntaxNode, branchEvaluated.Value);
                }
            }
            return null;
        }
        else if (syntaxNode is InvocationExpressionSyntax invocation)
        {
            if (!TryGetFunctionName(invocation, out string functionName))
            {
                return null;
            }

            var arguments = invocation.ArgumentList.Arguments;
            object?[] argumentValues = new object?[arguments.Count];
            for (int i = 0; i < arguments.Count; i++)
            {
                argumentValues[i] = Evaluate(arguments[i].Expression, stateForUnqualifiedRightSide, fallback, liveRoot)?.Value;
            }

            return FromSyntaxAndValue(syntaxNode, ExpressionFunctions.Invoke(functionName, argumentValues));
        }
        else if (syntaxNode is PrefixUnaryExpressionSyntax prefixUnary)
        {
            if (prefixUnary.OperatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.ExclamationToken))
            {
                var operand = Evaluate(prefixUnary.Operand, stateForUnqualifiedRightSide, fallback, liveRoot);
                if (operand?.Value is bool b)
                {
                    return FromSyntaxAndValue(syntaxNode, !b);
                }
            }
            else if (prefixUnary.OperatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.MinusToken)
                || prefixUnary.OperatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.PlusToken))
            {
                // Leading sign on a numeric operand. Strings, bools and unresolved references stay
                // unevaluated so the stored value is kept.
                var operand = Evaluate(prefixUnary.Operand, stateForUnqualifiedRightSide, fallback, liveRoot);
                if (operand?.Value is { } operandValue && TryGetNumericType(operandValue, out _))
                {
                    object? signed = ApplySign(operandValue, prefixUnary.OperatorToken);
                    if (signed != null)
                    {
                        return FromSyntaxAndValue(syntaxNode, signed);
                    }
                }
            }
            return null;
        }
        else if (syntaxNode is LiteralExpressionSyntax literalExpression)
        {
            var value = literalExpression.Token.Value;

            return FromSyntaxAndValue(syntaxNode, value);
        }
        else if (syntaxNode is GlobalStatementSyntax globalStatementSyntax)
        {
            var statement = globalStatementSyntax.Statement;

            var childNodes = statement?.ChildNodes();

            if (childNodes == null || childNodes.Count() == 0)
            {
                return null;
            }

            foreach (var item in childNodes)
            {
                var evaluatedSyntax = Evaluate(item, stateForUnqualifiedRightSide, fallback, liveRoot);
                if (evaluatedSyntax != null)
                {
                    return evaluatedSyntax;
                }
            }
        }
        else if (syntaxNode is CompilationUnitSyntax compilationUnitSyntax)
        {
            var childNodes = compilationUnitSyntax.ChildNodes();

            if (childNodes?.Count() > 0 != true)
            {
                return null;
            }

            foreach (var item in childNodes)
            {
                var evaluatedSyntax = Evaluate(item, stateForUnqualifiedRightSide, fallback, liveRoot);
                if (evaluatedSyntax != null)
                {
                    return evaluatedSyntax;
                }
            }
        }
        return null;
    }

    private static readonly Dictionary<string, Func<GraphicalUiElement, float>> AbsoluteValueSelectors = new()
    {
        ["AbsoluteX"] = gue => gue.AbsoluteX,
        ["AbsoluteY"] = gue => gue.AbsoluteY,
        ["AbsoluteLeft"] = gue => gue.AbsoluteLeft,
        ["AbsoluteTop"] = gue => gue.AbsoluteTop,
        ["AbsoluteRight"] = gue => gue.AbsoluteRight,
        ["AbsoluteBottom"] = gue => gue.AbsoluteBottom,
        ["AbsoluteWidth"] = gue => gue.AbsoluteWidth,
        ["AbsoluteHeight"] = gue => gue.AbsoluteHeight,
    };

    /// <summary>
    /// Resolves <paramref name="path"/> (e.g. <c>"AbsoluteWidth"</c> or <c>"Source.AbsoluteWidth"</c>)
    /// against <paramref name="liveRoot"/> when its final segment names one of the runtime-computed
    /// Absolute* properties. These exist only on an already-laid-out <see cref="GraphicalUiElement"/>,
    /// never on authored <see cref="StateSave"/> data, so they must be resolved here rather than via
    /// <see cref="RecursiveVariableFinder"/>. Everything before the last dot (if any) is the
    /// unqualified instance name, looked up within <paramref name="liveRoot"/>'s own element via
    /// <see cref="GraphicalUiElement.GetGraphicalUiElementByName(string)"/>; no dot means "liveRoot
    /// itself". Returns false (path not an Absolute* reference, or unresolvable) rather than throwing,
    /// so callers can fall through to the normal resolution path.
    /// </summary>
    private static bool TryResolveAbsoluteValue(GraphicalUiElement? liveRoot, string path, out object? value)
    {
        value = null;

        if (liveRoot == null)
        {
            return false;
        }

        var lastDot = path.LastIndexOf('.');
        var propertyName = lastDot < 0 ? path : path.Substring(lastDot + 1);

        if (!AbsoluteValueSelectors.TryGetValue(propertyName, out var selector))
        {
            return false;
        }

        var target = FindLiveTarget(liveRoot, path);
        if (target == null)
        {
            return false;
        }

        value = selector(target);
        return true;
    }

    private const string SiblingIndexName = "Index";

    /// <summary>
    /// Resolves <c>GraphicalUiElement.CanvasWidth</c> and <c>GraphicalUiElement.CanvasHeight</c>, the canvas size
    /// game code reads by the same names. It needs no displayed element.
    /// </summary>
    private static bool TryResolveCanvasValue(string path, out object? value)
    {
        if (path == GumRuntime.VariableReferenceGraph.CanvasWidthReadName)
        {
            value = GraphicalUiElement.CanvasWidth;
            return true;
        }
        if (path == GumRuntime.VariableReferenceGraph.CanvasHeightReadName)
        {
            value = GraphicalUiElement.CanvasHeight;
            return true;
        }
        value = null;
        return false;
    }

    /// <summary>
    /// Whether <paramref name="name"/> is read from the live layout rather than authored data:
    /// <c>Index</c>, one of the Absolute* names, or <c>CanvasWidth</c>/<c>CanvasHeight</c> (read as
    /// <c>GraphicalUiElement.CanvasWidth</c>). These are read-only, so assigning one in a
    /// reference is a mistake worth explaining rather than a plain unknown variable.
    /// </summary>
    public static bool IsLiveLayoutName(string name) =>
        name == SiblingIndexName || AbsoluteValueSelectors.ContainsKey(name)
        || name == "CanvasWidth" || name == "CanvasHeight";

    /// <summary>
    /// Resolves <c>Index</c> (or <c>Instance.Index</c>): the position of the instance among the
    /// instances that share its <c>Parent</c>, counted from zero. It is read from the live tree when one
    /// is available (the order the displayed element actually holds) and otherwise from
    /// <paramref name="state"/>'s element, so it also resolves when nothing is displayed. Callers try
    /// authored variables first, so a component that defines its own <c>Index</c> variable keeps it.
    /// Returns false (rather than throwing) when the instance cannot be found or the path is not an
    /// <c>Index</c> path.
    /// </summary>
    private static bool TryResolveSiblingIndex(GraphicalUiElement? liveRoot, StateSave state, string path, out object? value)
    {
        value = null;

        var lastDot = path.LastIndexOf('.');
        var propertyName = lastDot < 0 ? path : path.Substring(lastDot + 1);

        if (propertyName != SiblingIndexName)
        {
            return false;
        }

        var index = liveRoot != null ? GetLiveSiblingIndex(liveRoot, path) : -1;
        if (index < 0)
        {
            index = GetSiblingIndexFromData(state, path);
        }

        if (index < 0)
        {
            return false;
        }

        value = index;
        return true;
    }

    private static int GetLiveSiblingIndex(GraphicalUiElement liveRoot, string path)
    {
        var target = FindLiveTarget(liveRoot, path);
        if (target == null)
        {
            return -1;
        }

        if (target.Parent is GraphicalUiElement parentGue)
        {
            return parentGue.Children.IndexOf(target);
        }

        if (target.Parent == null && target.ElementGueContainingThis is { } container)
        {
            // No Parent variable: the instance sits directly in its containing element. That
            // element's list is flat (it also holds nested instances), so count only the
            // instances that likewise have no Parent.
            var index = 0;
            foreach (var item in container.ContainedElements)
            {
                if (item == target)
                {
                    return index;
                }
                if (item.Parent == null)
                {
                    index++;
                }
            }
        }

        return -1;
    }

    /// <summary>
    /// The sibling index of the instance named by <paramref name="path"/> (<c>Item.Index</c>) computed
    /// from the element that owns <paramref name="state"/>: its instances in order, base element
    /// instances first, grouped by each instance's <c>Parent</c> value. -1 when the path names no
    /// instance of that element (a bare <c>Index</c> is the element itself, which has no siblings).
    /// </summary>
    private static int GetSiblingIndexFromData(StateSave state, string path)
    {
        var lastDot = path.LastIndexOf('.');
        if (lastDot < 0 || state.ParentContainer is not { } element)
        {
            return -1;
        }

        var instanceName = path.Substring(0, lastDot);

        // Most base first, matching the order the instances are created in.
        var chain = new List<ElementSave>(ObjectFinder.Self.GetBaseElements(element));
        chain.Remove(element);
        chain.Reverse();
        chain.Add(element);
        var instances = chain.SelectMany(item => item.Instances).Distinct().ToList();

        var target = instances.FirstOrDefault(instance => instance.Name == instanceName);
        if (target == null)
        {
            return -1;
        }

        var finder = new RecursiveVariableFinder(state);
        var targetParent = GetParentValue(finder, target.Name);
        var index = 0;
        foreach (var instance in instances)
        {
            if (instance == target)
            {
                return index;
            }
            if (GetParentValue(finder, instance.Name) == targetParent)
            {
                index++;
            }
        }

        return -1;
    }

    private static string? GetParentValue(RecursiveVariableFinder finder, string instanceName)
    {
        var parent = finder.GetValue(instanceName + ".Parent") as string;
        return string.IsNullOrEmpty(parent) ? null : parent;
    }

    /// <summary>
    /// The live element a path like <c>Source.AbsoluteWidth</c> reads from: everything before the last
    /// dot is the instance name within <paramref name="liveRoot"/>'s own element, and no dot means
    /// <paramref name="liveRoot"/> itself. Null when no such instance exists.
    /// </summary>
    private static GraphicalUiElement? FindLiveTarget(GraphicalUiElement liveRoot, string path)
    {
        var lastDot = path.LastIndexOf('.');
        return lastDot < 0 ? liveRoot : liveRoot.GetGraphicalUiElementByName(path.Substring(0, lastDot));
    }

    private const string LocalizationCurrentLanguagePath = "global::Localization.CurrentLanguage";

    /// <summary>
    /// Resolves the reserved <c>global::Localization.CurrentLanguage</c> identifier to the
    /// current language index on <see cref="LocalizationRuntimeState.Current"/>.
    /// This is project-wide runtime state, not data owned by any element, so it can't be resolved
    /// through <see cref="RecursiveVariableFinder"/> (element-state lookup) or the normal
    /// <c>global::</c> cross-element dispatch (which only knows Components/Screens/Standards
    /// element paths). It uses the same <c>global::</c> qualifier as those for consistency, as a
    /// distinct reserved category rather than a bare identifier, since it isn't scoped to the
    /// current element the way every other unqualified reference is.
    /// </summary>
    private static bool TryResolveLocalizationValue(string path, out object? value)
    {
        value = null;

        if (path != LocalizationCurrentLanguagePath)
        {
            return false;
        }

        var localizationService = LocalizationRuntimeState.Current;
        if (localizationService == null)
        {
            return false;
        }

        value = localizationService.CurrentLanguage;
        return true;
    }

    // FixEnumerationsWithReflection promotes int-on-disk enum values to boxed enums in
    // memory, so the eval sees a boxed enum on one side. Reference RHS literals stay as
    // strings (e.g. "Hidden" in `Foo == "Hidden"`). Bridge the two by comparing the enum's
    // name when the other operand is a string; otherwise defer to object.Equals.
    private static bool AreEqual(object? left, object? right)
    {
        // A float variable compared with an int literal (Width == 50) is equal by value, not by type.
        if (left != null && right != null
            && TryGetNumericType(left, out Type leftType) && TryGetNumericType(right, out Type rightType))
        {
            Type widerType = GetWiderNumericType(leftType, rightType);
            return object.Equals(Convert.ChangeType(left, widerType), Convert.ChangeType(right, widerType));
        }
        if (left is Enum leftEnum && right is string rightString)
        {
            return string.Equals(leftEnum.ToString(), rightString, StringComparison.Ordinal);
        }
        if (left is string leftString && right is Enum rightEnum)
        {
            return string.Equals(leftString, rightEnum.ToString(), StringComparison.Ordinal);
        }
        return object.Equals(left, right);
    }

    private static object? Combine(EvaluatedSyntax? leftEvaluated, EvaluatedSyntax? rightEvaluated, SyntaxToken operatorToken)
    {
        if (leftEvaluated?.Value is not { } leftValue || rightEvaluated?.Value is not { } rightValue)
        {
            return null;
        }

        // Equality / inequality work on any pair of comparable types (numbers,
        // strings, bools), so handle them before falling through to the numeric/string
        // dynamic-coercion path below.
        if (operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.EqualsEqualsToken))
        {
            return AreEqual(leftValue, rightValue);
        }
        else if (operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.ExclamationEqualsToken))
        {
            return !AreEqual(leftValue, rightValue);
        }

        // Logical operators require both operands to be bool. We evaluate eagerly
        // (no short-circuit) because variable lookups have no side effects.
        if (operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.AmpersandAmpersandToken))
        {
            if (leftValue is bool leftBoolAnd && rightValue is bool rightBoolAnd)
            {
                return leftBoolAnd && rightBoolAnd;
            }
            return null;
        }
        else if (operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.BarBarToken))
        {
            if (leftValue is bool leftBoolOr && rightValue is bool rightBoolOr)
            {
                return leftBoolOr || rightBoolOr;
            }
            return null;
        }

        dynamic? dynamicValue1, dynamicValue2;
        GetDynamicValues(leftValue, rightValue, out dynamicValue1, out dynamicValue2);

        try
        {
            if (operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.PlusToken))
            {
                return dynamicValue1 + dynamicValue2;
            }
            else if (operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.MinusToken))
            {
                return dynamicValue1 - dynamicValue2;
            }
            else if (operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.AsteriskToken))
            {
                return dynamicValue1 * dynamicValue2;
            }
            else if (operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.SlashToken))
            {
                object result = dynamicValue1 / dynamicValue2;
                // Float/double division by zero returns Infinity/NaN instead of throwing
                if (result is float f && (float.IsInfinity(f) || float.IsNaN(f)))
                {
                    Failure = DividesByZero;
                    return null;
                }
                if (result is double d && (double.IsInfinity(d) || double.IsNaN(d)))
                {
                    Failure = DividesByZero;
                    return null;
                }
                return result;
            }
            else if (operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.PercentToken))
            {
                object result = dynamicValue1 % dynamicValue2;
                // Float/double modulo by zero returns NaN instead of throwing
                if (result is float f && float.IsNaN(f))
                {
                    Failure = DividesByZero;
                    return null;
                }
                if (result is double d && double.IsNaN(d))
                {
                    Failure = DividesByZero;
                    return null;
                }
                return result;
            }
            else if (operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.LessThanToken))
            {
                return dynamicValue1 < dynamicValue2;
            }
            else if (operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.GreaterThanToken))
            {
                return dynamicValue1 > dynamicValue2;
            }
            else if (operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.LessThanEqualsToken))
            {
                return dynamicValue1 <= dynamicValue2;
            }
            else if (operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.GreaterThanEqualsToken))
            {
                return dynamicValue1 >= dynamicValue2;
            }
        }
        catch(RuntimeBinderException)
        {
            // This can happen if someone does something like tries to subtract strings ("A" - "B"). Both operands have
            // values here; a missing one returned null above and stays silent.
            Failure = "cannot be evaluated";
        }
        catch(DivideByZeroException)
        {
            // Division by zero returns null rather than crashing
            Failure = DividesByZero;
        }

        return null;
    }

    // Follows C# unary rules (a negated byte becomes an int). Null when C# has no such operator,
    // e.g. negating a ulong.
    private static object? ApplySign(object numericValue, SyntaxToken operatorToken)
    {
        dynamic dynamicValue = numericValue;
        try
        {
            return operatorToken.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.MinusToken)
                ? -dynamicValue
                : +dynamicValue;
        }
        catch (RuntimeBinderException)
        {
            return null;
        }
    }

    private static void GetDynamicValues(object obj1, object obj2, out dynamic? dynamicValue1, out dynamic? dynamicValue2)
    {
        dynamicValue1 = null;
        dynamicValue2 = null;

        var isFirstNumeric = TryGetNumericType(obj1, out Type type1);
        var isSecondNumeric = TryGetNumericType(obj2, out Type type2);

        if(isFirstNumeric && isSecondNumeric)
        {
            // Find the larger (wider) type to ensure proper addition
            var targetType = GetWiderNumericType(type1, type2);

            // Convert both numbers to the wider type
            var value1 = Convert.ChangeType(obj1, targetType);
            var value2 = Convert.ChangeType(obj2, targetType);

            // Perform the addition
            dynamicValue1 = value1;
            dynamicValue2 = value2;
        }
        else
        {
            var isFirstNumericOrString = isFirstNumeric || obj1 is string;
            var isSecondNumericOrString = isSecondNumeric || obj2 is string;

            if(isFirstNumericOrString && isSecondNumericOrString)
            {
                dynamicValue1 = obj1;
                dynamicValue2 = obj2;
            }
        }
    }
    private static EvaluatedSyntax FromSyntaxAndValue(SyntaxNode syntaxNode, object? value)
    {
        var toReturn = new EvaluatedSyntax();
        toReturn.SyntaxNode = syntaxNode;
        toReturn.Value = value;
        string? type = GetSimpleTypeNameForValue(value);

        toReturn.EvaluatedType = type;

        return toReturn;
    }


    #endregion

    #region Convert
    private static string? GetSimpleTypeNameForValue(object? value)
    {
        return value is float ? "float"
            : value is string ? "string"
            : value is bool ? "bool"
            : value is int ? "int"
            : value is decimal ? "decimal"
            : value is double ? "double"
            : value is long ? "long"
            : value?.GetType().ToString();
    }

    static bool TryGetNumericType(object obj, out Type type)
    {
        if (obj == null)
        {
            throw new ArgumentNullException(nameof(obj));
        }

        type = obj.GetType();

        if (!IsNumericType(type))
        {
            return false;
        }
        else
        {
            return true;
        }

    }

    static bool IsNumericType(Type type)
    {
        return type == typeof(byte) || type == typeof(sbyte) ||
               type == typeof(short) || type == typeof(ushort) ||
               type == typeof(int) || type == typeof(uint) ||
               type == typeof(long) || type == typeof(ulong) ||
               type == typeof(float) || type == typeof(double) ||
               type == typeof(decimal);
    }

    static Type GetWiderNumericType(Type type1, Type type2)
    {
        // Define a precedence list for numeric types
        var typeOrder = new[]
        {
            typeof(byte), typeof(sbyte), typeof(short), typeof(ushort),
            typeof(int), typeof(uint), typeof(long), typeof(ulong),
            typeof(float), typeof(double), typeof(decimal)
        };

        // Find the type with the higher precedence
        int index1 = Array.IndexOf(typeOrder, type1);
        int index2 = Array.IndexOf(typeOrder, type2);

        return typeOrder[Math.Max(index1, index2)];
    }


    public static string ConvertToCSharpSyntax(string lineOfText)
    {
        // Anything inside a string or char literal is data, not syntax - an element path prefix or
        // a slash there belongs to the value the user authored (e.g. "Fonts/Cjk.ttf") and has to
        // survive untouched, so every rewrite below is applied to the code segments only.
        var literalSpans = new List<(int Start, int Length)>();
        var builder = new System.Text.StringBuilder(lineOfText.Length);

        foreach (var segment in SplitOnLiterals(lineOfText))
        {
            var text = lineOfText.Substring(segment.Start, segment.Length);

            if (segment.IsLiteral)
            {
                literalSpans.Add((builder.Length, text.Length));
            }
            else
            {
                foreach (var subfolder in ElementSubfolders)
                {
                    text = text.Replace(subfolder + "/", "global::" + subfolder + ".");
                }
            }

            builder.Append(text);
        }

        // Remaining slashes are either subfolder path separators (e.g. Folder/SubFolder/Button)
        // or the division operator. We replace only path separators with a Unicode placeholder.
        // Rules to identify division:
        // 1. Either side is a numeric constant
        // 2. Left side contains a dot (meaning it's a qualified property, not a path segment)
        // 3. Either side is wrapped in parentheses
        // 4. Spaces surround the slash (fallback for ambiguous cases)
        return ReplacePathSlashes(builder.ToString(), literalSpans);
    }

    /// <summary>
    /// Splits text into alternating code and literal segments, where a literal is a char literal, a
    /// regular string literal (honoring backslash escapes) or a verbatim string literal.
    /// </summary>
    private static IEnumerable<(int Start, int Length, bool IsLiteral)> SplitOnLiterals(string text)
    {
        var codeStart = 0;

        for (int i = 0; i < text.Length; i++)
        {
            var isVerbatim = text[i] == '@' && i + 1 < text.Length && text[i + 1] == '"';

            if (text[i] != '"' && text[i] != '\'' && !isVerbatim)
            {
                continue;
            }

            if (i > codeStart)
            {
                yield return (codeStart, i - codeStart, false);
            }

            var literalStart = i;
            var quote = isVerbatim ? '"' : text[i];
            i += isVerbatim ? 2 : 1;

            while (i < text.Length)
            {
                if (!isVerbatim && text[i] == '\\')
                {
                    // Skip the escaped character so an escaped quote doesn't end the literal.
                    i++;
                }
                else if (text[i] == quote)
                {
                    if (isVerbatim && i + 1 < text.Length && text[i + 1] == '"')
                    {
                        // "" is an escaped quote inside a verbatim string.
                        i++;
                    }
                    else
                    {
                        break;
                    }
                }

                i++;
            }

            // An unterminated literal (the user is mid-edit) runs to the end of the text.
            var literalEnd = Math.Min(i, text.Length - 1);
            yield return (literalStart, literalEnd - literalStart + 1, true);
            codeStart = literalEnd + 1;
            i = literalEnd;
        }

        if (codeStart < text.Length)
        {
            yield return (codeStart, text.Length - codeStart, false);
        }
    }

    private static bool IsDivisionSlash(string text, int slashIndex)
    {
        // Find the token to the left and right of the slash
        string leftToken = GetTokenBefore(text, slashIndex);
        string rightToken = GetTokenAfter(text, slashIndex);

        if (leftToken.Length == 0 || rightToken.Length == 0)
        {
            return false;
        }

        // Rule 1: Either side is a numeric constant
        if (IsNumericConstant(leftToken) || IsNumericConstant(rightToken))
        {
            return true;
        }

        // Rule 2: Left side contains a dot (it's a qualified property like Instance.Width),
        // but not if it's a global:: qualified path (those dots are from prefix replacement)
        if (leftToken.Contains('.') && !leftToken.StartsWith("global::"))
        {
            return true;
        }

        // Rule 3: Either side is wrapped in parentheses
        if (leftToken.EndsWith(")") || rightToken.StartsWith("("))
        {
            return true;
        }

        // Rule 4: Spaces surround the slash (fallback)
        if (slashIndex > 0 && slashIndex < text.Length - 1 &&
            text[slashIndex - 1] == ' ' && text[slashIndex + 1] == ' ')
        {
            return true;
        }

        return false;
    }

    private static string GetTokenBefore(string text, int index)
    {
        int end = index - 1;
        // Skip whitespace
        while (end >= 0 && text[end] == ' ')
        {
            end--;
        }

        if (end < 0)
        {
            return "";
        }

        int start = end;
        // Walk back through word characters, dots, colons (for global::), and closing parens
        while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '.' || text[start - 1] == '_' || text[start - 1] == ')' || text[start - 1] == ':'))
        {
            start--;
        }

        return text.Substring(start, end - start + 1);
    }

    private static string GetTokenAfter(string text, int index)
    {
        int start = index + 1;
        // Skip whitespace
        while (start < text.Length && text[start] == ' ')
        {
            start++;
        }

        if (start >= text.Length)
        {
            return "";
        }

        int end = start;
        // Walk forward through word characters, dots, and opening parens
        while (end + 1 < text.Length && (char.IsLetterOrDigit(text[end + 1]) || text[end + 1] == '.' || text[end + 1] == '_' || text[end + 1] == '('))
        {
            end++;
        }

        return text.Substring(start, end - start + 1);
    }

    private static bool IsNumericConstant(string token)
    {
        if (token.Length == 0)
        {
            return false;
        }

        // Handle tokens that might have trailing/leading parens
        string trimmed = token.TrimStart('(').TrimEnd(')');
        if (trimmed.Length == 0)
        {
            return false;
        }

        return char.IsDigit(trimmed[0]) || (trimmed[0] == '.' && trimmed.Length > 1 && char.IsDigit(trimmed[1]));
    }

    private static string ReplacePathSlashes(string text, List<(int Start, int Length)> literalSpans)
    {
        var result = new System.Text.StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '/' && !IsInsideLiteral(i, literalSpans))
            {
                if (IsDivisionSlash(text, i))
                {
                    result.Append('/');
                }
                else
                {
                    result.Append('\u1234');
                }
            }
            else
            {
                result.Append(text[i]);
            }
        }

        return result.ToString();
    }

    private static bool IsInsideLiteral(int index, List<(int Start, int Length)> literalSpans)
    {
        foreach (var span in literalSpans)
        {
            if (index >= span.Start && index < span.Start + span.Length)
            {
                return true;
            }
        }

        return false;
    }

    public static string ConvertToSlashSyntax(string cSharp)
    {
        var convertedText = cSharp.Replace('\u1234', '/');
        foreach (var subfolder in ElementSubfolders)
        {
            convertedText = convertedText.Replace("global::" + subfolder + ".", subfolder + "/");
        }

        return convertedText;
    }

    /// <summary>
    /// The element-type folders a variable reference can qualify an element with, e.g. the
    /// <c>Components</c> in <c>Components/Button.Width</c>.
    /// </summary>
    private static readonly string[] ElementSubfolders =
    {
        ElementReference.ComponentSubfolder,
        ElementReference.ScreenSubfolder,
        ElementReference.StandardSubfolder
    };

    public static void ConvertGlobalToElementNameWithSlashes(string rightSideToEvaluate, out string? elementName, out string? elementType)
    {
        elementName = null;
        elementType = null;
        foreach (var subfolder in ElementSubfolders)
        {
            if (rightSideToEvaluate.StartsWith("global::" + subfolder + "."))
            {
                elementType = subfolder;
                break;
            }
        }
        if (elementType != null)
        {
            elementName = rightSideToEvaluate.Substring($"global::{elementType}.".Length);
            var nextDot = elementName.IndexOf('.');
            if (nextDot != -1)
            {
                elementName = elementName.Substring(0, nextDot);
                elementName = elementName.Replace('\u1234', '/');
            }
            else
            {
                // An element path with no variable after it (e.g. "global::Components.Button").
                elementName = null;
            }
        }
    }


    #endregion

    public bool CastTo(string? desiredType)
    {
        // A nullable target (float?, int?) casts to its underlying type.
        if (desiredType != null && desiredType.Length > 1 && desiredType.EndsWith("?") && this.Value != null)
        {
            desiredType = desiredType.Substring(0, desiredType.Length - 1);
        }

        if(desiredType == this.EvaluatedType)
        {
            return true;
        }

        if(this.EvaluatedType?.Contains(".") == true &&
            this.EvaluatedType.EndsWith("." + desiredType))
        {
            // Assume this is qualified and we want
            // to un-qualify it.
            this.EvaluatedType = desiredType;
            return true;
        }

        switch (desiredType)
        {
            case "int":
                // An unchecked cast turns infinity, NaN and anything beyond the int range into a platform-defined int,
                // which is not the value the reference read: refuse it so the variable keeps its value (#6456).
                if (this.EvaluatedType == "float" && this.Value is float floatToInt)
                {
                    if (!GumRuntime.ElementSaveExtensions.IsInIntRange(floatToInt))
                    {
                        return false;
                    }
                    this.Value = (int)floatToInt;
                    this.EvaluatedType = desiredType;
                    return true;
                }
                else if (this.EvaluatedType == "double" && this.Value is double doubleToInt)
                {
                    if (!GumRuntime.ElementSaveExtensions.IsInIntRange(doubleToInt))
                    {
                        return false;
                    }
                    this.Value = (int)doubleToInt;
                    this.EvaluatedType = desiredType;
                    return true;
                }
                break;
            case "float":
                if (this.EvaluatedType == "int" && this.Value is int intToFloat)
                {
                    this.Value = (float)intToFloat;
                    this.EvaluatedType = desiredType;
                    return true;
                }
                if (this.EvaluatedType == "double" && this.Value is double doubleToFloat)
                {
                    // A finite double beyond the float range would round to infinity. Infinity and NaN are the same value
                    // as a float, so they convert.
                    if (double.IsFinite(doubleToFloat) && float.IsInfinity((float)doubleToFloat))
                    {
                        return false;
                    }
                    this.Value = (float)doubleToFloat;
                    this.EvaluatedType = desiredType;
                    return true;
                }
                break;
            case "double":
                if (this.EvaluatedType == "int" && this.Value is int intToDouble)
                {
                    this.Value = (double)intToDouble;
                    this.EvaluatedType = desiredType;
                    return true;
                }
                if (this.EvaluatedType == "float" && this.Value is float floatToDouble)
                {
                    this.Value = (double)floatToDouble;
                    this.EvaluatedType = desiredType;
                    return true;
                }
                break;
            case "string":
                this.Value = this.Value?.ToString();
                this.EvaluatedType = desiredType;
                return true;
        }

        // Enum targets (e.g. ChildrenLayout, XUnits): a reference can produce a string
        // (a literal, or a ternary like Orientation == "Horizontal" ? "LeftToRightStack"
        // : "TopToBottomStack") or an int, but the materialized value must be the boxed
        // enum. Consumers such as GraphicalUiElement's typed ChildrenLayout setter and the
        // int-on-disk serializer require it - a raw string is silently dropped at apply
        // time. Mirrors GraphicalUiElement.SetPropertyThroughReflection's enum branch.
        if (desiredType != null && this.Value != null)
        {
            Type? enumType = ResolveEnumType(desiredType);
            if (enumType != null)
            {
                // An exact read of XUnits/YUnits (a unit set in code that PositionUnitType cannot hold, such as
                // PercentageOfFile) is a GeneralUnitType. Enum.ToObject would reinterpret its number as another
                // unit, and SetProperty takes the GeneralUnitType as is.
                if (this.Value is Gum.Converters.GeneralUnitType)
                {
                    this.EvaluatedType = desiredType;
                    return true;
                }

                // A value of a different enum type (VerticalAlignment.Bottom into a HorizontalAlignment variable) has no
                // meaning as this one: its number would select an unrelated value, so the cast fails (#6441). A whole
                // number and a name still select a value.
                if (this.Value is Enum && this.Value.GetType().Name != enumType.Name)
                {
                    return false;
                }

                // True is not the enum's value 1 (#6463): Enum.ToObject would take it as one, so refuse it like any other
                // reinterpretation.
                if (this.Value is bool)
                {
                    return false;
                }

                try
                {
                    this.Value = this.Value is string enumName
                        ? Enum.Parse(enumType, enumName, ignoreCase: true)
                        : Enum.ToObject(enumType, this.Value);
                    this.EvaluatedType = desiredType;
                    return true;
                }
                catch
                {
                    // Undefined enum name or out-of-range value: report a failed cast (the
                    // caller leaves the reference unapplied) rather than crashing the apply.
                    return false;
                }
            }
        }

        // A type this does not know (a state category, or a variable with no declared type) is left to the setter, as it is
        // without Gum.Expressions: the value passes through unchanged (#6465). Only the primitives and enums refuse a value.
        if (desiredType == null || !(desiredType == "int" || desiredType == "float" || desiredType == "double" || desiredType == "string" || desiredType == "bool"
            || ResolveEnumType(desiredType) != null))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Optional override for resolving a Gum type-name string (e.g. "ChildrenLayout") to its
    /// CLR <see cref="Type"/> during <see cref="CastTo"/>. When null, a cached reflection scan
    /// over loaded assemblies is used. The Gum tool can assign its TypeManager here for
    /// faster/more precise resolution.
    /// </summary>
    public static Func<string, Type?>? TypeResolver { get; set; }

    static readonly Dictionary<string, Type?> enumTypeCache = new Dictionary<string, Type?>();

    private static Type? ResolveEnumType(string typeName)
    {
        if (TypeResolver != null)
        {
            Type? resolved = TypeResolver(typeName);
            return resolved?.IsEnum == true ? resolved : null;
        }

        lock (enumTypeCache)
        {
            if (enumTypeCache.TryGetValue(typeName, out Type? cached))
            {
                return cached;
            }

            Type? found = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    found = assembly.GetTypes().FirstOrDefault(t => t.IsEnum && t.Name == typeName);
                }
                catch
                {
                    // A dynamic or partially-loaded assembly can throw from GetTypes(); it
                    // won't hold a Gum enum, so skip it rather than failing resolution.
                }

                if (found != null)
                {
                    break;
                }
            }

            enumTypeCache[typeName] = found;
            return found;
        }
    }
}

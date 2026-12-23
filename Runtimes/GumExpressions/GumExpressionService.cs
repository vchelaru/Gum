using Gum.DataTypes.Variables;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Generic;

namespace Gum.Expressions;

/// <summary>
/// Provides Roslyn-based expression evaluation for Gum variable references.
/// Call Initialize() at startup to enable expression support (e.g., "Width + 10").
/// Without initialization, variable references fall back to simple dot-path lookups.
/// </summary>
public static class GumExpressionService
{
    /// <summary>
    /// Wires up the Roslyn expression evaluator for variable references.
    /// Call this once at startup, after GumService.Initialize().
    /// </summary>
    public static void Initialize()
    {
        ElementSaveExtensions.CustomEvaluateExpression = EvaluateExpression;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = EvaluateExpressionAllBranches;
    }

    private static readonly ParsedExpressionCache _parsedExpressions = new ParsedExpressionCache();

    private static object? EvaluateExpression(StateSave stateSave, string expression, string? desiredType, GraphicalUiElement? liveRoot)
    {
        var syntax = _parsedExpressions.GetOrParse(expression);

        if (syntax != null)
        {
            EvaluatedSyntax.Failure = null;
            var evaluatedSyntax = EvaluatedSyntax.FromSyntaxNode(syntax, stateSave, liveRoot: liveRoot);
            // CastTo converts Value in place when it succeeds, so keep what was evaluated for the report if it fails.
            object? uncast = evaluatedSyntax?.Value;

            if (uncast == null)
            {
                ElementSaveExtensions.EvaluationFailure = DescribeFailure(syntax);
            }

            if (evaluatedSyntax?.CastTo(desiredType) == true)
            {
                return evaluatedSyntax?.Value;
            }

            ElementSaveExtensions.RejectedCastValue = uncast;
        }
        return null;
    }

    // "is not a valid expression", "divides by zero", "gives a number that is out of range" or "cannot be evaluated"; null for a missing name, which is silent.
    private static string? DescribeFailure(ExpressionSyntax syntax)
    {
        string? failure = syntax.ContainsDiagnostics ? "is not a valid expression" : EvaluatedSyntax.Failure;
        EvaluatedSyntax.Failure = null;
        return failure;
    }

    /// <summary>
    /// Enumerates every value <paramref name="expression"/> could resolve to (all ternary
    /// branches, not just the one the condition currently selects). See
    /// <see cref="EvaluatedSyntax.EnumerateAllBranches"/>.
    /// </summary>
    private static IEnumerable<object> EvaluateExpressionAllBranches(StateSave stateSave, string expression, string? desiredType, GraphicalUiElement? liveRoot)
    {
        var syntax = _parsedExpressions.GetOrParse(expression);

        foreach (var branch in EvaluatedSyntax.EnumerateAllBranches(syntax, stateSave, liveRoot: liveRoot))
        {
            // A branch that resolves to nothing (e.g. a missing variable) has no value to report.
            if (branch.CastTo(desiredType) && branch.Value is { } value)
            {
                yield return value;
            }
        }
    }
}

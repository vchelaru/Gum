using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Graphics;
using Gum.Managers;
using Gum.Wireframe;

namespace Gum.ProjectServices.Editing;

/// <summary>The part of a texture that a Custom texture address starts with.</summary>
/// <param name="Left">The left edge in pixels.</param>
/// <param name="Top">The top edge in pixels.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Values">What to store. Null when the component does not expose all of it, so storing the rest would show another area.</param>
public sealed record TextureArea(int Left, int Top, int Width, int Height, IReadOnlyList<FollowingValue>? Values);

/// <summary>
/// What setting a <c>SourceFile</c> or a <c>TextureAddress</c> also sets, in the tool's Variables tab and in
/// <c>gumcli edit</c>.
/// </summary>
public static class TextureAreaLogic
{
    /// <summary>
    /// The Custom address an animation chain file needs. Null for any other file, and when a component exposes the file
    /// without the address.
    /// </summary>
    /// <param name="sourceFile">The file that was set.</param>
    /// <param name="behind">The SourceFile variable that was set.</param>
    public static FollowingValue? GetAddressFor(string sourceFile, VariableBehindName behind) =>
        SourceFileRule.IsAnimation(sourceFile) && behind.GetStorableName("TextureAddress") is { } name
            ? new FollowingValue(name, TextureAddress.Custom, "TextureAddress")
            : null;

    /// <summary>
    /// The image whose area a Custom address needs, as an absolute path. Null when the address is another one, or when
    /// there is no image file. An animation chain picks its own area.
    /// </summary>
    /// <param name="state">The edited state.</param>
    /// <param name="instance">The edited instance, or null for the element itself.</param>
    /// <param name="changedMember">The address's name without the instance.</param>
    /// <param name="behind">The variable <paramref name="changedMember"/> stands for.</param>
    /// <param name="makeAbsolute">Turns a stored file into an absolute path.</param>
    /// <param name="sourceFile">The file as it is stored.</param>
    public static string? FindImage(StateSave state, InstanceSave? instance, string changedMember, VariableBehindName behind,
        Func<string, string> makeAbsolute, out string? sourceFile)
    {
        sourceFile = null;
        // What the edited state shows: its own value, else what it inherits.
        RecursiveVariableFinder shown = new RecursiveVariableFinder(state);
        if (behind.RootName != "TextureAddress"
            || shown.GetValue<TextureAddress>(Qualify(changedMember, instance)) != TextureAddress.Custom)
        {
            return null;
        }
        sourceFile = shown.GetValue<string>(Qualify(behind.GetReadableName("SourceFile"), instance));
        if (string.IsNullOrEmpty(sourceFile))
        {
            return null;
        }
        string absolute = makeAbsolute(sourceFile);
        return File.Exists(absolute) && !SourceFileRule.IsAnimation(absolute) ? absolute : null;
    }

    /// <summary>Reads the size of an image. Null when it cannot be read, with <paramref name="failure"/> saying why.</summary>
    public static Size? ReadSize(string imagePath, out string? failure)
    {
        try
        {
            Size? size = ImageHeader.GetDimensions(imagePath);
            failure = size == null ? "no decoder recognized the file" : null;
            return size;
        }
        catch (Exception e)
        {
            // A decoder or the disk failing must not fail the property change.
            failure = e.Message;
            return null;
        }
    }

    /// <summary>
    /// The area that was showing with <paramref name="oldAddress"/>. A stored crop that address did not use is ignored.
    /// Coordinates the component does not expose keep its values. Null for an element's own default state, which keeps
    /// the coordinates it has.
    /// </summary>
    /// <param name="element">The edited element.</param>
    /// <param name="instance">The edited instance, or null for the element itself.</param>
    /// <param name="state">The edited state.</param>
    /// <param name="behind">The TextureAddress variable that was set.</param>
    /// <param name="size">The size of the image.</param>
    /// <param name="oldAddress">The address before the edit.</param>
    /// <param name="getVisual">
    /// Gives the visual with the old address, or null when nothing laid it out. Without one, the area of a
    /// DimensionsBased address is as large as the image.
    /// </param>
    public static TextureArea? GetArea(ElementSave element, InstanceSave? instance, StateSave state, VariableBehindName behind,
        Size size, object? oldAddress, Func<GraphicalUiElement?> getVisual)
    {
        if (state == element.DefaultState && instance == null)
        {
            return null;
        }

        RecursiveVariableFinder shown = new RecursiveVariableFinder(state);
        GraphicalUiElement? visual = getVisual();

        // A state picked through another exposed variable can set a coordinate too, which only the visual shows.
        int GetShown(string coordinate) => (behind.IsExposed ? visual : null) is { } exposed
            ? coordinate switch
            {
                "TextureLeft" => exposed.TextureLeft,
                "TextureTop" => exposed.TextureTop,
                "TextureWidth" => exposed.TextureWidth,
                "TextureHeight" => exposed.TextureHeight,
                _ => throw new ArgumentOutOfRangeException(nameof(coordinate), coordinate, null)
            }
            : shown.GetValue<int>(Qualify(behind.GetReadableName(coordinate), instance));

        int left = 0;
        int top = 0;
        int width = 0;
        int height = 0;
        if (oldAddress is TextureAddress.Custom or TextureAddress.DimensionsBased)
        {
            left = GetShown("TextureLeft");
            top = GetShown("TextureTop");
        }
        if (oldAddress is TextureAddress.Custom)
        {
            width = GetShown("TextureWidth");
            height = GetShown("TextureHeight");
        }
        else if (oldAddress is TextureAddress.DimensionsBased)
        {
            // As GraphicalUiElement computes the area from its size.
            if (visual is { TextureWidthScale: not 0, TextureHeightScale: not 0 })
            {
                width = (int)(visual.AbsoluteWidth / visual.TextureWidthScale);
                height = (int)(visual.AbsoluteHeight / visual.TextureHeightScale);
            }
        }
        width = width == 0 ? size.Width : width;
        height = height == 0 ? size.Height : height;

        (string? StorableName, string Name, int Value)[] coordinates = new[]
            {
                ("TextureTop", top), ("TextureLeft", left), ("TextureWidth", width), ("TextureHeight", height)
            }
            .Select(item => (behind.GetStorableName(item.Item1), item.Item1, item.Item2)).ToArray();
        bool canStore = coordinates.All(item => item.StorableName != null || GetShown(item.Name) == item.Value);
        return new TextureArea(left, top, width, height, canStore
            ? coordinates.Where(item => item.StorableName != null)
                .Select(item => new FollowingValue(item.StorableName!, item.Value, "int")).ToList()
            : null);
    }

    private static string Qualify(string variableName, InstanceSave? instance) =>
        instance != null ? instance.Name + "." + variableName : variableName;
}

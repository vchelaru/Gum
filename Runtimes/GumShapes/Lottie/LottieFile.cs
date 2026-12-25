using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Gum.Lottie;

/// <summary>
/// A parsed Lottie file. It does not change after it is loaded, so any number of <see cref="LottiePlayer"/>s can share it.
/// </summary>
internal sealed class LottieFile
{
    internal LottieFile(
        float width, float height, float frameRate, float firstFrame, float lastFrame,
        LottieLayer[] layers, IReadOnlyCollection<string> skippedFeatures)
    {
        Width = width;
        Height = height;
        FrameRate = frameRate;
        FirstFrame = firstFrame;
        LastFrame = lastFrame;
        Layers = layers;
        SkippedFeatures = skippedFeatures;
    }

    public float Width { get; }

    public float Height { get; }

    public float FrameRate { get; }

    public float FirstFrame { get; }

    /// <summary>Where the animation ends. Nothing is drawn at this frame itself.</summary>
    public float LastFrame { get; }

    /// <summary>In seconds.</summary>
    public float Duration => (LastFrame - FirstFrame) / FrameRate;

    public LottieLayer[] Layers { get; }

    /// <summary>The features the file uses that are not drawn, each named once.</summary>
    public IReadOnlyCollection<string> SkippedFeatures { get; }

    /// <summary>Reads a file, or throws when the content is not a Lottie animation.</summary>
    public static LottieFile Load(Stream stream)
    {
        using JsonDocument document = JsonDocument.Parse(stream);
        return new LottieFileReader(document.RootElement).Read();
    }

    /// <summary>Reads a file from its text, or throws when the content is not a Lottie animation.</summary>
    public static LottieFile Parse(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return new LottieFileReader(document.RootElement).Read();
    }
}

namespace Gum.ProjectServices;

/// <summary>
/// The runtime a scaffolded host game project targets.
/// </summary>
public enum HostPlatform
{
    /// <summary>MonoGame DesktopGL, referencing the <c>Gum.MonoGame</c> package.</summary>
    MonoGame,

    /// <summary>KNI DesktopGL, referencing the <c>Gum.KNI</c> package.</summary>
    Kni,

    /// <summary>KNI in a web browser (Blazor WebAssembly), referencing the <c>Gum.KNI</c> package.</summary>
    KniWeb,

    /// <summary>raylib-cs, referencing the <c>Gum.raylib</c> package.</summary>
    Raylib,

    /// <summary>Stride 3D, referencing the <c>Gum.Stride</c> package.</summary>
    Stride,

    /// <summary>Silk.NET on SDL (Windows, macOS and Linux), referencing the <c>Gum.SilkNet</c> package.</summary>
    SilkNet,

    /// <summary>
    /// KNI DesktopGL drawing Gum through Skia (SkiaGameRendering), referencing the <c>Gum.KniSkia</c> package.
    /// </summary>
    KniSkia,

    /// <summary>BRUTAL (GLFW and Vulkan bindings, Windows, Linux and macOS) drawing Gum through Skia on OpenGL 3.3, referencing the <c>Gum.Brutal.OGL</c> package. The Vulkan twin, <c>Gum.Brutal.Vulkan</c>, is a sample path with no scaffolder platform.</summary>
    Brutal
}

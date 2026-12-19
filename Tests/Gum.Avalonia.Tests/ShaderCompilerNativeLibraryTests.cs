using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// ShadowDusk.HLSL ships its own pinned DXC natives and takes none from Vortice.Dxc: dxcompiler.dll
/// plus the dxil.dll signing library on Windows, and libdxcompiler.so on Linux, which signs internally
/// and loads no libdxil.so. They ship with the tool and THIRD-PARTY-NOTICES credits them (issue #5427).
/// Without the file for the host OS, every DirectX 12, OpenGL and Vulkan compile fails with SD0219.
/// </summary>
public class ShaderCompilerNativeLibraryTests
{
    [Fact]
    public void Output_HasTheDxcCompiler_AndTheDxilSigningLibrary()
    {
        string[] fileNames = Directory
            .EnumerateFiles(AppContext.BaseDirectory, "*", SearchOption.AllDirectories)
            .Select(Path.GetFileName)
            .Select(name => name!.ToLowerInvariant())
            .ToArray();

        fileNames.ShouldContain("dxcompiler.dll");
        fileNames.ShouldContain("dxil.dll");
        fileNames.ShouldContain("libdxcompiler.so");
    }
}

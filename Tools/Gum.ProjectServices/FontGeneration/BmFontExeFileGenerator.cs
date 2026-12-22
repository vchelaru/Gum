using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using RenderingLibrary.Graphics.Fonts;
using ToolsUtilities;

namespace Gum.ProjectServices.FontGeneration;

/// <summary>
/// Generates bitmap font files by invoking the embedded bmfont.exe tool.
/// Windows-only: throws <see cref="PlatformNotSupportedException"/> on non-Windows platforms.
/// </summary>
public class BmFontExeFileGenerator : IFontFileGenerator
{
    private readonly IFontGenerationCallbacks _callbacks;
    private readonly string _toolsDirectory;

    /// <summary>
    /// Initializes a new instance of <see cref="BmFontExeFileGenerator"/>.
    /// </summary>
    /// <param name="callbacks">
    /// Optional callbacks for output logging. When <c>null</c>, all feedback is suppressed.
    /// </param>
    /// <param name="toolsDirectory">
    /// Folder that bmfont.exe and the .bmfc template are extracted into. When <c>null</c>, a per-user
    /// folder under the user app-data folder is used, so a read-only install folder (Program Files) works.
    /// </param>
    public BmFontExeFileGenerator(IFontGenerationCallbacks? callbacks = null, string? toolsDirectory = null)
    {
        _callbacks = callbacks ?? new NoOpFontGenerationCallbacks();
        _toolsDirectory = toolsDirectory ??
            Path.Combine(FileManager.UserApplicationDataForThisApplication, "FontTools");
    }

    private string BmFontExeLocation => Path.Combine(_toolsDirectory, "Libraries", "bmfont.exe");

    private string BmfcTemplateLocation => Path.Combine(_toolsDirectory, "Content", "BmfcTemplate.bmfc");

    /// <inheritdoc/>
    public bool RequiresSizeEstimation => true;

    /// <inheritdoc/>
    public async Task<GeneralResponse> GenerateFont(BmfcSave bmfcSave, string outputFntPath, bool createTask)
    {
        ThrowIfNotWindows();
        EnsureToolsExtracted();

        string bmfcFileToSave = Path.ChangeExtension(outputFntPath, ".bmfc");
        System.Console.WriteLine("Saving: " + bmfcFileToSave);

        WriteBmfc(bmfcSave, bmfcFileToSave, BmfcTemplateLocation);

        ProcessStartInfo info = new ProcessStartInfo();
        info.FileName = BmFontExeLocation;
        // The .bmfc names its font file relative to itself.
        info.WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(bmfcFileToSave))!;
        info.Arguments = "-c \"" + bmfcFileToSave + "\"" + " -o \"" + outputFntPath + "\"";
        info.UseShellExecute = true;

        var stopwatch = Stopwatch.StartNew();

        Process? process = Process.Start(info);

        if (process != null)
        {
            if (createTask)
            {
                await WaitForExitAsync(process);
            }
            else
            {
                process.WaitForExit();
            }
        }

        stopwatch.Stop();

        GeneralResponse toReturn = new GeneralResponse();

        if (process == null)
        {
            toReturn.Succeeded = false;
            toReturn.Message = "Could not start bmfont.exe process.";
        }
        else if (File.Exists(outputFntPath))
        {
            toReturn.Succeeded = true;
            toReturn.Message = string.Empty;
            _callbacks.OnOutput($"bmfont ({stopwatch.ElapsedMilliseconds}ms) : generated \"{bmfcSave.FontName}\" size {bmfcSave.FontSize} -> {outputFntPath} ");
        }
        else
        {
            toReturn.Succeeded = false;
            toReturn.Message = "Waited for font to be created, but expected file was not created by bmfont.exe";
        }

        return toReturn;
    }

    /// <summary>
    /// Saves <paramref name="bmfcSave"/> at <paramref name="bmfcPath"/> with its font file relative to the
    /// .bmfc, so a FontCache that is committed or shipped carries no path of the machine that wrote it.
    /// <paramref name="bmfcSave"/> itself keeps its absolute font file.
    /// A font file's face is named by the family name inside the file, because bmfont.exe finds the face by
    /// that name and silently falls back to the system default font when the name (often the file name) has no match.
    /// </summary>
    internal static void WriteBmfc(BmfcSave bmfcSave, string bmfcPath, string bmfcTemplatePath)
    {
        string? fontFile = bmfcSave.FontFile;
        string fontName = bmfcSave.FontName;
        if (!string.IsNullOrEmpty(fontFile) && Path.IsPathRooted(fontFile))
        {
            bmfcSave.FontName = GetFamilyName(fontFile) ?? fontName;
            // A font on another drive has no relative path, so GetRelativePath returns it absolute.
            string bmfcDirectory = Path.GetDirectoryName(Path.GetFullPath(bmfcPath))!;
            bmfcSave.FontFile = Path.GetRelativePath(bmfcDirectory, fontFile);
        }
        try
        {
            bmfcSave.Save(bmfcPath, bmfcTemplatePath);
        }
        finally
        {
            bmfcSave.FontFile = fontFile;
            bmfcSave.FontName = fontName;
        }
    }

    /// <summary>
    /// The family GDI (and so bmfont.exe) looks the font up by: the legacy family, name ID 1, which for a
    /// non-regular weight carries the weight ("Open Sans SemiBold"). Skia's FamilyName is the typographic
    /// family ("Open Sans") and is only the fallback. Null when the file can't be read as a font.
    /// </summary>
    internal static string? GetFamilyName(string fontFile)
    {
        if (!File.Exists(fontFile))
        {
            return null;
        }
        using SkiaSharp.SKTypeface? typeface = SkiaSharp.SKTypeface.FromFile(fontFile);
        if (typeface == null)
        {
            return null;
        }
        const uint nameTableTag = 0x6E616D65; // 'name'
        string? family = typeface.TryGetTableData(nameTableTag, out byte[] nameTable)
            ? ReadLegacyFamilyName(nameTable)
            : null;
        family ??= typeface.FamilyName;
        return string.IsNullOrEmpty(family) ? null : family;
    }

    /// <summary>
    /// Reads name ID 1 from an OpenType 'name' table, preferring the Windows (platform 3) English record,
    /// then any Windows record, then a Macintosh (platform 1) record.
    /// </summary>
    private static string? ReadLegacyFamilyName(byte[] table)
    {
        if (table.Length < 6)
        {
            return null;
        }
        int count = ReadUInt16(table, 2);
        int stringStorage = ReadUInt16(table, 4);
        string? windowsAnyLanguage = null;
        string? macintosh = null;
        for (int i = 0; i < count; i++)
        {
            int record = 6 + i * 12;
            if (record + 12 > table.Length)
            {
                break;
            }
            int platformId = ReadUInt16(table, record);
            int languageId = ReadUInt16(table, record + 4);
            int nameId = ReadUInt16(table, record + 6);
            int length = ReadUInt16(table, record + 8);
            int offset = stringStorage + ReadUInt16(table, record + 10);
            if (nameId != 1 || offset + length > table.Length)
            {
                continue;
            }
            if (platformId == 3)
            {
                string name = System.Text.Encoding.BigEndianUnicode.GetString(table, offset, length);
                if (languageId == 0x0409)
                {
                    return name;
                }
                windowsAnyLanguage ??= name;
            }
            else if (platformId == 1)
            {
                macintosh ??= System.Text.Encoding.Latin1.GetString(table, offset, length);
            }
        }
        return windowsAnyLanguage ?? macintosh;
    }

    private static int ReadUInt16(byte[] data, int index) => (data[index] << 8) | data[index + 1];

    private const string BmFontResourceName = "Gum.ProjectServices.Libraries.bmfont.exe";

    /// <summary>
    /// Whether <paramref name="assembly"/> carries bmfont.exe. Packages published for macOS and
    /// Linux leave it out (#5457), so this is false there even though the type is still present.
    /// </summary>
    internal static bool IsEmbedded(Assembly assembly) =>
        assembly.GetManifestResourceInfo(BmFontResourceName) != null;

    /// <summary>Whether this build of Gum.ProjectServices carries bmfont.exe.</summary>
    internal static bool IsEmbeddedInThisAssembly => IsEmbedded(typeof(BmFontExeFileGenerator).Assembly);

    /// <summary>
    /// Extracts embedded bmfont.exe and BmfcTemplate.bmfc resources if they are not already present on disk.
    /// </summary>
    internal void EnsureToolsExtracted()
    {
        Assembly assembly = typeof(BmFontExeFileGenerator).Assembly;
        ExtractResourceIfMissing(assembly,
            BmFontResourceName,
            BmFontExeLocation);

        ExtractResourceIfMissing(assembly,
            "Gum.ProjectServices.Content.BmfcTemplate.bmfc",
            BmfcTemplateLocation);
    }

    private static void ExtractResourceIfMissing(Assembly assembly, string resourceName, string destinationPath)
    {
        if (File.Exists(destinationPath))
        {
            return;
        }

        string? directory = Path.GetDirectoryName(destinationPath);
        if (directory != null && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using Stream? resourceStream = assembly.GetManifestResourceStream(resourceName);
        if (resourceStream == null)
        {
            throw new InvalidOperationException($"Embedded resource '{resourceName}' not found in {assembly.FullName}.");
        }

        using FileStream fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write);
        resourceStream.CopyTo(fileStream);
    }

    private static async Task<int> WaitForExitAsync(Process process, CancellationToken cancellationToken = default)
    {
        TaskCompletionSource<int> tcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        void Process_Exited(object? sender, EventArgs e)
        {
            tcs.TrySetResult(process.ExitCode);
        }

        try
        {
            process.EnableRaisingEvents = true;
        }
        catch (InvalidOperationException) when (process.HasExited)
        {
            // Expected when enabling events after the process already exited.
        }

        using (cancellationToken.Register(() => tcs.TrySetCanceled()))
        {
            process.Exited += Process_Exited;

            try
            {
                if (process.HasExited)
                {
                    tcs.TrySetResult(process.ExitCode);
                }

                return await tcs.Task.ConfigureAwait(false);
            }
            finally
            {
                process.Exited -= Process_Exited;
            }
        }
    }

    private static void ThrowIfNotWindows()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            throw new PlatformNotSupportedException(
                "Font generation requires Windows (bmfont.exe is a Windows-only application).");
        }
    }

    /// <summary>
    /// Default no-op implementation used when no callbacks are supplied.
    /// </summary>
    private sealed class NoOpFontGenerationCallbacks : IFontGenerationCallbacks { }
}

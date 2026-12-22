using System;
using System.IO;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// The text form of a generated file. Generators build text with the OS line ending, so the same project
/// would otherwise produce CRLF on Windows and LF (plus a hard-coded CRLF header line) elsewhere.
/// </summary>
public static class GeneratedCodeText
{
    /// <summary>
    /// <paramref name="text"/> with every line ending as CRLF, whatever mix it came in, which is what
    /// generation has always written on Windows.
    /// </summary>
    public static string ToCrLf(string text) => text.Replace("\r\n", "\n").Replace("\n", "\r\n");

    /// <summary>
    /// Whether the file already holds exactly <paramref name="text"/>, so writing it would only change its date.
    /// False when the file is missing or cannot be read.
    /// </summary>
    public static bool IsAlreadyIn(string filePath, string text)
    {
        try
        {
            return File.Exists(filePath) && File.ReadAllText(filePath) == ToCrLf(text);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            return false;
        }
    }
}

using System;
using System.Collections.Generic;
#if NET5_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
#endif
using System.Text;
using System.Reflection;
using System.IO;
using System.Xml.Serialization;
using System.Xml;
using System.Runtime.InteropServices.ComTypes;

namespace ToolsUtilities
{
    /// <summary>
    /// Utility class used to help dealing with files.
    /// </summary>
    public static partial class FileManager
    {
        // Gated because this file also compiles into ToolsUtilitiesStandard.csproj (netstandard2.0),
        // which has no trim attributes.
#if NET5_0_OR_GREATER
        private const string XmlSerializerTrimMessage =
            "Uses System.Xml.Serialization.XmlSerializer with a type known only at runtime; members of that type may be trimmed if not referenced directly elsewhere.";
#endif
#if NET7_0_OR_GREATER
        private const string XmlSerializerAotMessage =
            "Uses System.Xml.Serialization.XmlSerializer, which runs in reflection-only mode under Native AOT.";
#endif

        public const char DefaultSlash = '\\';
        #region Fields

        /// <summary>
        /// Test-only override for <see cref="IsMobile"/>. Android/iOS are the only platforms with no
        /// filesystem root to detect, so their "already resolved" signal is a fragile "starts with
        /// ./" string marker instead - a real device is otherwise the only way to exercise that path.
        /// Null (the default) falls back to the real <see cref="System.OperatingSystem"/> check.
        /// </summary>
        public static bool? IsMobileOverride { get; set; }

        static bool IsMobile =>
            IsMobileOverride ??
#if NET6_0_OR_GREATER
            (System.OperatingSystem.IsAndroid() ||
                System.OperatingSystem.IsIOS());
#else
        false;
#endif

        public static string ExeLocation
        {
            get
            {
                if (IsMobile)
                {
                    // Returned as-is: the device file system is case-sensitive and uses '/', so a
                    // lowercased or backslashed copy names a directory that does not exist. Content
                    // loads never go through this value on mobile; they use "./"-marked relative paths
                    // that TitleContainer resolves inside the app package.
                    return AppContext.BaseDirectory;
                }
                else
                {

                    return ExeLocationFrom(AppContext.BaseDirectory);
                }
            }
        }

        /// <summary>
        /// The desktop <see cref="ExeLocation"/> for a base directory: the directory with platform
        /// separators and exactly one trailing separator.
        /// </summary>
        internal static string ExeLocationFrom(string baseDirectory)
        {
            // GetDirectoryName strips the trailing separator; it returns null (or "") for a root such
            // as Blazor WebAssembly's "/", which already ends with one.
            string? directory = Path.GetDirectoryName(baseDirectory);
            string result = string.IsNullOrEmpty(directory) ? baseDirectory : directory!;

            result = result.Replace('/', Path.DirectorySeparatorChar)
                           .Replace('\\', Path.DirectorySeparatorChar);

            // A doubled separator ("//") would read as a network path, which IsRefusedPath refuses.
            return result.EndsWith(Path.DirectorySeparatorChar.ToString()) ? result : result + Path.DirectorySeparatorChar;
        }

        static string mRelativeDirectory = ExeLocation;

        static Dictionary<Type, XmlSerializer> mXmlSerializers = new Dictionary<Type, XmlSerializer>();

        #endregion

        #region Properties

        // Installed by the Gum runtime (GumContext) so each running service can own its own relative
        // directory. The reader returns the current service's value, or null to use the process-wide one; the
        // writer stores the normalized value for the current service and returns true, or false to use the
        // process-wide one. Unused in hosts that run no service.
        internal static Func<string?>? RelativeDirectoryReader = null;

        internal static Func<string, bool>? RelativeDirectoryWriter = null;

        public static string RelativeDirectory
        {
            get { return RelativeDirectoryReader?.Invoke() ?? mRelativeDirectory; }
            set
            {
                string normalized;
                if (IsRelative(value))
                {
                    if (IsMobile)
                    {
                        normalized = "./" + value;
                    }
                    else
                    {
                        normalized = ExeLocation + value;
                    }
                }
                else
                {
                    normalized = value.Replace('/', Path.DirectorySeparatorChar)
                        .Replace('\\', Path.DirectorySeparatorChar);
                }

                if (RelativeDirectoryWriter?.Invoke(normalized) == true)
                {
                    return;
                }
                mRelativeDirectory = normalized;
            }
        }

        #endregion

        #region Delegates

        /// <summary>
        /// Host stream hook (a .gumpkg bundle, a zip, a mobile asset store). <see cref="GetStreamForFile"/>
        /// asks it before disk, so a file it serves wins over a loose copy at the same path. To let
        /// disk serve a file the hook doesn't have, return null or throw
        /// <see cref="FileNotFoundException"/> or <see cref="DirectoryNotFoundException"/>; any other
        /// exception fails the read.
        /// </summary>
        public static Func<string, Stream>? CustomGetStreamFromFile;

        #endregion

        #region Methods

        static XmlSerializerNamespaces xmlNamespaces = new XmlSerializerNamespaces();
        static FileManager()
        {
            xmlNamespaces.Add("xsd", "http://www.w3.org/2001/XMLSchema");
            xmlNamespaces.Add("xsi", "http://www.w3.org/2001/XMLSchema-instance");
        }


#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static bool AreSaveObjectsEqual<T>(T first, T second)
        {
            string firstAsString;
            string secondAsString;

            XmlSerialize(first, out firstAsString);
            XmlSerialize(second, out secondAsString);

            return firstAsString == secondAsString;
        }

#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static T CloneSaveObject<T>(T objectToClone)
        {
            string container;

            XmlSerialize(objectToClone, out container);

            XmlSerializer serializer = GetXmlSerializer(typeof(T));// new XmlSerializer(type);

            return (T)serializer.Deserialize(new StringReader(container))!;
        }

#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static T CloneSaveObjectCast<U, T>(U objectToClone)
        {
            string container;

            XmlSerialize(objectToClone, out container);

            XmlSerializer serializer = GetXmlSerializer(typeof(T));// new XmlSerializer(type);

            return (T)serializer.Deserialize(new StringReader(container))!;
        }

        public static bool FileExists(string fileName)
        {
            return FileExists(fileName, false);
        }


        public static bool FileExists(string fileName, bool ignoreExtensions)
        {
            fileName = Standardize(fileName, preserveCase: true, makeAbsolute: true);
            if (IsRefusedPath(fileName))
            {
                return false;
            }
            if (!ignoreExtensions)
            {
                if (IsMobile)
                {
                    try
                    {
                        if (fileName.StartsWith(".\\", StringComparison.Ordinal) ||
                            fileName.StartsWith("./", StringComparison.Ordinal))
                        {
                            fileName = fileName.Substring(2);
                        }
                        using (var stream = CustomGetStreamFromFile?.Invoke(fileName))
                        {
                            return stream != null;
                        }
                    }
                    catch
                    {
                        return false;
                    }
                }
                else
                {
                    if (ResolveExistingFilePath(fileName) != null)
                    {
                        return true;
                    }

                    // A host (e.g. Gum's own bundle loader, or a game-installed asset zip)
                    // may resolve files that aren't on the real filesystem. Probe through
                    // the same seam GetStreamForFile uses so consumers like the deferred-
                    // font loader (CustomSetPropertyOnRenderable.GetFontFromBitmapFontFile)
                    // see bundled .fnt files as existing instead of silently substituting
                    // the default font.
                    if (CustomGetStreamFromFile != null)
                    {
                        try
                        {
                            using var stream = CustomGetStreamFromFile(fileName);
                            return stream != null;
                        }
                        // IOException covers FileNotFound and DirectoryNotFound, plus the web hook's
                        // failed HTTP request for a file the server doesn't have.
                        catch (IOException) { return false; }
                    }

                    return false;
                }
            }
            else
            {
                // This takes a little bit of work
                string fileWithoutExtension = FileManager.RemoveExtension(fileName);

                List<string> filesInDirectory = GetAllFilesInDirectory(
                    FileManager.GetDirectory(fileName),
                    null,
                    0);

                for (int i = 0; i < filesInDirectory.Count; i++)
                {
                    if (filesInDirectory[i] == fileName ||
                        FileManager.RemoveExtension(filesInDirectory[i]) == fileWithoutExtension)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public static bool DirectoryExists(string directory)
        {
            directory = Standardize(directory, true, true);

            return Directory.Exists(directory);
        }

        public static string FromFileText(string fileName)
        {
            Encoding encoding = Encoding.Default;
            return FromFileText(fileName, encoding);
        }

        public static string FromFileText(string fileName, Encoding encoding)
        {
            string containedText = "";

            if (IsRelative(fileName))
            {
                fileName = RelativeDirectory + fileName;
            }

            // Don't strip a leading "./" here: on mobile that's the only signal that fileName is
            // already resolved. GetStreamForFile does its own IsRelative check, so stripping it
            // first makes an already-resolved path look relative again and re-prepends
            // RelativeDirectory, doubling it (#4548). GetStreamForFile hands the "./"-marked path
            // to CustomGetStreamFromFile unchanged; the host-installed hook is what strips it,
            // immediately before the real OS call.

            // Creating a filestream then using that enables us to open files that are open by other apps.
            using (var fileStream = GetStreamForFile(fileName))
            {
                using (System.IO.StreamReader sr = new StreamReader(fileStream, encoding))
                {
                    containedText = sr.ReadToEnd();
                    sr.Close();
                }
            }

            return containedText;
        }




        public static string GetDirectory(string fileName)
        {
            string directoryToReturn = "";

            if (fileName == null)
            {
                throw new Exception("The fileName passed to GetDirectory is null.  Non-null is required");
            }

            int lastIndex = System.Math.Max(
                fileName.LastIndexOf('/'), fileName.LastIndexOf('\\'));

            if (lastIndex == fileName.Length - 1)
            {
                // If this happens then fileName is actually a directory.
                // So we should return the parent directory of the argument.

                // A single-character root (e.g. "/" on Unix) has no character before its trailing
                // separator to search from - LastIndexOf(char, negative startIndex) throws rather
                // than reporting "not found", so treat that case as no-parent-found directly.
                int searchStartIndex = fileName.Length - 2;
                lastIndex = searchStartIndex < 0
                    ? -1
                    : System.Math.Max(
                        fileName.LastIndexOf('/', searchStartIndex),
                        fileName.LastIndexOf('\\', searchStartIndex));
            }

            if (lastIndex != -1)
            {
                //bool isFtp = false;

                //if (FileManager.IsUrl(fileName) || isFtp)
                //{
                //    // don't standardize URLs - they're case sensitive!!!

                //}
                //else
                //{
                //    return FileManager.Standardize(fileName.Substring(0, lastIndex + 1));
                //}
                directoryToReturn = fileName.Substring(0, lastIndex + 1);

            }
            else
            {
                directoryToReturn = ""; // there was no directory found.
            }

            return directoryToReturn;
        }

        /// <summary>
        /// Returns the extension in a filename.
        /// </summary>
        /// <remarks>
        /// The extension returned will not contain a period.
        /// 
        /// <para>
        /// <code>
        /// // this code returns a string containing "png", not ".png"
        /// FileManager.GetExtension(@"FolderName/myImage.png");
        /// </code>
        /// </para>
        /// </remarks>
        /// <param name="fileName">The filename.</param>
        /// <returns>Returns the extension or an empty string if no period is found in the filename.</returns>
        public static string GetExtension(string fileName)
        {
            try
            {
                if (fileName == null)
                {
                    return "";
                }


                // char overloads, so all three are ordinal. LastIndexOf(string) compares by the
                // current culture, and a culture-sensitive search for a separator can report a
                // position past the final dot - which made this return "" for every path on some
                // machines, and silently emptied every extension-filtered file search.
                int dotIndex = fileName.LastIndexOf('.');
                int lastSlash = fileName.LastIndexOf('/');
                int lastBackSlash = fileName.LastIndexOf('\\');

                if (dotIndex != -1)
                {
                    bool hasDotSlash = false;

                    if (dotIndex == fileName.Length - 1 || lastSlash > dotIndex || lastBackSlash > dotIndex)
                    {
                        return "";
                    }




                    if (dotIndex < fileName.Length - 1 && (fileName[dotIndex + 1] == '/' || fileName[dotIndex + 1] == '\\'))
                    {
                        hasDotSlash = true;
                    }

                    if (hasDotSlash)
                    {
                        return "";
                    }
                    else
                    {
                        return fileName.Substring(dotIndex + 1, fileName.Length - (dotIndex + 1)).ToLower();
                    }
                }
                else
                {
                    return ""; // This returns "" because calling the method with a string like "redball" should return no extension
                }
            }
            catch
            {
                //EMP: Removed to clean up Warnings
                //int m = 3;
                throw new Exception();
            }
        }






        public static string? GetWordAfter(string stringToStartAfter, string entireString)
        {
            return GetWordAfter(stringToStartAfter, entireString, 0);
        }

        static char[] WhitespaceChars = new char[] { ' ', '\n', '\t', '\r' };
        public static string? GetWordAfter(string stringToStartAfter, string entireString, int indexToStartAt)
        {
            int indexOf = entireString.IndexOf(stringToStartAfter, indexToStartAt);
            if (indexOf != -1)
            {
                int startOfWord = indexOf + stringToStartAfter.Length;

                // Let's not count the start of the word if it's a newline
                while (entireString[startOfWord] == WhitespaceChars[0] ||
                    entireString[startOfWord] == WhitespaceChars[1] ||
                    entireString[startOfWord] == WhitespaceChars[2] ||
                    entireString[startOfWord] == WhitespaceChars[3])
                {
                    startOfWord++;
                }

                int endOfWord = entireString.IndexOfAny(WhitespaceChars, startOfWord);

                return entireString.Substring(startOfWord, endOfWord - startOfWord);
            }
            else
            {
                return null;
            }

        }


        public static bool IsRelative(string fileName)
        {
            bool relative = false;

            if (fileName == null)
            {
                throw new System.ArgumentException("Cannot check if a null file name is relative.");
            }

            // Gum treats '\' as a separator on every OS, so a network path written on Windows
            // (\\server\share) stays rooted on macOS and Linux too, where .NET sees it as relative.
            // Resolving it against RelativeDirectory would hide it from IsRefusedPath (#8949).
            if (fileName.Length >= 2 && (fileName[0] == '\\' || fileName[0] == '/') && (fileName[1] == '\\' || fileName[1] == '/'))
            {
                return false;
            }

            if (IsMobile)
            {
                // Justin Johnson 6/6/2017: this compiler flagged code might be eliminated now that 
                // this whole method is more cross platform friendly!
                if (fileName.Length > 1 && fileName[0] == '.' && (fileName[1] == '/' || fileName[1] == '\\'))
                    return false;
                else
                    return true;
            }
            else
            {
                if (IsUrl(fileName))
                {
                    relative = false;
                }
                else
                if (fileName.StartsWith(ExeLocation))
                {
                    relative = false;
                }
                else if (fileName == String.Empty)
                {
                    relative = true; // it doesn't have a prefix so it's technically relative:
                }
                else if (fileName.Length < 1 || !Path.IsPathRooted(fileName))
                {
                    // On linux and mac, we need to still check if it has a root:
                    var root = Path.GetPathRoot(fileName);


                    relative = string.IsNullOrWhiteSpace(root);
                }
            }

            return relative;
        }


        public static bool IsRelativeTo(string fileName, string directory)
        {
            directory = RemoveDotDotSlash(directory);
            if (!IsRelative(fileName))
            {
                // the filename is an absolute path

                if (!IsRelative(directory))
                {
                    // just have to make sure that the filename includes the path
                    fileName = fileName.ToLower().Replace('\\', '/');
                    directory = directory.ToLower().Replace('\\', '/');


                    if (directory.EndsWith("/", StringComparison.Ordinal) == false)
                    {
                        // Do this to simplify the code below by allowing a "contains" call
                        directory += "/";
                    }


                    return fileName.IndexOf(directory) == 0;
                }
            }
            else // fileName is relative
            {
                if (IsRelative(directory))
                {
                    // both are relative, so let's make em full and see what happens
                    string fullFileName = FileManager.Standardize(fileName);
                    string fullDirectory = FileManager.Standardize(directory);

                    return IsRelativeTo(fullFileName, fullDirectory);

                }
            }
            return false;
        }



        public static string MakeAbsolute(string pathToMakeAbsolute)
        {
            if (IsRelative(pathToMakeAbsolute) == false)
            {
                throw new ArgumentException("The path is already absolute: " + pathToMakeAbsolute);
            }

            return Standardize(pathToMakeAbsolute, true, true);// RelativeDirectory + pathToMakeAbsolute;
        }

        /// <summary>
        /// Rebases an executable-relative absolute path onto the sibling <c>Contents/Resources/</c>
        /// directory of a macOS <c>.app</c> bundle. In a bundle the executable lives in
        /// <c>&lt;Bundle&gt;.app/Contents/MacOS/</c> but loose content typically ships in
        /// <c>&lt;Bundle&gt;.app/Contents/Resources/</c>, so a path resolved relative to the executable
        /// directory will not find content that was placed in Resources (issue #731).
        /// </summary>
        /// <param name="absolutePath">An absolute path that was resolved relative to the executable directory.</param>
        /// <param name="exeDirectory">The executable directory (typically <see cref="ExeLocation"/>), expected to end in <c>Contents/MacOS/</c>.</param>
        /// <returns>
        /// The equivalent path under <c>Contents/Resources/</c>, or <see langword="null"/> if
        /// <paramref name="exeDirectory"/> is not a <c>Contents/MacOS/</c> bundle directory or
        /// <paramref name="absolutePath"/> does not live under it. This is pure path math with no OS or
        /// filesystem dependency; callers gate invocation on macOS and probe the returned path's existence.
        /// </returns>
        public static string? GetMacOSBundleResourcesPath(string absolutePath, string exeDirectory)
        {
            if (string.IsNullOrEmpty(absolutePath) || string.IsNullOrEmpty(exeDirectory))
            {
                return null;
            }

            char separator = Path.DirectorySeparatorChar;
            absolutePath = absolutePath.Replace('\\', separator).Replace('/', separator);
            exeDirectory = exeDirectory.Replace('\\', separator).Replace('/', separator);

            string macOsSuffix = $"{separator}Contents{separator}MacOS{separator}";
            if (!exeDirectory.EndsWith(macOsSuffix, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            // Only rebase paths that actually resolve under the executable directory.
            if (!absolutePath.StartsWith(exeDirectory, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string resourcesDirectory = exeDirectory.Substring(0, exeDirectory.Length - macOsSuffix.Length)
                + $"{separator}Contents{separator}Resources{separator}";
            return resourcesDirectory + absolutePath.Substring(exeDirectory.Length);
        }

        /// <summary>
        /// <paramref name="path"/> as a project stores a file reference: relative to <paramref name="directory"/>
        /// and with forward slashes, since a backslash is a file-name character on macOS and Linux. A URL is
        /// returned as is, and a null <paramref name="directory"/> (an unsaved project) leaves an absolute path absolute.
        /// </summary>
        public static string ToStoredFilePath(string path, string? directory)
        {
            if (string.IsNullOrEmpty(path) || IsUrl(path))
            {
                return path;
            }

            if (!string.IsNullOrEmpty(directory) && !IsRelative(path))
            {
                path = MakeRelative(path, directory!, preserveCase: true);
            }

            return path.Replace('\\', '/');
        }

        public static string MakeRelative(string pathToMakeRelative, string pathToMakeRelativeTo)
        {
            return MakeRelative(pathToMakeRelative, pathToMakeRelativeTo, false);
        }

        public static string MakeRelative(string pathToMakeRelative, string pathToMakeRelativeTo, bool preserveCase)
        {
            // If it's a URL we can't make it relative
            if (IsUrl(pathToMakeRelative))
            {
                return pathToMakeRelative;
            }

            if (string.IsNullOrEmpty(pathToMakeRelative) == false)
            {
                pathToMakeRelative = FileManager.Standardize(pathToMakeRelative, preserveCase);
                pathToMakeRelativeTo = FileManager.Standardize(pathToMakeRelativeTo, preserveCase);

                // Use the old method if we can
                if (pathToMakeRelative.StartsWith(pathToMakeRelativeTo, StringComparison.OrdinalIgnoreCase))
                {
                    pathToMakeRelative = pathToMakeRelative.Substring(pathToMakeRelativeTo.Length);
                }
                else
                {
                    // Otherwise, we have to use the new method to identify the common root

                    // Split the path strings
                    string[] path = pathToMakeRelative.Split(System.IO.Path.DirectorySeparatorChar);
                    string[] relpath = pathToMakeRelativeTo.Split(System.IO.Path.DirectorySeparatorChar);

                    string relativepath = string.Empty;

                    // build the new path
                    int start = 0;
                    while (start < path.Length && start < relpath.Length && path[start].Equals(relpath[start], StringComparison.OrdinalIgnoreCase))
                    {
                        start++;
                    }

                    // If start is 0, they aren't on the same drive, so there is no way to make the path relative without it being absolute
                    if (start != 0)
                    {
                        // add .. for every directory left in the relative path, this is the shared root
                        for (int i = start; i < relpath.Length; i++)
                        {
                            if (relpath[i] != string.Empty)
                                relativepath += @".." + System.IO.Path.DirectorySeparatorChar;
                        }

                        // if the current relative path is still empty, and there are more than one entries left in the path,
                        // the file is in a subdirectory.  Start with ./
                        if (relativepath == string.Empty && path.Length - start > 0)
                        {
                            relativepath += @"./";
                        }

                        // add the rest of the path
                        for (int i = start; i < path.Length; i++)
                        {
                            relativepath += path[i];
                            if (i < path.Length - 1) relativepath += System.IO.Path.DirectorySeparatorChar;
                        }

                        pathToMakeRelative = relativepath;
                    }
                }
                if (pathToMakeRelative.StartsWith("\\", StringComparison.Ordinal) ||
                    pathToMakeRelative.StartsWith("/", StringComparison.Ordinal))
                {
                    pathToMakeRelative = pathToMakeRelative.Substring(1);
                }
            }



            return pathToMakeRelative;

        }

        /// <summary>
        /// Converts every separator to <see cref="Path.DirectorySeparatorChar"/> and collapses ".", ".." and empty
        /// segments, so two spellings of one file give one string ("content/a/../b.png" is "content/b.png").
        /// The leading separators are kept, a ".." above a root is dropped, a ".." a relative path cannot resolve
        /// stays, and a path that names a directory through a trailing "." or ".." ends with a separator.
        /// A leading "./" stays, because on mobile it marks a path that is already resolved (#4548). A URL only
        /// has its separators converted.
        /// </summary>
        public static string RemoveDotDotSlash(string fileNameToFix)
        {
            char separator = Path.DirectorySeparatorChar;
            fileNameToFix = fileNameToFix.Replace('\\', separator).Replace('/', separator);

            // Every segment that needs collapsing follows a separator or starts the path.
            if (!fileNameToFix.StartsWith(".", StringComparison.Ordinal) &&
                fileNameToFix.IndexOf(separator + ".", StringComparison.Ordinal) < 0 &&
                fileNameToFix.IndexOf(new string(separator, 2), StringComparison.Ordinal) < 0)
            {
                return fileNameToFix;
            }
            if (IsUrl(fileNameToFix))
            {
                return fileNameToFix;
            }

            int prefixLength = 0;
            while (prefixLength < fileNameToFix.Length && fileNameToFix[prefixLength] == separator)
            {
                prefixLength++;
            }
            bool isRooted = prefixLength > 0;
            string[] segments = fileNameToFix.Substring(prefixLength).Split(separator);

            List<string> kept = new List<string>(segments.Length);
            // The leading "./" marker or a drive ("C:") is never removed by a "..".
            int unremovableCount = 0;
            bool endsInDirectory = false;
            for (int i = 0; i < segments.Length; i++)
            {
                string segment = segments[i];
                endsInDirectory = false;
                if (segment.Length == 0)
                {
                    endsInDirectory = true;
                }
                else if (segment == ".")
                {
                    if (i == 0 && !isRooted)
                    {
                        kept.Add(segment);
                        unremovableCount = 1;
                    }
                    else
                    {
                        endsInDirectory = true;
                    }
                }
                else if (segment == "..")
                {
                    if (kept.Count > unremovableCount && kept[kept.Count - 1] != "..")
                    {
                        kept.RemoveAt(kept.Count - 1);
                        endsInDirectory = true;
                    }
                    else if (isRooted)
                    {
                        endsInDirectory = true;
                    }
                    else
                    {
                        kept.Add(segment);
                    }
                }
                else
                {
                    if (i == 0 && !isRooted && segment.Length == 2 && segment[1] == ':')
                    {
                        isRooted = true;
                        unremovableCount = 1;
                    }
                    kept.Add(segment);
                }
            }

            string result = fileNameToFix.Substring(0, prefixLength) + string.Join(separator.ToString(), kept);
            if (endsInDirectory && kept.Count > 0)
            {
                result += separator;
            }
            return result;
        }

        #region XML Docs
        /// <summary>
        /// Returns the fileName without an extension, or makes no changes if fileName has no extension.
        /// </summary>
        /// <param name="fileName">The file name.</param>
        /// <returns>The file name with extension removed if an extension existed.</returns>
        #endregion
        public static string RemoveExtension(string fileName)
        {
            int extensionLength = GetExtension(fileName).Length;

            if (extensionLength == 0)
                return fileName;

            if (fileName.Length > extensionLength && fileName[fileName.Length - (extensionLength + 1)] == '.')
                return fileName.Substring(0, fileName.Length - (extensionLength + 1));
            else
                return fileName;
        }


        #region XML Docs
        /// <summary>
        /// Modifies the fileName by removing its path, or makes no changes if the fileName has no path.
        /// </summary>
        /// <param name="fileName">The file name to change</param>
        #endregion
        public static void RemovePath(ref string fileName)
        {
            int indexOf1 = fileName.LastIndexOf('/', fileName.Length - 1, fileName.Length);
            if (indexOf1 == fileName.Length - 1 && fileName.Length > 1)
            {
                indexOf1 = fileName.LastIndexOf('/', fileName.Length - 2, fileName.Length - 1);
            }

            int indexOf2 = fileName.LastIndexOf('\\', fileName.Length - 1, fileName.Length);
            if (indexOf2 == fileName.Length - 1 && fileName.Length > 1)
            {
                indexOf2 = fileName.LastIndexOf('\\', fileName.Length - 2, fileName.Length - 1);
            }


            if (indexOf1 > indexOf2)
                fileName = fileName.Remove(0, indexOf1 + 1);
            else if (indexOf2 != -1)
                fileName = fileName.Remove(0, indexOf2 + 1);
        }

        #region XML Docs
        /// <summary>
        /// Returns the fileName without a path, or makes no changes if the fileName has no path.
        /// </summary>
        /// <param name="fileName">The file name.</param>
        /// <returns>The modified fileName if a path is found.</returns>
        #endregion
        public static string RemovePath(string fileName)
        {
            RemovePath(ref fileName);

            return fileName;
        }



        public static string Standardize(string fileName, bool preserveCase = false, bool makeAbsolute = false)
        {
            // Justin Johnson 6/6/2017:
            // This used to normalize everything to backslashes, which is
            // the opposite of FRB and breaks Mac and other platforms.
            // Method revised to standardize on forward slash

            var newFileName = fileName;

            if (makeAbsolute)
            {
                if (IsRelative(newFileName))
                {
                    newFileName = Path.Combine(RelativeDirectory, newFileName);
                }
            }

            if (!preserveCase)
            {
                newFileName = newFileName.ToLower();
            }

            // normalize slash direction
            newFileName = newFileName.Replace('\\', Path.DirectorySeparatorChar)
                .Replace('/', Path.DirectorySeparatorChar);

            if (newFileName.Contains(".." + Path.DirectorySeparatorChar))
            {
                newFileName = RemoveDotDotSlash(newFileName);
            }

            return newFileName;
        }


#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static T XmlDeserialize<T>(string fileName)
        {
            T objectToReturn = default(T)!;


            //if (FileManager.IsRelative(fileName))
            //    fileName = FileManager.RelativeDirectory + fileName;




            //ThrowExceptionIfFileDoesntExist(fileName);


            // Don't strip a leading "./" here: on mobile that's the only signal that fileName is
            // already resolved. GetStreamForFile does its own IsRelative check, so stripping it
            // first makes an already-resolved path look relative again and re-prepends
            // RelativeDirectory, doubling it (#4548). GetStreamForFile hands the "./"-marked path
            // to CustomGetStreamFromFile unchanged; the host-installed hook is what strips it,
            // immediately before the real OS call.

            using (Stream stream = GetStreamForFile(fileName))
            {
                try
                {
                    objectToReturn = XmlDeserializeFromStream<T>(stream);
                }
                catch (Exception e)
                {
                    throw new IOException("Could not deserialize the XML file"
                        + Environment.NewLine + fileName, e);
                }
                stream.Close();
            }

            return objectToReturn;
        }

        public static Stream GetStreamForFile(string fileName)
        {

            try
            {
                // Normalize the same way FileExists does BEFORE handing off, for both the hook and
                // the disk read. Callers commonly do FileExists(p) then GetStreamForFile(p); if the
                // two disagreed on path shape (separators, "..", relative vs absolute), the hook
                // would see two different strings for the same logical file — the bug behind
                // ".ganx FileExists succeeds, then XmlDeserialize 404s" on Blazor WASM (#5222).
                if (!IsUrl(fileName))
                {
                    fileName = Standardize(fileName, preserveCase: true, makeAbsolute: true);
                }

                if (IsRefusedPath(fileName))
                {
                    throw new FileNotFoundException($"Refused to open a network or device path: {fileName}", fileName);
                }

                if (CustomGetStreamFromFile == null)
                {
                    // Let OpenRead throw its FileNotFound/DirectoryNotFound for a missing file.
                    return TryOpenFromDisk(fileName) ?? File.OpenRead(fileName);
                }

                // The hook wins when it has the file, so a loaded .gumpkg overrides stale loose
                // copies next to it. A hook that serves only its own content (a bundle, a zip) misses
                // any other file, so fall back to disk: FileExists reports a loose file as existing,
                // and reading it must not fail just because a hook is installed (#5225).
                Exception hookMiss;
                try
                {
                    Stream? customStream = CustomGetStreamFromFile(fileName);
                    if (customStream != null)
                    {
                        return customStream;
                    }
                    hookMiss = new FileNotFoundException($"CustomGetStreamFromFile returned null for {fileName}", fileName);
                }
                catch (FileNotFoundException e) { hookMiss = e; }
                catch (DirectoryNotFoundException e) { hookMiss = e; }

                return TryOpenFromDisk(fileName) ?? throw hookMiss;
            }
            catch (Exception e)
            {
                throw new IOException("Could not get the stream for the file " + fileName, e);
            }
        }

        /// <summary>
        /// Asks <see cref="CustomGetStreamFromFile"/> for <paramref name="fileName"/>, standardized the
        /// way <see cref="GetStreamForFile"/> does. Returns <see langword="null"/> when no hook is
        /// installed or the hook doesn't have the file (null result, <see cref="FileNotFoundException"/>
        /// or <see cref="DirectoryNotFoundException"/>). Does not touch disk.
        /// </summary>
        public static Stream? TryOpenFromHook(string fileName)
        {
            Func<string, Stream>? hook = CustomGetStreamFromFile;
            if (hook == null)
            {
                return null;
            }

            if (!IsUrl(fileName))
            {
                fileName = Standardize(fileName, preserveCase: true, makeAbsolute: true);
            }

            try
            {
                return hook(fileName);
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        /// <summary>
        /// Opens <paramref name="fileName"/> from disk, falling back to the macOS <c>.app</c>
        /// <c>Contents/Resources/</c> copy (see <see cref="ResolveExistingFilePath"/>). Returns
        /// <see langword="null"/> when neither exists. Does not consult <see cref="CustomGetStreamFromFile"/>.
        /// </summary>
        public static Stream? TryOpenFromDisk(string fileName)
        {
            string? path = ResolveExistingFilePath(fileName);
            return path == null ? null : File.OpenRead(path);
        }

        /// <summary>
        /// Returns <paramref name="path"/> if the file exists, otherwise its macOS <c>.app</c>
        /// <c>Contents/Resources/</c> equivalent if that exists, otherwise <see langword="null"/>.
        /// Every runtime read of content from disk goes through this so the bundle fallback lives
        /// in one place (issues #731, #5415).
        /// </summary>
        public static string? ResolveExistingFilePath(string path) => ResolveExisting(path, File.Exists);

        /// <summary>
        /// The directory counterpart of <see cref="ResolveExistingFilePath"/>.
        /// </summary>
        public static string? ResolveExistingDirectoryPath(string path) => ResolveExisting(path, Directory.Exists);

        private static string? ResolveExisting(string path, Func<string, bool> exists)
        {
            if (IsRefusedPath(path))
            {
                return null;
            }
            if (exists(path))
            {
                return path;
            }

            // In a macOS .app bundle the executable is in Contents/MacOS/ but loose content ships in
            // Contents/Resources/, so a path anchored on the executable directory is retried there.
            string? exeDirectory = MacOSBundleExecutableDirectory;
            if (exeDirectory != null)
            {
                string? resourcesPath = GetMacOSBundleResourcesPath(path, exeDirectory);
                if (resourcesPath != null && exists(resourcesPath))
                {
                    return resourcesPath;
                }
            }
            return null;
        }

        /// <summary>
        /// Replaces the executable directory used for the macOS bundle fallback, on any OS. Tests
        /// set it to a fake <c>Contents/MacOS/</c> folder; null restores the real behavior.
        /// </summary>
        internal static string? MacOSBundleExecutableDirectoryOverride { get; set; }

        private static string? MacOSBundleExecutableDirectory
        {
            get
            {
                if (MacOSBundleExecutableDirectoryOverride != null)
                {
                    return MacOSBundleExecutableDirectoryOverride;
                }
#if NET6_0_OR_GREATER
                return System.OperatingSystem.IsMacOS() ? ExeLocation : null;
#else
                return null;
#endif
            }
        }

#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static T XmlDeserializeFromStream<T>(Stream stream)
        {
            Type type = typeof(T);

            XmlSerializer serializer = GetXmlSerializer(type);

            // XmlSerializer returns null only for an xsi:nil root.
            T objectToReturn = (T)serializer.Deserialize(stream)!;

            return objectToReturn;
        }



#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static XmlSerializer GetXmlSerializer(Type type)
        {
            lock (mXmlSerializers)
            {
                if (mXmlSerializers.ContainsKey(type))
                {
                    return mXmlSerializers[type];
                }
                else
                {

                    // For info on this block, see:
                    // http://stackoverflow.com/questions/1127431/xmlserializer-giving-filenotfoundexception-at-constructor
#if DEBUG
                    XmlSerializer newSerializer = XmlSerializer.FromTypes(new[] { type })[0]!;
#else
                XmlSerializer newSerializer = new XmlSerializer(type);
#endif
                    mXmlSerializers.Add(type, newSerializer);
                    return newSerializer;
                }
            }
        }



        public static bool DoesFileHaveSvnConflict(string fileName)
        {
            string fileContents = FromFileText(fileName);
            // This is how SVN marks conflicts, and we want to check for both <<<<<<< and ======= just in case one or the other happens to appear in a string somewhere.
            return fileContents.Contains("<<<<<<<") && fileContents.Contains("=======");
        }


#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static void XmlSerialize<T>(T objectToSerialize, out string stringToSerializeTo)
        {
            MemoryStream memoryStream = new MemoryStream();

            XmlSerializer serializer = GetXmlSerializer(typeof(T));

            serializer.Serialize(memoryStream, objectToSerialize);


#if MONODROID

            byte[] asBytes = memoryStream.ToArray();

            stringToSerializeTo = System.Text.Encoding.UTF8.GetString(asBytes, 0, asBytes.Length);
#else

            stringToSerializeTo = System.Text.Encoding.UTF8.GetString(memoryStream.ToArray());
#endif

        }
        #endregion
    }


    public static partial class FileManager
    {
        /// <summary>
        /// The per-user application data folder with a trailing separator. The folder is created if
        /// it does not exist yet (a fresh Linux account has no ~/.config), since GetFolderPath returns
        /// an empty string for a missing folder.
        /// </summary>
        public static string UserApplicationData =>
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create) + Path.DirectorySeparatorChar;

        public static void CopyFilesRecursively(string source, string target)
        {
            DirectoryInfo sourceDirectory = new DirectoryInfo(source);
            DirectoryInfo targetDirectory = new DirectoryInfo(target);

            CopyFilesRecursively(sourceDirectory, targetDirectory);
        }
        public static void CopyFilesRecursively(DirectoryInfo source, DirectoryInfo target)
        {
            if (!Directory.Exists(target.FullName))
            {
                Directory.CreateDirectory(target.FullName);
            }

            foreach (DirectoryInfo dir in source.GetDirectories())
            {
                CopyFilesRecursively(dir, target.CreateSubdirectory(dir.Name));
            }
            foreach (FileInfo file in source.GetFiles())
            {
                file.CopyTo(Path.Combine(target.FullName, file.Name), true);
            }
        }
        private static void CreateDirectory(string targetFileName)
        {
            string directory = FileManager.GetDirectory(targetFileName);

            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }

        public static void DeleteDirectory(string dir)
        {
            if (!System.IO.Directory.Exists(dir)) return;

            ClearDirectoryContents(dir);

            System.IO.Directory.Delete(dir);
        }

        /// <summary>
        /// Deletes everything inside <paramref name="dir"/> but leaves the directory itself in place.
        /// </summary>
        public static void ClearDirectoryContents(string dir)
        {
            System.IO.DirectoryInfo info = new System.IO.DirectoryInfo(dir);
            if (!info.Exists) return;

            // Set the folder to NORMAL so it doesn't retain READONLY or ARCHIVE attributes
            // This happens because of OneDrive
            // Shouldn't matter if we change the attributes, we're going to delete the contents anyways
            info.Attributes = FileAttributes.Normal;

            string[] files = System.IO.Directory.GetFiles(dir);
            for (int i = 0; i < files.Length; i++)
            {
                System.IO.File.Delete(files[i]);
            }

            string[] dirs = System.IO.Directory.GetDirectories(dir);
            for (int i = 0; i < dirs.Length; i++)
            {
                DeleteDirectory(dirs[i]);
            }
        }

        private static bool DeleteTargetFileIfExists(string targetFileName)
        {
            bool succeeded = true;

            if (FileManager.FileExists(targetFileName))
            {
                File.Delete(targetFileName);
            }
            return succeeded;
        }

        public static string FindAndAddExtension(string fileName)
        {
            fileName = Standardize(fileName, preserveCase: true);
            // This takes a little bit of work
            string fileWithoutExtension = FileManager.RemoveExtension(fileName);

            List<string> filesInDirectory = GetAllFilesInDirectory(
                FileManager.GetDirectory(fileName),
                null,
                0);

            for (int i = 0; i < filesInDirectory.Count; i++)
            {
                if (filesInDirectory[i] == fileName ||
                    FileManager.RemoveExtension(filesInDirectory[i]) == fileWithoutExtension)
                {
                    return filesInDirectory[i];
                }
            }

            return fileName;
        }
        public static byte[] FromFileBytes(string fileName)
        {
            byte[] bytesToReturn;
            using (FileStream fileStream = new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                bytesToReturn = new byte[fileStream.Length];

                fileStream.Read(bytesToReturn, 0, bytesToReturn.Length);
            }

            return bytesToReturn;

        }
        /// <summary>
        /// Returns a List containing all files which match the fileType argument which are 
        /// in the directory argument or a subfolder.  This recurs, returning all files.
        /// </summary>
        /// <param name="directory">String representing the directory to search.  If an empty
        /// string is passed, the method will search starting in the directory holding the .exe.</param>
        /// <param name="fileType">The file type to search for specified as an extension.  The extension
        /// can either have a period or not.  That is ".jpg" and "jpg" are both valid fileType arguments.  An empty
        /// or null value for this parameter will return all files regardless of file type.</param>
        /// <returns>A list containing all of the files found which match the fileType.</returns>
        public static List<string> GetAllFilesInDirectory(string directory, string? fileType)
        {
            return GetAllFilesInDirectory(directory, fileType, int.MaxValue);

        }

        /// <summary>
        /// Returns a List containing all files which match the fileType argument which are within
        /// the depthToSearch folder range relative to the directory argument.
        /// </summary>
        /// <param name="directory">String representing the directory to search.  If an empty
        /// string is passed, the method will search starting in the directory holding the .exe.</param>
        /// <param name="fileType">The file type to search for specified as an extension.  The extension
        /// can either have a period or not.  That is ".jpg" and "jpg" are both valid fileType arguments.  An empty
        /// or null value for this parameter will return all files regardless of file type.</param>
        /// <param name="depthToSearch">The depth to search through.  If the depthToSearch
        /// is 0, only the argument directory will be searched. To search infinte depth, use int.MaxValue</param>
        /// <returns>A list containing all of the files found which match the fileType.</returns>
        public static List<string> GetAllFilesInDirectory(string directory, string? fileType, int depthToSearch)
        {
            List<string> arrayToReturn = new List<string>();

            GetAllFilesInDirectory(directory, fileType, depthToSearch, arrayToReturn);

            return arrayToReturn;
        }


        public static void GetAllFilesInDirectory(string directory, string? fileType, int depthToSearch, List<string> arrayToReturn)
        {
            if (!Directory.Exists(directory))
            {
                return;
            }
            //if (directory == "")
            //    directory = mRelativeDirectory;

            if (directory.EndsWith(@"\", StringComparison.Ordinal) == false &&
                directory.EndsWith("/", StringComparison.Ordinal) == false)
            {
                directory += @"/";
            }

            // if they passed in a fileType which begins with a period (like ".jpg"), then
            // remove the period so only the extension remains.  That is, convert
            // ".jpg" to "jpg"
            if (fileType != null && fileType.Length > 0 && fileType[0] == '.')
                fileType = fileType.Substring(1);

            string[] files = System.IO.Directory.GetFiles(directory);
            string[] directories = System.IO.Directory.GetDirectories(directory);

            if (string.IsNullOrEmpty(fileType))
            {
                for (int i = 0; i < files.Length; i++)
                {
                    files[i] = FileManager.Standardize(files[i], preserveCase: true);
                }
                arrayToReturn.AddRange(files);
            }
            else
            {
                int fileCount = files.Length;

                for (int i = 0; i < fileCount; i++)
                {
                    string file = files[i];
                    if (GetExtension(file) == fileType)
                    {
                        arrayToReturn.Add(file);
                    }
                }
            }


            if (depthToSearch > 0)
            {
                int directoryCount = directories.Length;
                for (int i = 0; i < directoryCount; i++)
                {
                    string directoryChecking = directories[i];

                    GetAllFilesInDirectory(directoryChecking, fileType, depthToSearch - 1, arrayToReturn);
                }
            }
        }

        public static Stream GetStreamFromEmbeddedResource(Assembly assembly, string resourceName)
        {
            if (string.IsNullOrEmpty(resourceName))
            {
                throw new NullReferenceException("ResourceName must not be null - can't get the byte array for resource");
            }

            if (assembly == null)
            {
                throw new NullReferenceException("Assembly is null, so can't find the resource\n" + resourceName);
            }

            Stream? resourceStream = assembly.GetManifestResourceStream(resourceName);

            if (resourceStream == null)
            {
                string message = "Could not find a resource stream for\n" + resourceName + "\n but found " +
                    "the following names:\n\n";

                foreach (string containedResource in assembly.GetManifestResourceNames())
                {
                    message += containedResource + "\n";
                }


                throw new NullReferenceException(message);
            }

            return resourceStream;
        }

        public static string GetStringFromEmbeddedResource(Assembly assembly, string resourceName)
        {
            var resourceStream = GetStreamFromEmbeddedResource(assembly, resourceName);

            using (resourceStream)
            {
                using (StreamReader reader = new StreamReader(resourceStream))
                {
                    string text = reader.ReadToEnd();
                    return text;
                }
            }
        }


        public static byte[] GetByteArrayFromEmbeddedResource(Assembly assembly, string resourceName)
        {
            if (string.IsNullOrEmpty(resourceName))
            {
                throw new NullReferenceException("ResourceName must not be null - can't get the byte array for resource");
            }

            if (assembly == null)
            {
                throw new NullReferenceException("Assembly is null, so can't find the resource\n" + resourceName);
            }

            Stream? resourceStream = assembly.GetManifestResourceStream(resourceName);

            if (resourceStream == null)
            {
                string message = "Could not find a resource stream for\n" + resourceName + "\n but found " +
                    "the following names:\n\n";

                foreach (string containedResource in assembly.GetManifestResourceNames())
                {
                    message += containedResource + "\n";
                }


                throw new NullReferenceException(message);
            }

            using (resourceStream)
            {
                byte[] buffer = new byte[resourceStream.Length];
                resourceStream.Read(buffer, 0, buffer.Length);
                resourceStream.Close();
                resourceStream.Dispose();
                return buffer;
            }
        }

        static string GetProperDirectoryCapitalization(DirectoryInfo dirInfo)
        {
            DirectoryInfo? parentDirInfo = dirInfo.Parent;
            if (null == parentDirInfo)
                return dirInfo.Name;
            return Path.Combine(GetProperDirectoryCapitalization(parentDirInfo),
                                parentDirInfo.GetDirectories(dirInfo.Name)[0].Name);
        }
        static string GetProperFilePathCapitalization(string filename)
        {
            if (FileManager.FileExists(filename))
            {
                FileInfo fileInfo = new FileInfo(filename);
                DirectoryInfo dirInfo = fileInfo.Directory!; // the file exists, so it has a directory
                return Path.Combine(GetProperDirectoryCapitalization(dirInfo),
                                    dirInfo.GetFiles(fileInfo.Name)[0].Name);
            }
            else
            {
                // August 8, 2011
                // We used to return
                // null here but I'm not
                // sure why that is a good
                // idea.  If we can't recast
                // we should just return the original
                // name.
                return filename;
            }
        }
        public static string GetRecastedFileName(string fileName)
        {
            return GetProperFilePathCapitalization(fileName);
        }
        public static string? GetRootObjectType(string fileName)
        {
            if (!File.Exists(fileName))
            {
                throw new ArgumentException("Could not find the file " + fileName, "fileName");

            }

            string? typeToReturn = null;

            using (FileStream fileStream = new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                using (System.IO.StreamReader sr = new StreamReader(fileStream))
                {
                    sr.ReadLine(); // this is the version and encoding line
                    string line = sr.ReadLine()!;

                    typeToReturn = StringFunctions.GetWordAfter("<", line);
                    sr.Close();
                }
            }

            return typeToReturn;
        }

        public static string MyDocuments
        {
            get { return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) + Path.DirectorySeparatorChar; }
        }

        public static void SaveByteArray(byte[] whatToSave, string fileName)
        {
            if (FileManager.FileExists(fileName))
            {
                File.Delete(fileName);
            }

            Directory.CreateDirectory(FileManager.GetDirectory(fileName));

            using (FileStream fs = new FileStream(fileName, FileMode.Create))
            {
                using (BinaryWriter bw = new BinaryWriter(fs))
                {
                    bw.Write(whatToSave);
                    bw.Close();
                    fs.Close();
                }
            }

        }


        public static void SaveEmbeddedResource(Assembly assembly, string resourceName, string targetFileName)
        {

            CreateDirectory(targetFileName);

            byte[] buffer = GetByteArrayFromEmbeddedResource(assembly, resourceName);

            bool succeeded = DeleteTargetFileIfExists(targetFileName);

            WriteStreamToFile(targetFileName, buffer, succeeded);
        }

        private static void WriteStreamToFile(string targetFileName, byte[] buffer, bool succeeded)
        {
            if (succeeded)
            {
                using (FileStream fs = new FileStream(targetFileName, FileMode.Create))
                {
                    using (BinaryWriter bw = new BinaryWriter(fs))
                    {
                        bw.Write(buffer);
                        bw.Close();
                        fs.Close();
                    }
                }
            }
        }


        public static void SaveText(string stringToSave, string fileName)
        {
            SaveText(stringToSave, fileName, Encoding.UTF8);
        }

        public static void SaveText(string stringToSave, string fileName, Encoding encoding)
        {
            FileInfo fileInfo = new FileInfo(fileName);

            if (!string.IsNullOrEmpty(FileManager.GetDirectory(fileName)) &&
                !Directory.Exists(FileManager.GetDirectory(fileName)))
            {
                Directory.CreateDirectory(FileManager.GetDirectory(fileName));
            }

            if (encoding == Encoding.UTF8)
            {
                StreamWriter writer = fileInfo.CreateText();

                writer.Write(stringToSave);

                writer.Close();
            }
            else
            {
                if (FileManager.FileExists(fileName))
                {
                    File.Delete(fileName);
                }

                using (FileStream fileStream = fileInfo.OpenWrite())
                {

                    byte[] bytes = encoding.GetBytes(stringToSave);

                    fileStream.Write(bytes, 0, bytes.Length);
                }

            }
        }


        /// <summary>
        /// Returns a full path for a folder which can be used to save user data. 
        /// </summary>
        /// <example>
        /// System.IO.File.SaveText("File Contents", FlatRedBall.UserApplicationDataForThisApplication + "File.txt");
        /// </example>
        /// <summary>
        /// When set, <see cref="UserApplicationDataForThisApplication"/> returns this folder instead of the
        /// per-user application data folder, so an unattended run keeps its settings apart from the user's.
        /// </summary>
        public static string? UserApplicationDataFolderOverride { get; set; }

        public static string UserApplicationDataForThisApplication
        {
            get
            {
                if (!string.IsNullOrEmpty(UserApplicationDataFolderOverride))
                {
                    return UserApplicationDataFolderOverride.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                }

                string applicationDataName = Assembly.GetEntryAssembly()!.FullName!;

                applicationDataName = applicationDataName.Substring(0, applicationDataName.IndexOf(','));

                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), applicationDataName) + Path.DirectorySeparatorChar;
            }
        }

#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static void XmlSerialize(Type type, object objectToSerialize, string fileName)
        {
            XmlSerialize(objectToSerialize, fileName, GetXmlSerializer(type));
        }

#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static void XmlSerialize(object objectToSerialize, string fileName, XmlSerializer serializer)
        {
            XmlSerializeAndGetBytes(objectToSerialize, fileName, serializer);
        }

        /// <summary>
        /// Writes <paramref name="objectToSerialize"/> to <paramref name="fileName"/> as
        /// <see cref="XmlSerialize(object, string, XmlSerializer)"/> does and returns the bytes written,
        /// so a caller can use them without opening the file again.
        /// </summary>
#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static byte[] XmlSerializeAndGetBytes(object objectToSerialize, string fileName, XmlSerializer serializer)
        {
            byte[] bytes;
            using (var memoryStream = new MemoryStream())
            {
                XmlWriterSettings settings = new XmlWriterSettings();
                settings.Indent = true;
                settings.Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false); // No BOM for web compatibility
                using (var writer = XmlWriter.Create(memoryStream, settings))
                {
                    // for info on this, see
                    // http://stackoverflow.com/questions/1127431/xmlserializer-giving-filenotfoundexception-at-constructor

                    serializer.Serialize(writer, objectToSerialize, xmlNamespaces);
                }
                bytes = memoryStream.ToArray();
            }

            // Make sure that the directory for the file exists
            string directory = FileManager.GetDirectory(fileName);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            WriteBytesIfChanged(fileName, bytes);

            return bytes;
        }

        /// <summary>
        /// Writes <paramref name="bytes"/> to <paramref name="fileName"/> unless the file already holds
        /// exactly those bytes, so saving an unchanged object leaves the file (and its timestamp) alone and
        /// raises no file-watcher event. Returns whether the file was written. The directory must exist.
        /// A file with other content that is read-only is left alone with an <see cref="UnauthorizedAccessException"/>,
        /// and a write that fails keeps the old file.
        /// </summary>
        public static bool WriteBytesIfChanged(string fileName, byte[] bytes)
        {
            if (System.IO.File.Exists(fileName)
                && new FileInfo(fileName).Length == bytes.Length
                && AreEqual(System.IO.File.ReadAllBytes(fileName), bytes))
            {
                return false;
            }

            ReplaceFile(fileName, stream => stream.Write(bytes, 0, bytes.Length));

            return true;
        }

        // Writes a file beside the target and moves it over, so a failed write keeps the old file and a watcher never
        // sees a half-written one. The ".tmp." in its name is how the tool's file watch recognizes such a file.
        internal static void ReplaceFile(string fileName, Action<Stream> write)
        {
            bool isReplacing = System.IO.File.Exists(fileName);
            // Only Windows refuses this by itself: elsewhere a writable folder is enough to replace the file.
            if (isReplacing && new FileInfo(fileName).IsReadOnly)
            {
                throw new UnauthorizedAccessException($"Access to the path '{fileName}' is denied.");
            }

            string temporaryFile = Path.Combine(Path.GetDirectoryName(fileName) ?? "", ".gum.tmp." + Guid.NewGuid().ToString("N"));
            try
            {
                using (FileStream stream = System.IO.File.Open(temporaryFile, FileMode.CreateNew))
                {
                    write(stream);
                }
#if NET5_0_OR_GREATER
                System.IO.File.Move(temporaryFile, fileName, overwrite: true);
#else
                if (isReplacing)
                {
                    System.IO.File.Replace(temporaryFile, fileName, destinationBackupFileName: null);
                }
                else
                {
                    System.IO.File.Move(temporaryFile, fileName);
                }
#endif
            }
            catch
            {
                try
                {
                    System.IO.File.Delete(temporaryFile);
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    // The write's own failure is the one to report.
                }
                throw;
            }
        }

        // A loop rather than Span.SequenceEqual, which netstandard2.0 lacks without System.Memory.
        private static bool AreEqual(byte[] first, byte[] second)
        {
            if (first.Length != second.Length)
            {
                return false;
            }
            for (int i = 0; i < first.Length; i++)
            {
                if (first[i] != second[i])
                {
                    return false;
                }
            }
            return true;
        }

#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static void XmlSerialize<T>(T objectToSerialize, string fileName)
        {
            XmlSerialize(typeof(T), objectToSerialize!, fileName);
        }

#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static T XmlDeserialize<T>(string fileName, XmlSerializer serializer)
        {
            // Don't strip a leading "./" here: on mobile that's the only signal that fileName is
            // already resolved. GetStreamForFile does its own IsRelative check, so stripping it
            // first makes an already-resolved path look relative again and re-prepends
            // RelativeDirectory, doubling it (#4548). GetStreamForFile hands the "./"-marked path
            // to CustomGetStreamFromFile unchanged; the host-installed hook is what strips it,
            // immediately before the real OS call.

            using (Stream stream = GetStreamForFile(fileName))
            {
                try
                {
                    return XmlDeserializeFromStream<T>(stream, serializer);
                }
                catch (Exception e)
                {
                    throw new IOException("Could not deserialize the XML file"
                        + Environment.NewLine + fileName, e);
                }
            }
        }

#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static T XmlDeserializeFromStream<T>(Stream stream, XmlSerializer serializer)
        {
            // XmlSerializer returns null only for an xsi:nil root.
            return (T)serializer.Deserialize(stream)!;
        }


#if NET5_0_OR_GREATER
        [RequiresUnreferencedCode(XmlSerializerTrimMessage)]
#endif
#if NET7_0_OR_GREATER
        [RequiresDynamicCode(XmlSerializerAotMessage)]
#endif
        public static T XmlDeserializeEmbeddedResource<T>(Assembly assembly, string location)
        {
            T objectToReturn;
            Type type = typeof(T);

            using (Stream resourceStream = assembly.GetManifestResourceStream(location)!)
            {
                XmlSerializer serializer = GetXmlSerializer(type);
                objectToReturn = (T)serializer.Deserialize(resourceStream)!;
                resourceStream.Close();

            }

            return objectToReturn;
        }

        /// <summary>
        /// The folder of the project last loaded, which <see cref="IsRefusedPath(string?)"/> trusts as
        /// well as <see cref="RelativeDirectory"/>. <c>GumProjectSave.Load</c> sets it when a load starts
        /// and it stays until the next load replaces it, so a project on a network share reads its own
        /// files during the load and after it, before and after <see cref="RelativeDirectory"/> points at it.
        /// </summary>
        public static string? ProjectRootDirectory { get; set; }

        /// <summary>
        /// Whether Gum refuses to open <paramref name="path"/>: refused against both
        /// <see cref="ProjectRootDirectory"/> and <see cref="RelativeDirectory"/>. See
        /// <see cref="IsRefusedPath(string?, string?)"/>.
        /// </summary>
        public static bool IsRefusedPath(string? path) =>
            IsRefusedPath(path, RelativeDirectory)
            && (string.IsNullOrEmpty(ProjectRootDirectory) || IsRefusedPath(path, ProjectRootDirectory));

        /// <summary>
        /// Whether Gum refuses to open <paramref name="path"/>. A project file can name any path for a
        /// file it references, and opening a network path can send the user's credentials to that server,
        /// so Gum treats a refused path as a missing file (#8909). Refused: a device path (<c>\\.\</c>,
        /// <c>\\?\</c>, <c>\??\</c>), a path with characters that are invalid in a Windows path, and a
        /// network (UNC) path on a different server or share than <paramref name="rootDirectory"/>, the
        /// project root the path resolves against. Relative paths, including <c>..</c>, and local
        /// absolute paths on any drive are allowed. The check is on the strings alone and gives the same
        /// answer on every OS.
        /// </summary>
        public static bool IsRefusedPath(string? path, string? rootDirectory)
        {
            if (string.IsNullOrEmpty(path) || IsUrl(path!))
            {
                return false;
            }

            foreach (char c in path!)
            {
                if (c < 32 || c == '"' || c == '<' || c == '>' || c == '|')
                {
                    return true;
                }
            }

            UncKind kind = GetUncKind(path, out string? server, out string? share);
            if (kind == UncKind.None)
            {
                return false;
            }
            if (kind == UncKind.Device)
            {
                return true;
            }

            string? trustedServer = null;
            string? trustedShare = null;
            if (string.IsNullOrEmpty(rootDirectory)
                || GetUncKind(rootDirectory!, out trustedServer, out trustedShare) != UncKind.Share)
            {
                return true;
            }
            return !string.Equals(server, trustedServer, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(share, trustedShare, StringComparison.OrdinalIgnoreCase);
        }

        private enum UncKind { None, Device, Share }

        private static UncKind GetUncKind(string path, out string? server, out string? share)
        {
            server = null;
            share = null;
            bool IsSeparator(char c) => c == '\\' || c == '/';

            if (path.Length >= 4 && IsSeparator(path[0]) && path[1] == '?' && path[2] == '?' && IsSeparator(path[3]))
            {
                return UncKind.Device;
            }
            if (path.Length < 2 || !IsSeparator(path[0]) || !IsSeparator(path[1]))
            {
                return UncKind.None;
            }

            string[] parts = path.Substring(2).Split(new[] { '\\', '/' });
            if (parts[0] == "." || parts[0] == "?" || parts.Length < 2 || parts[0].Length == 0 || parts[1].Length == 0)
            {
                // \\.\ and \\?\ are device paths; a UNC path without a server and share is malformed.
                return UncKind.Device;
            }
            server = parts[0];
            share = parts[1];
            return UncKind.Share;
        }

        public static bool IsUrl(string fileName)
        {
            return fileName.StartsWith("http:", StringComparison.Ordinal) ||
                fileName.StartsWith("https:", StringComparison.Ordinal);
        }
    }
}

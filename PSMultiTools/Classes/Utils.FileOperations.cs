using System;
using System.IO;

namespace PSMultiTools.Classes;

public partial class Utils
{
    public static bool RenameFolder(string inputFolderPath, string newFolderName)
    {
        ValidateFileName(newFolderName);
        string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(inputFolderPath));
        string parent = Path.GetDirectoryName(source)
            ?? throw new ArgumentException("A filesystem root cannot be renamed.", nameof(inputFolderPath));
        string destination = Path.Combine(parent, newFolderName);

        if (string.Equals(source, destination, StringComparison.Ordinal))
            return Directory.Exists(source);

        Directory.Move(source, destination);
        return Directory.Exists(destination);
    }

    public static void ValidateFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.Contains('/') || name.Contains('\\'))
            throw new ArgumentException("Enter a file or folder name without path separators or invalid characters.", nameof(name));
    }
}

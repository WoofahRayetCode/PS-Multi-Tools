using System;
using System.IO;

namespace PSMultiTools.Classes;

public static class StartupFile
{
    public static string? GetSupportedPath(string[]? args)
    {
        if (args is not { Length: 1 } || string.IsNullOrWhiteSpace(args[0]))
            return null;

        string path = args[0].Trim('"');
        if (path.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(path, UriKind.Absolute, out var uri) || !uri.IsFile)
                return null;
            path = uri.LocalPath;
        }

        try
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            string name = Path.GetFileName(path);
            return extension switch
            {
                ".pkg" or ".elf" or ".bin" => path,
                ".json" when name.Equals("param.json", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("manifest.json", StringComparison.OrdinalIgnoreCase) => path,
                _ => null
            };
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}

using IniParser;
using System;
using System.IO;

namespace PSMultiTools.Classes;

public partial class Utils
{
    public static Uri GetCatalogDownloadUri(string relativePath)
    {
        string configPath = Path.Combine(Environment.CurrentDirectory, "psmt-config.ini");
        string? baseUrl = File.Exists(configPath)
            ? new FileIniDataParser().ReadFile(configPath)["Downloads"]["BaseUrl"]
            : null;
        return DownloadCatalog.Resolve(baseUrl, relativePath);
    }
}

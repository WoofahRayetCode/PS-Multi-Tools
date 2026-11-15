using System;

namespace PSMultiTools.Classes;

public partial class Utils
{
    public static bool IsNewerVersion(string installedVersion, string availableVersion)
    {
        // Assembly informational versions can include a +commit suffix.
        return TryParseReleaseVersion(installedVersion, out var installed) &&
            TryParseReleaseVersion(availableVersion, out var available) && available > installed;
    }

    private static bool TryParseReleaseVersion(string value, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (!Version.TryParse(value.Trim().Split('+')[0], out var parsed))
            return false;

        version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), Math.Max(0, parsed.Revision));
        return true;
    }
}

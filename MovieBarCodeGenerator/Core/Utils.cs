using System.Globalization;

namespace MovieBarCodeGenerator.Core;

public static class Utils
{
    /// <summary>Version and the date of the program file, to tell two copies apart.</summary>
    public static string VersionName
    {
        get
        {
            var assembly = typeof(Utils).Assembly;
            var version = assembly.GetName().Version.ToString(3);
            return File.Exists(assembly.Location)
                ? $"{version} ({File.GetLastWriteTime(assembly.Location).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)})"
                : version;
        }
    }

    /// <summary>
    /// Always return a floating point notation formatted number, with a leading zero, and up to 15 decimals of precision.
    /// The invariant culture is used ('.' as a decimal separator, no thousands separator...)
    /// </summary>
    /// <param name="number"></param>
    /// <returns></returns>
    public static string ToInvariantString(this double number) => number.ToString("0.###############", CultureInfo.InvariantCulture);
}

using System.Reflection;

namespace UpdateExpress;

internal static class ProductVersion
{
    internal static string Display =>
        typeof(ProductVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+')[0]
        ?? typeof(ProductVersion).Assembly.GetName().Version?.ToString()
        ?? "Unknown";

    /// <summary>Main window caption. Product name stays as-is; the running version is appended.</summary>
    internal static string WindowTitle => "Windows Update Express v" + Display;
}

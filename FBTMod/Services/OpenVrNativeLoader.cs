using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace FBTMod.Services;

internal static class OpenVrNativeLoader
{
    private const string LibraryName = "openvr_api";

    private static bool _registered;
    private static IntPtr _handle;

    public static void Register()
    {
        if (_registered)
            return;

        _registered = true;
        NativeLibrary.SetDllImportResolver(typeof(OpenVrNativeLoader).Assembly, Resolve);
    }

    private static IntPtr Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, LibraryName, StringComparison.OrdinalIgnoreCase))
            return IntPtr.Zero;

        if (_handle != IntPtr.Zero)
            return _handle;

        if (NativeLibrary.TryLoad(libraryName, assembly, searchPath, out _handle))
            return _handle;

        foreach (var runtime in SteamVrRuntimes())
        {
            var path = Path.Combine(runtime, "bin", "win64", LibraryName + ".dll");

            if (File.Exists(path) && NativeLibrary.TryLoad(path, out _handle))
            {
                Logger.Info($"[FBT] Loaded {LibraryName} from SteamVR: {path}");
                return _handle;
            }
        }

        Logger.Error($"[FBT] Could not find {LibraryName}.dll. Install SteamVR, or put a 64-bit {LibraryName}.dll in the RUMBLE folder.");
        return IntPtr.Zero;
    }

    private static IEnumerable<string> SteamVrRuntimes()
    {
        var vrPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "openvr", "openvrpaths.vrpath");

        var runtimes = new List<string>();

        try
        {
            if (File.Exists(vrPath))
            {
                using var json = JsonDocument.Parse(File.ReadAllText(vrPath));

                if (json.RootElement.TryGetProperty("runtime", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var entry in list.EnumerateArray())
                    {
                        if (entry.GetString() is { Length: > 0 } runtime)
                            runtimes.Add(runtime);
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Logger.Warning($"[FBT] Could not read {vrPath}: {e.Message}");
        }

        runtimes.Add(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam", "steamapps", "common", "SteamVR"));

        return runtimes;
    }
}

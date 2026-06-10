using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace NvidiaPowerSlider;

/// <summary>
/// Minimal P/Invoke bindings for the NVIDIA Management Library (NVML),
/// which ships with the NVIDIA driver (nvml.dll in System32).
/// </summary>
internal static class Nvml
{
    private const string NvmlDll = "nvml.dll";

    public const int Success = 0;
    public const int ErrorNoPermission = 4;

    static Nvml()
    {
        NativeLibrary.SetDllImportResolver(typeof(Nvml).Assembly, Resolve);
    }

    private static IntPtr Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (libraryName != NvmlDll)
            return IntPtr.Zero;

        if (NativeLibrary.TryLoad(NvmlDll, out var handle))
            return handle;

        // Older drivers installed nvml.dll under Program Files instead of System32.
        var legacyPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "NVIDIA Corporation", "NVSMI", NvmlDll);
        if (File.Exists(legacyPath) && NativeLibrary.TryLoad(legacyPath, out handle))
            return handle;

        return IntPtr.Zero;
    }

    [DllImport(NvmlDll, EntryPoint = "nvmlInit_v2")]
    public static extern int Init();

    [DllImport(NvmlDll, EntryPoint = "nvmlShutdown")]
    public static extern int Shutdown();

    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetCount_v2")]
    public static extern int DeviceGetCount(out uint deviceCount);

    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
    public static extern int DeviceGetHandleByIndex(uint index, out IntPtr device);

    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetName", CharSet = CharSet.Ansi)]
    public static extern int DeviceGetName(IntPtr device, StringBuilder name, uint length);

    /// <summary>Limits are reported in milliwatts.</summary>
    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetPowerManagementLimitConstraints")]
    public static extern int DeviceGetPowerManagementLimitConstraints(IntPtr device, out uint minLimit, out uint maxLimit);

    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetPowerManagementDefaultLimit")]
    public static extern int DeviceGetPowerManagementDefaultLimit(IntPtr device, out uint defaultLimit);

    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetPowerManagementLimit")]
    public static extern int DeviceGetPowerManagementLimit(IntPtr device, out uint limit);

    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceSetPowerManagementLimit")]
    public static extern int DeviceSetPowerManagementLimit(IntPtr device, uint limit);

    [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetPowerUsage")]
    public static extern int DeviceGetPowerUsage(IntPtr device, out uint powerUsage);

    [DllImport(NvmlDll, EntryPoint = "nvmlErrorString")]
    private static extern IntPtr ErrorStringNative(int result);

    public static string ErrorString(int result)
    {
        var ptr = ErrorStringNative(result);
        return Marshal.PtrToStringAnsi(ptr) ?? $"NVML error {result}";
    }
}

/// <summary>
/// High-level wrapper around NVML for a single GPU. All power values are in watts.
/// </summary>
internal sealed class GpuController : IDisposable
{
    private IntPtr _device;
    private bool _initialized;

    public string Name { get; private set; } = "Unknown GPU";
    public int MinLimitWatts { get; private set; }
    public int MaxLimitWatts { get; private set; }
    public int DefaultLimitWatts { get; private set; }

    /// <summary>
    /// Initializes NVML and binds to the first GPU. Throws GpuException on failure.
    /// </summary>
    public void Initialize(uint deviceIndex = 0)
    {
        int result;
        try
        {
            result = Nvml.Init();
        }
        catch (DllNotFoundException)
        {
            throw new GpuException(
                "nvml.dll was not found. Make sure the NVIDIA driver is installed.");
        }

        Check(result, "initialize NVML");
        _initialized = true;

        Check(Nvml.DeviceGetCount(out var count), "count GPUs");
        if (count == 0)
            throw new GpuException("No NVIDIA GPU was found.");
        if (deviceIndex >= count)
            deviceIndex = 0;

        Check(Nvml.DeviceGetHandleByIndex(deviceIndex, out _device), "open the GPU");

        var nameBuilder = new StringBuilder(96);
        if (Nvml.DeviceGetName(_device, nameBuilder, (uint)nameBuilder.Capacity) == Nvml.Success)
            Name = nameBuilder.ToString();

        Check(Nvml.DeviceGetPowerManagementLimitConstraints(_device, out var min, out var max),
            "read the power limit range");
        MinLimitWatts = (int)(min / 1000);
        MaxLimitWatts = (int)(max / 1000);

        Check(Nvml.DeviceGetPowerManagementDefaultLimit(_device, out var def),
            "read the default power limit");
        DefaultLimitWatts = (int)(def / 1000);
    }

    public int GetCurrentLimitWatts()
    {
        Check(Nvml.DeviceGetPowerManagementLimit(_device, out var limit), "read the power limit");
        return (int)(limit / 1000);
    }

    public void SetLimitWatts(int watts)
    {
        watts = Math.Clamp(watts, MinLimitWatts, MaxLimitWatts);
        var result = Nvml.DeviceSetPowerManagementLimit(_device, (uint)(watts * 1000));
        if (result == Nvml.ErrorNoPermission)
            throw new GpuException("Permission denied. Run the app as administrator.");
        Check(result, "set the power limit");
    }

    /// <summary>Returns the current power draw in watts, or null if unavailable.</summary>
    public int? GetPowerUsageWatts()
    {
        if (Nvml.DeviceGetPowerUsage(_device, out var milliwatts) != Nvml.Success)
            return null;
        return (int)(milliwatts / 1000);
    }

    private static void Check(int result, string action)
    {
        if (result != Nvml.Success)
            throw new GpuException($"Failed to {action}: {Nvml.ErrorString(result)}");
    }

    public void Dispose()
    {
        if (_initialized)
        {
            Nvml.Shutdown();
            _initialized = false;
        }
    }
}

internal sealed class GpuException : Exception
{
    public GpuException(string message) : base(message) { }
}

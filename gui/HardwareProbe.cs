using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace JupiterVI
{
    public sealed record GpuAdapterInfo(string Name, uint VendorId, ulong Luid, bool IsDedicated, bool IsSoftware, ulong DedicatedVramBytes, ulong SharedSystemBytes)
    {
        public string DisplayName => $"{Name} · {(IsSoftware ? "Software" : IsDedicated ? "Dedicated" : "Integrated / shared")} · {DedicatedVramBytes / (1024d * 1024 * 1024):F1} GB VRAM · LUID {Luid:X16}";
    }

    public sealed class HardwareInfo
    {
        public string CpuName { get; init; } = "Unknown CPU";
        public string CpuVendor { get; init; } = "Unknown";
        public int LogicalCores { get; init; }
        public bool IsIntelCpu { get; init; }
        public string CpuArchitecture { get; init; } = "Unknown";

        public string GpuName { get; init; } = "Unknown GPU";
        public uint GpuVendorId { get; init; }
        public ulong GpuAdapterLuid { get; init; }
        public bool HasDedicatedGpu { get; init; }
        public ulong DriverVersion { get; init; }
        public string DriverVersionDisplay => DriverVersion == 0
            ? "unavailable"
            : $"{(DriverVersion >> 48) & 0xffff}.{(DriverVersion >> 32) & 0xffff}.{(DriverVersion >> 16) & 0xffff}.{DriverVersion & 0xffff}";
        public ulong DedicatedVramBytes { get; init; }
        public ulong SharedSystemBytes { get; init; }
        public bool D3D12Available { get; init; }
        public uint HighestShaderModel { get; init; }
        public bool SupportsSm66 => HighestShaderModel >= 0x66;
        public uint WaveLaneMin { get; init; }
        public uint WaveLaneMax { get; init; }
        public uint MeshShaderTier { get; init; }
        public string D3D12Error { get; init; } = "";

        public ulong TotalRamBytes { get; init; }
        public ulong AvailableRamBytes { get; init; }

        public string OsDisplay { get; init; } = "Windows";
    }

    internal static class HardwareProbe
    {
        private static readonly Guid IID_IDXGIFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");
        private static readonly Guid IID_IDXGIFactory6 = new("c1b6694f-ff09-44a9-b03c-77900a0a1d17");
        private static readonly Guid IID_IDXGIAdapter1 = new("29038f61-3839-4626-91fd-086879011a05");
        private static readonly Guid IID_ID3D12Device = new("189819f1-1db6-4b57-be54-1821339b85f7");
        private static readonly Guid IID_IDXGIDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");

        private const uint D3D_FEATURE_LEVEL_12_0 = 0xc000;
        private const uint D3D12_FEATURE_SHADER_MODEL = 7;
        private const uint D3D12_FEATURE_D3D12_OPTIONS1 = 8;
        private const uint D3D12_FEATURE_D3D12_OPTIONS7 = 32;
        private const uint D3D12_FEATURE_ARCHITECTURE1 = 16;
        private const uint D3D_SHADER_MODEL_6_6 = 0x66;
        private const uint DXGI_ADAPTER_FLAG_SOFTWARE = 2;

        public static IReadOnlyList<GpuAdapterInfo> EnumerateAdapters()
        {
            var result = new System.Collections.Generic.List<GpuAdapterInfo>();
            IntPtr factory = IntPtr.Zero;
            try
            {
                Guid iid = IID_IDXGIFactory1;
                if (CreateDXGIFactory1(ref iid, out factory) < 0 || factory == IntPtr.Zero) return result;
                for (uint i = 0; ; i++)
                {
                    int hr = EnumHighPerformanceAdapter(factory, i, out IntPtr adapter);
                    if (hr < 0 || adapter == IntPtr.Zero) break;
                    try
                    {
                        var getDesc = GetVtblDelegate<GetDesc1Delegate>(adapter, 10);
                        if (getDesc(adapter, out DXGI_ADAPTER_DESC1 desc) < 0) continue;
                        bool software = (desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) != 0 || (desc.VendorId == 0x1414 && desc.DeviceId == 0x8c);
                        bool dedicated = !software && IsNonUmaAdapter(adapter);
                        result.Add(new GpuAdapterInfo(
                            ExtractFixedString(desc.Description), desc.VendorId, unchecked((ulong)desc.AdapterLuid), dedicated, software,
                            desc.DedicatedVideoMemory.ToUInt64(), desc.SharedSystemMemory.ToUInt64()));
                    }
                    finally { ReleaseCom(adapter); }
                }
            }
            catch { }
            finally { if (factory != IntPtr.Zero) ReleaseCom(factory); }
            return result;
        }

        public static HardwareInfo Collect(ulong? selectedAdapterLuid = null)
        {
            var (cpuName, cpuVendor) = ReadCpuFromRegistry();
            var (totalRam, availRam) = ReadMemoryStatus();
            string osDisplay = ReadOsFromRegistry();

            string gpuName = "Unknown GPU";
            uint gpuVendorId = 0;
            ulong driverVersion = 0;
            ulong gpuAdapterLuid = 0;
            bool hasDedicatedGpu = false;
            ulong dedicatedVram = 0;
            ulong sharedMem = 0;
            bool d3d12Ok = false;
            uint highestSm = 0;
            uint waveMin = 0;
            uint waveMax = 0;
            uint meshTier = 0;
            string d3d12Err = "";

            ProbeDxgiAndD3D12(
                ref gpuName,
                ref gpuVendorId,
                ref gpuAdapterLuid,
                ref hasDedicatedGpu,
                ref driverVersion,
                ref dedicatedVram,
                ref sharedMem,
                ref d3d12Ok,
                ref highestSm,
                ref waveMin,
                ref waveMax,
                ref meshTier,
                ref d3d12Err,
                selectedAdapterLuid);

            bool isIntelCpu = cpuVendor.Contains("Intel", StringComparison.OrdinalIgnoreCase) ||
                              cpuName.Contains("Intel", StringComparison.OrdinalIgnoreCase);

            return new HardwareInfo
            {
                CpuName = cpuName,
                CpuVendor = cpuVendor,
                LogicalCores = Environment.ProcessorCount,
                IsIntelCpu = isIntelCpu,
                CpuArchitecture = RuntimeInformation.OSArchitecture.ToString(),
                GpuName = gpuName,
                GpuVendorId = gpuVendorId,
                GpuAdapterLuid = gpuAdapterLuid,
                HasDedicatedGpu = hasDedicatedGpu,
                DriverVersion = driverVersion,
                DedicatedVramBytes = dedicatedVram,
                SharedSystemBytes = sharedMem,
                D3D12Available = d3d12Ok,
                HighestShaderModel = highestSm,
                WaveLaneMin = waveMin,
                WaveLaneMax = waveMax,
                MeshShaderTier = meshTier,
                D3D12Error = d3d12Err,
                TotalRamBytes = totalRam,
                AvailableRamBytes = availRam,
                OsDisplay = osDisplay
            };
        }

        private static (string Name, string Vendor) ReadCpuFromRegistry()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                string name = key?.GetValue("ProcessorNameString")?.ToString()?.Trim() ?? "";
                string vendor = key?.GetValue("VendorIdentifier")?.ToString()?.Trim() ?? "";
                if (!string.IsNullOrEmpty(name))
                    return (name, vendor);
            }
            catch { }

            return (Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "Unknown CPU", "");
        }

        private static string ReadOsFromRegistry()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                string? buildStr = key?.GetValue("CurrentBuildNumber")?.ToString()
                                ?? key?.GetValue("CurrentBuild")?.ToString();
                string? displayVer = key?.GetValue("DisplayVersion")?.ToString();
                string arch = Environment.Is64BitOperatingSystem ? "x64" : "x86";
                if (int.TryParse(buildStr, out int build))
                {
                    string winName = build >= 22000 ? "Windows 11" : "Windows 10";
                    string ver = string.IsNullOrEmpty(displayVer) ? "" : $" {displayVer}";
                    return $"{winName}{ver} (Build {build}, {arch})";
                }
            }
            catch { }

            return $"{Environment.OSVersion.VersionString} ({(Environment.Is64BitOperatingSystem ? "x64" : "x86")})";
        }

        private static (ulong Total, ulong Available) ReadMemoryStatus()
        {
            try
            {
                var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
                if (GlobalMemoryStatusEx(ref status))
                    return (status.ullTotalPhys, status.ullAvailPhys);
            }
            catch { }
            return (0, 0);
        }

        private static void ProbeDxgiAndD3D12(
            ref string gpuName,
            ref uint gpuVendorId,
            ref ulong gpuAdapterLuid,
            ref bool hasDedicatedGpu,
            ref ulong driverVersion,
            ref ulong dedicatedVram,
            ref ulong sharedMem,
            ref bool d3d12Ok,
            ref uint highestSm,
            ref uint waveMin,
            ref uint waveMax,
            ref uint meshTier,
            ref string d3d12Err,
            ulong? selectedAdapterLuid)
        {
            IntPtr factory = IntPtr.Zero;
            IntPtr chosenAdapter = IntPtr.Zero;

            try
            {
                Guid factoryIid = IID_IDXGIFactory1;
                int hr = CreateDXGIFactory1(ref factoryIid, out factory);
                if (hr >= 0 && factory != IntPtr.Zero)
                {
                    for (uint i = 0; ; i++)
                    {
                        int enumHr = EnumHighPerformanceAdapter(factory, i, out IntPtr adapter);
                        if (enumHr < 0 || adapter == IntPtr.Zero)
                            break;

                        try
                        {
                            var getDesc1 = GetVtblDelegate<GetDesc1Delegate>(adapter, 10);
                            if (getDesc1(adapter, out DXGI_ADAPTER_DESC1 desc) >= 0)
                            {
                                bool isSoftware = (desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) != 0 ||
                                                  (desc.VendorId == 0x1414 && desc.DeviceId == 0x8c);
                                ulong candidateLuid = unchecked((ulong)desc.AdapterLuid);
                                bool selected = selectedAdapterLuid.HasValue && selectedAdapterLuid.Value == candidateLuid;
                                // Honor an explicit selection even when it is a software adapter. The UI
                                // exposes those adapters for diagnosis, and the probe must report the
                                // exact selected LUID; HardwareCompatibility still refuses to run on it.
                                if (selected || (!isSoftware && !selectedAdapterLuid.HasValue && IsNonUmaAdapter(adapter)))
                                {
                                    gpuName = ExtractFixedString(desc.Description);
                                    gpuVendorId = desc.VendorId;
                                    gpuAdapterLuid = unchecked((ulong)desc.AdapterLuid);
                                    hasDedicatedGpu = IsNonUmaAdapter(adapter);
                                    try
                                    {
                                        var checkInterfaceSupport = GetVtblDelegate<CheckInterfaceSupportDelegate>(adapter, 9);
                                        Guid driverInterface = IID_IDXGIDevice;
                                        if (checkInterfaceSupport(adapter, ref driverInterface, out long version) >= 0)
                                            driverVersion = unchecked((ulong)version);
                                    }
                                    catch { /* Driver version is optional; preserve other capability data. */ }
                                    dedicatedVram = desc.DedicatedVideoMemory.ToUInt64();
                                    sharedMem = desc.SharedSystemMemory.ToUInt64();
                                    chosenAdapter = adapter;
                                    adapter = IntPtr.Zero; // keep alive until D3D12 probe completes
                                    if (selected || !selectedAdapterLuid.HasValue) break;
                                }
                            }
                        }
                        finally
                        {
                            if (adapter != IntPtr.Zero)
                                ReleaseCom(adapter);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                d3d12Err = $"DXGI probe failed: {ex.Message}";
            }

            // If DXGI exposed hardware but no non-UMA adapter passed the
            // architecture query, report a D3D12 device only for diagnostics.
            // The emulator core independently refuses UMA/unknown adapters.
            if (chosenAdapter == IntPtr.Zero && selectedAdapterLuid.HasValue)
            {
                d3d12Err = $"Selected GPU LUID {selectedAdapterLuid.Value:X16} is unavailable; no other GPU was selected.";
            }

            if (chosenAdapter == IntPtr.Zero && !selectedAdapterLuid.HasValue && factory != IntPtr.Zero)
            {
                try
                {
                    for (uint i = 0; ; i++)
                    {
                        int enumHr = EnumHighPerformanceAdapter(factory, i, out IntPtr adapter);
                        if (enumHr < 0 || adapter == IntPtr.Zero) break;
                        try
                        {
                            var getDesc1 = GetVtblDelegate<GetDesc1Delegate>(adapter, 10);
                            if (getDesc1(adapter, out DXGI_ADAPTER_DESC1 desc) >= 0 &&
                                (desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) == 0)
                            {
                                gpuName = ExtractFixedString(desc.Description);
                                gpuVendorId = desc.VendorId;
                                dedicatedVram = desc.DedicatedVideoMemory.ToUInt64();
                                sharedMem = desc.SharedSystemMemory.ToUInt64();
                                chosenAdapter = adapter;
                                adapter = IntPtr.Zero;
                                break;
                            }
                        }
                        finally { if (adapter != IntPtr.Zero) ReleaseCom(adapter); }
                    }
                }
                catch (Exception ex) { d3d12Err = $"DXGI fallback probe failed: {ex.Message}"; }
            }

            try
            {
                if (chosenAdapter == IntPtr.Zero) return;
                Guid devIid = IID_ID3D12Device;
                int hr = D3D12CreateDevice(chosenAdapter, D3D_FEATURE_LEVEL_12_0, ref devIid, out IntPtr device);
                if (hr >= 0 && device != IntPtr.Zero)
                {
                    try
                    {
                        d3d12Ok = true;
                        var checkSupport = GetVtblDelegate<CheckFeatureSupportDelegate>(device, 13);

                        // Shader Model 6.6 check
                        IntPtr smBuf = Marshal.AllocHGlobal(4);
                        try
                        {
                            Marshal.WriteInt32(smBuf, (int)D3D_SHADER_MODEL_6_6);
                            if (checkSupport(device, D3D12_FEATURE_SHADER_MODEL, smBuf, 4) >= 0)
                                highestSm = (uint)Marshal.ReadInt32(smBuf);
                        }
                        finally { Marshal.FreeHGlobal(smBuf); }

                        // Options1 (Wave lane counts)
                        IntPtr o1Buf = Marshal.AllocHGlobal(24);
                        try
                        {
                            for (int b = 0; b < 24; b++) Marshal.WriteByte(o1Buf, b, 0);
                            if (checkSupport(device, D3D12_FEATURE_D3D12_OPTIONS1, o1Buf, 24) >= 0)
                            {
                                waveMin = (uint)Marshal.ReadInt32(o1Buf, 4);
                                waveMax = (uint)Marshal.ReadInt32(o1Buf, 8);
                            }
                        }
                        finally { Marshal.FreeHGlobal(o1Buf); }

                        // Options7 (Mesh shader tier)
                        IntPtr o7Buf = Marshal.AllocHGlobal(8);
                        try
                        {
                            for (int b = 0; b < 8; b++) Marshal.WriteByte(o7Buf, b, 0);
                            if (checkSupport(device, D3D12_FEATURE_D3D12_OPTIONS7, o7Buf, 8) >= 0)
                                meshTier = (uint)Marshal.ReadInt32(o7Buf, 0);
                        }
                        finally { Marshal.FreeHGlobal(o7Buf); }
                    }
                    finally
                    {
                        ReleaseCom(device);
                    }
                }
                else
                {
                    d3d12Err = $"D3D12CreateDevice failed (0x{hr:X8})";
                }
            }
            catch (Exception ex)
            {
                d3d12Err = $"D3D12 probe failed: {ex.Message}";
            }
            finally
            {
                if (chosenAdapter != IntPtr.Zero)
                    ReleaseCom(chosenAdapter);
                if (factory != IntPtr.Zero)
                    ReleaseCom(factory);
            }
        }

        private static bool IsNonUmaAdapter(IntPtr adapter)
        {
            Guid devIid = IID_ID3D12Device;
            int hr = D3D12CreateDevice(adapter, D3D_FEATURE_LEVEL_12_0, ref devIid, out IntPtr device);
            if (hr < 0 || device == IntPtr.Zero) return false;
            try
            {
                var checkSupport = GetVtblDelegate<CheckFeatureSupportDelegate>(device, 13);
                IntPtr architecture = Marshal.AllocHGlobal(20);
                try
                {
                    for (int i = 0; i < 20; i++) Marshal.WriteByte(architecture, i, 0);
                    return checkSupport(device, D3D12_FEATURE_ARCHITECTURE1, architecture, 20) >= 0 &&
                           Marshal.ReadInt32(architecture, 8) == 0;
                }
                finally { Marshal.FreeHGlobal(architecture); }
            }
            catch { return false; }
            finally { ReleaseCom(device); }
        }

        private static int EnumHighPerformanceAdapter(IntPtr factory, uint index, out IntPtr adapter)
        {
            adapter = IntPtr.Zero;
            Guid factory6Iid = IID_IDXGIFactory6;
            if (Marshal.QueryInterface(factory, ref factory6Iid, out IntPtr factory6) >= 0 && factory6 != IntPtr.Zero)
            {
                try
                {
                    // IDXGIFactory6::EnumAdapterByGpuPreference (vtable slot 29),
                    // DXGI_GPU_PREFERENCE_HIGH_PERFORMANCE = 2.
                    var enumerate = GetVtblDelegate<EnumAdapterByGpuPreferenceDelegate>(factory6, 29);
                    Guid adapterIid = IID_IDXGIAdapter1;
                    int result = enumerate(factory6, index, 2, ref adapterIid, out adapter);
                    if (result >= 0 || index != 0) return result;
                    if (adapter != IntPtr.Zero)
                    {
                        ReleaseCom(adapter);
                        adapter = IntPtr.Zero;
                    }
                }
                finally { ReleaseCom(factory6); }
            }

            var enumAdapters1 = GetVtblDelegate<EnumAdapters1Delegate>(factory, 12);
            return enumAdapters1(factory, index, out adapter);
        }

        private static T GetVtblDelegate<T>(IntPtr comPtr, int vtblIndex) where T : Delegate
        {
            IntPtr vtbl = Marshal.ReadIntPtr(comPtr);
            IntPtr fnPtr = Marshal.ReadIntPtr(vtbl, vtblIndex * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer<T>(fnPtr);
        }

        private static void ReleaseCom(IntPtr comPtr)
        {
            if (comPtr == IntPtr.Zero) return;
            var release = GetVtblDelegate<ReleaseDelegate>(comPtr, 2);
            release(comPtr);
        }

        private static string ExtractFixedString(byte[] utf16Bytes)
        {
            string s = Encoding.Unicode.GetString(utf16Bytes);
            int nullIdx = s.IndexOf('\0');
            return (nullIdx >= 0 ? s[..nullIdx] : s).Trim();
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint ReleaseDelegate(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumAdapters1Delegate(IntPtr self, uint index, out IntPtr adapter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumAdapterByGpuPreferenceDelegate(IntPtr self, uint index, int preference, ref Guid iid, out IntPtr adapter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetDesc1Delegate(IntPtr self, out DXGI_ADAPTER_DESC1 desc);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CheckInterfaceSupportDelegate(IntPtr self, ref Guid interfaceName, out long userModeDriverVersion);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CheckFeatureSupportDelegate(IntPtr self, uint feature, IntPtr data, uint size);

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_ADAPTER_DESC1
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public byte[] Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubSysId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public long AdapterLuid;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

        [DllImport("d3d12.dll")]
        private static extern int D3D12CreateDevice(IntPtr pAdapter, uint minimumFeatureLevel, ref Guid riid, out IntPtr ppDevice);
    }
}

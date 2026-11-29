using JupiterVI;

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

var noD3d = HardwareCompatibility.Assess(new HardwareInfo());
Assert(noD3d.Status == HardwareCompatibilityStatus.Unsupported, "Missing D3D12 must be unsupported.");

var integrated = HardwareCompatibility.Assess(new HardwareInfo
{
    HasDedicatedGpu = false,
    D3D12Available = true,
    WaveLaneMax = 64,
    HighestShaderModel = 0x66,
    MeshShaderTier = 1
});
Assert(integrated.Status == HardwareCompatibilityStatus.Unsupported, "UMA/integrated adapters must be refused even when they expose the other required capabilities.");

var wave16 = HardwareCompatibility.Assess(new HardwareInfo
{
    HasDedicatedGpu = true,
    D3D12Available = true,
    WaveLaneMax = 16,
    HighestShaderModel = 0x66,
    MeshShaderTier = 1
});
Assert(wave16.Status == HardwareCompatibilityStatus.Unsupported, "Wave16 must be unsupported for the current full graphics path.");
Assert(wave16.Reasons.Any(reason => reason.Contains("Wave16", StringComparison.Ordinal)), "Wave16 failure should explain the missing fallback.");

var missingMesh = HardwareCompatibility.Assess(new HardwareInfo
{
    HasDedicatedGpu = true,
    D3D12Available = true,
    WaveLaneMin = 32,
    WaveLaneMax = 32,
    HighestShaderModel = 0x66
});
Assert(missingMesh.Status == HardwareCompatibilityStatus.SupportedWithLimitations, "Missing mesh shaders must be a limitation, not a device-wide claim.");

var knownCapabilities = HardwareCompatibility.Assess(new HardwareInfo
{
    HasDedicatedGpu = true,
    D3D12Available = true,
    WaveLaneMin = 32,
    WaveLaneMax = 64,
    HighestShaderModel = 0x66,
    MeshShaderTier = 1
});
Assert(knownCapabilities.Status == HardwareCompatibilityStatus.Experimental, "Matching capabilities are experimental until actual pipelines and titles are verified.");

const ulong gib = 1024UL * 1024 * 1024;
Assert(HardwareCompatibility.SelectMemoryProfile(64 * gib, 4 * gib) == 1, "Low free RAM must select conservative pools, even on a large machine.");
Assert(HardwareCompatibility.SelectMemoryProfile(64 * gib, 12 * gib) == 2, "Moderate free RAM must select medium pools.");
Assert(HardwareCompatibility.SelectMemoryProfile(64 * gib, 20 * gib) == 3, "Ample free RAM may select large pools.");
Assert(HardwareCompatibility.SelectMemoryProfile(0, 0) == 1, "Unknown RAM must use the conservative pools.");

var seriesX = HardwareCompatibility.ResolveConsoleProfile(false, null);
Assert(seriesX.Selected == ConsoleProfile.SeriesX && seriesX.LaunchProfile == ConsoleProfile.SeriesX && !seriesX.UsesFallback,
    "Series X selection must remain Series X without a dependency.");
var missingFidelityFx = HardwareCompatibility.ResolveConsoleProfile(true, null);
Assert(missingFidelityFx.Selected == ConsoleProfile.SeriesS && missingFidelityFx.LaunchProfile == ConsoleProfile.SeriesX && missingFidelityFx.UsesFallback,
    "A missing FidelityFX path must be reported as an explicit Series X fallback.");
string placeholderDependency = Path.GetTempFileName();
try
{
    var selectedFidelityFx = HardwareCompatibility.ResolveConsoleProfile(true, placeholderDependency);
    Assert(selectedFidelityFx.Selected == ConsoleProfile.SeriesS && selectedFidelityFx.LaunchProfile == ConsoleProfile.SeriesS && !selectedFidelityFx.UsesFallback,
        "A selected existing path passes through as Series S but does not prove DLL ABI compatibility.");
}
finally { File.Delete(placeholderDependency); }

var simulatedVendorPairs = new[]
{
    (GpuVendor: 0x10deu, CpuVendor: "GenuineIntel", Name: "NVIDIA + Intel"),
    (GpuVendor: 0x10deu, CpuVendor: "AuthenticAMD", Name: "NVIDIA + AMD"),
    (GpuVendor: 0x1002u, CpuVendor: "GenuineIntel", Name: "AMD + Intel"),
    (GpuVendor: 0x1002u, CpuVendor: "AuthenticAMD", Name: "AMD + AMD")
};
foreach (var pair in simulatedVendorPairs)
{
    var simulated = new HardwareInfo
    {
        CpuVendor = pair.CpuVendor,
        GpuVendorId = pair.GpuVendor,
        HasDedicatedGpu = true,
        D3D12Available = true,
        WaveLaneMin = 32,
        WaveLaneMax = 64,
        HighestShaderModel = 0x66,
        MeshShaderTier = 1
    };
    Assert(HardwareCompatibility.Assess(simulated).Status == HardwareCompatibilityStatus.Experimental,
        $"Simulated {pair.Name} must be classified from capabilities, not rejected by its vendor pairing.");
}

Console.WriteLine("Hardware, profile-selection, and memory-preset tests passed (12 assertion groups; 4 vendor-pair profiles are simulated, not hardware tests).");
var actual = HardwareProbe.Collect();
var actualReport = HardwareCompatibility.Assess(actual);
Console.WriteLine($"Runtime probe: {actual.CpuName} ({actual.CpuArchitecture}, {actual.LogicalCores} logical processors); {actual.GpuName}, vendor 0x{actual.GpuVendorId:X4}, non-UMA={actual.HasDedicatedGpu}, LUID={actual.GpuAdapterLuid:X16}, driver={actual.DriverVersionDisplay}; D3D12 FL 12_0={actual.D3D12Available}; SM=0x{actual.HighestShaderModel:X}; waves={actual.WaveLaneMin}..{actual.WaveLaneMax}; mesh tier={actual.MeshShaderTier}; RAM={actual.AvailableRamBytes}/{actual.TotalRamBytes}; assessment={actualReport.Status}.");
var adapters = HardwareProbe.EnumerateAdapters();
Console.WriteLine($"DXGI adapters: {string.Join(" | ", adapters.Select(adapter => adapter.DisplayName))}");
var staleSelection = HardwareProbe.Collect(ulong.MaxValue);
Assert(!staleSelection.D3D12Available && staleSelection.GpuAdapterLuid == 0 && staleSelection.D3D12Error.Contains("unavailable", StringComparison.OrdinalIgnoreCase),
    "A stale or missing user-selected adapter must not silently fall back to another GPU.");
if (adapters.Count > 0)
{
    var exactSelection = HardwareProbe.Collect(adapters[0].Luid);
    Assert(exactSelection.GpuAdapterLuid == adapters[0].Luid, "A selected adapter probe must report the exact requested DXGI LUID.");
}
Console.WriteLine("GPU enumeration, explicit LUID selection, and missing-adapter no-fallback checks passed.");

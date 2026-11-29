using System.Collections.Generic;
using System.IO;

namespace JupiterVI;

public enum HardwareCompatibilityStatus
{
    Supported,
    SupportedWithLimitations,
    Experimental,
    Unsupported
}

public sealed record HardwareCompatibilityReport(
    HardwareCompatibilityStatus Status,
    string Summary,
    IReadOnlyList<string> Reasons);

public enum ConsoleProfile { SeriesX, SeriesS }

public sealed record ConsoleProfileSelection(
    ConsoleProfile Selected,
    ConsoleProfile LaunchProfile,
    bool UsesFallback,
    string? FidelityFxPath);

/// <summary>
/// Compares detected host capabilities with requirements that are explicit in
/// the current D3D12 backend and shader/pipeline implementation. This is not a
/// game compatibility test.
/// </summary>
public static class HardwareCompatibility
{
    private const ulong Gib = 1024UL * 1024 * 1024;

    /// <summary>Chooses only among the launcher's existing host pool presets.</summary>
    public static int SelectMemoryProfile(ulong totalRamBytes, ulong availableRamBytes)
    {
        if (totalRamBytes == 0 || availableRamBytes == 0 || availableRamBytes < 8 * Gib)
            return 1;
        if (availableRamBytes < 16 * Gib || totalRamBytes < 48 * Gib)
            return 2;
        return 3;
    }

    public static HardwareCompatibilityReport Assess(HardwareInfo hardware)
    {
        var reasons = new List<string>();
        if (!hardware.HasDedicatedGpu)
        {
            reasons.Add("No adapter was confirmed as non-UMA by the Direct3D 12 architecture query. The emulator refuses integrated, software, and unknown adapters.");
            return new(HardwareCompatibilityStatus.Unsupported, "Unsupported: a dedicated non-UMA GPU is required", reasons);
        }
        if (!hardware.D3D12Available)
        {
            reasons.Add("The current graphics backend could not create a Direct3D 12 feature level 12_0 device.");
            return new(HardwareCompatibilityStatus.Unsupported, "Unsupported for the current graphics backend", reasons);
        }

        if (hardware.WaveLaneMax is > 0 and < 32)
        {
            reasons.Add($"The host reports a maximum wave width of {hardware.WaveLaneMax}; current guest shader translation has no Wave16 fallback for required paths.");
            return new(HardwareCompatibilityStatus.Unsupported, "Unsupported for the current full graphics path", reasons);
        }

        if (!hardware.SupportsSm66)
        {
            reasons.Add("Shader Model 6.6 is required by translated dynamic-resource and other host shader paths, but was not confirmed.");
            return new(HardwareCompatibilityStatus.Unsupported, "Unsupported for the current full graphics path", reasons);
        }

        if (hardware.WaveLaneMax == 0)
            reasons.Add("The host wave width could not be queried, so shader translation requirements are unverified.");

        if (hardware.MeshShaderTier == 0)
            reasons.Add("Mesh shader pipelines have no vertex/compute substitute and will be refused by the core on this device.");

        if (hardware.WaveLaneMax == 0)
            return new(HardwareCompatibilityStatus.Experimental, "Experimental — required host capabilities are not fully known", reasons);

        if (hardware.MeshShaderTier == 0)
            return new(HardwareCompatibilityStatus.SupportedWithLimitations, "Supported with limitations — mesh shader pipelines are unavailable", reasons);

        if (reasons.Count == 0)
        {
            reasons.Add("Detected capabilities match the current backend's known host requirements, but hardware pipeline and title behavior are not established by detection alone.");
            return new(HardwareCompatibilityStatus.Experimental, "Experimental — required host capabilities detected", reasons);
        }

        return new(HardwareCompatibilityStatus.Experimental, "Experimental — required host capabilities detected", reasons);
    }

    /// <summary>
    /// Mirrors the repository's launcher behavior. A selected Series S profile
    /// is only passed through when a PC FidelityFX DLL path exists. The DLL's
    /// API exports and functionality are still validated by the core at use.
    /// </summary>
    public static ConsoleProfileSelection ResolveConsoleProfile(bool seriesSSelected, string? fidelityFxPath)
    {
        var selected = seriesSSelected ? ConsoleProfile.SeriesS : ConsoleProfile.SeriesX;
        bool dependencyPresent = !string.IsNullOrWhiteSpace(fidelityFxPath) && File.Exists(fidelityFxPath);
        var launchProfile = seriesSSelected && dependencyPresent ? ConsoleProfile.SeriesS : ConsoleProfile.SeriesX;
        return new(selected, launchProfile, seriesSSelected && !dependencyPresent, dependencyPresent ? fidelityFxPath : null);
    }
}

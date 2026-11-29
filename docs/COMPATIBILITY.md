# Compatibility status

Jupiter-VI is the product name for this Neptune / Victory based project. The
frontend can discover and validate a title directory, but that
does not establish that Victory can execute that title or render it on a
particular PC. No game files are included. Users must supply game files they
are authorized to use.

## What the source requires

The Windows host backend is Direct3D 12 and creates its device with minimum
feature level 12_0 (`crates/victory-gpu/src/host.rs`). The shader translator
uses Shader Model 6.6 host features, including direct resource-heap access;
translated mesh pipelines additionally check both Shader Model 6.6 and a
nonzero D3D12 mesh-shader tier (`crates/victory-gpu/src/host.rs` and
`crates/victory-gpu/src/pipeline/host.rs`). Missing mesh support is rejected
at pipeline creation. There is no vertex/compute replacement for a guest mesh
pipeline in that path.

Wave behavior is not selected by vendor name. The core reads
`WaveLaneCountMax` from D3D12 and informs the translator. Some guest Wave64
compute shaders can be translated onto host Wave32 when their lane operations
stay within each half; shaders whose behavior crosses halves or relies on
console-wave LDS semantics retain stricter requirements. Wave16 is not treated
as Wave32, and the current relevant translator paths do not provide a Wave16
fallback. A wave query failure is unknown, not proof of compatibility.

| Capability | Source-backed requirement or behavior | Classification impact |
| --- | --- | --- |
| Windows x64 / Direct3D 12 FL 12_0 | The shipped Windows frontend targets x64; the core creates a D3D12 device at FL 12_0. | No usable device at this level: unsupported for the current graphics backend. |
| Dedicated adapter | The launcher and core query `D3D12_FEATURE_ARCHITECTURE1`; the core only creates an emulator device for an adapter reporting `UMA == false`. The launcher passes that adapter's DXGI LUID as `VICTORY_GPU_LUID`. | UMA, software, unknown, or unselectable adapter: emulator commands are refused. The UI remains available for diagnostics. |
| Shader Model 6.6 | Used by current translated dynamic-resource paths and mesh pipelines. | Not confirmed: unsupported for the current full graphics path. |
| Wave width | The translator queries host maximum wave lanes and specializes selected translations. | Known max below 32: unsupported for the current full graphics path; 32 or above is not proof every shader works. |
| Mesh shader tier | Required by translated host mesh pipelines; queried on the actual pipeline path. | Missing tier: those pipelines are refused; other paths may still initialize. |
| DXR / hardware ray tracing | The current backend does not create a D3D12 ray-tracing state object or query a DXR tier. Some guest intersection work is translated to ordinary shaders and software BVH code. | No general DXR minimum is established by current source. This does not mean all guest ray-tracing behavior is implemented. |
| VRAM and shared memory | No universal dedicated-VRAM threshold is enforced. Resource pools, texture caches, and guest memory are separately emulated/managed. | Shared memory is not dedicated VRAM. A low-memory device can still run out of host or GPU memory; no source-backed minimum is published. |
| System RAM | The GUI selects among pool presets based on installed RAM; these are tuning values, not tested minimum requirements. | The current repository has no verified minimum or recommended RAM amount for a game. |
| Account/store entitlement | The HLE lacks an authorized Xbox account/store provider. User, privilege, and license operations fail closed. | Titles requiring these services cannot get past those checks. |

The launcher enumerates DXGI adapters in high-performance preference order
when Factory6 is available (and standard order on older systems), then selects
the first non-software adapter whose D3D12 architecture query succeeds and
reports non-UMA. The core independently repeats the query and creates its
device on the requested LUID; it refuses UMA, software, or unknown adapters.
If the LUID is missing, the core applies the same high-performance selection.
This supports hybrid laptops without relying on the default adapter. The GUI
does not yet provide a manual picker when a machine has multiple discrete
GPUs; core logs identify the adapter actually used.

No Intel, AMD, or NVIDIA family is treated as categorically compatible. The
backend is D3D12-based and contains no vendor-name gate, so multiple vendors
are plausible when their actual device capabilities and drivers satisfy the
shader/pipeline paths. This repository has not established equivalent
end-to-end operation on those vendors.

The BVH triangle-intersection lowering marks its arithmetic `dx.precise`.
Without that annotation, the Intel driver contracted edge products and
produced tiny negative barycentric values for an exact-vertex hit. The
synthetic host-buffer and title-memory intersection tests now pass on this
Intel device. This verifies that specific translated operation only; it does
not verify GTA VI startup or rendering.

## Launcher hardware report and presets

At startup the launcher reports CPU name, process architecture, logical
processor count, GPU name/vendor ID, DXGI dedicated and shared memory, DXGI
driver version (opaque raw value), D3D12 FL 12_0 creation success, shader
model, wave range, mesh tier, physical RAM, and Windows build. It labels
matching detected capabilities **Experimental**, because detection alone
does not verify pipelines or games. Missing mesh support is **Supported with
limitations**; missing D3D12 FL 12_0, Shader Model 6.6, or a known wave maximum
below 32 is **Unsupported** for the current full graphics path. An unknown
wave query remains **Experimental**.

The report is a host-capability assessment, not a game compatibility result.
“Supported” remains unused until a configuration has reproducible hardware
and workload verification. The launcher exports these fields with its local
diagnostics bundle; it does not upload them.

The RAM presets only configure host-side pools and staging/cache sizes through
existing environment variables. Auto selects conservative pools when free
physical RAM is unknown or below 8 GiB, medium pools below 16 GiB free, then
uses installed RAM to choose medium below 48 GiB or large at/above 48 GiB.
These existing pool presets do not change GPU feature support and are not
RAM/VRAM requirements. No valid
general mesh-to-vertex fallback or Wave16 fallback is implemented. The core
rejects mesh pipelines on a host without mesh support and refuses shader
translations it cannot lower; the launcher does not invent an alternate
renderer.

## Existing frontend controls

These controls connect to current emulator behavior:

- **Series X / Series S** selects the console identity and guest-reported
  memory profile. Series S also uses a lower target-memory reserve. It does
  not select a different host graphics backend.
- **FidelityFX DLL** redirects the guest FidelityFX modules to a PC DLL. The
  core resolves `ffxCreateContext`, `ffxDestroyContext`, `ffxConfigure`,
  `ffxQuery`, and `ffxDispatch` on first use and expects compatible
  Direct3D 12 descriptions and objects. The GUI checks only that the selected
  path exists; it does not pre-load the DLL or validate its ABI. The UI
  distinguishes the profile argument from confirmed DLL loading. Do not
  select an unrelated DLL.
- **Memory / pool profile**, **ambient light**, **shader compile wait**, and
  **indirect draw mode** set existing Victory environment switches.
- **Warm shader cache** scans and translates shader containers and, by
  default, attempts compute-pipeline creation. It is optional and can refuse
  work that the host cannot translate or create.
- **Auto-tap A** supplies input during startup; it does not affect graphics
  compatibility.

## Not currently exposed or implemented as frontend features

- A user-selectable host FPS limiter with distinct guest-simulation and
  presentation pacing.
- General resolution scaling or dynamic resolution. Console profiles let
  the guest choose its own rendering path; they are not a frontend scaling
  control.
- Low, Balanced, High, or Ultra graphics presets with validated quality
  changes.
- Portable user profiles or cache-integrity verification. The launcher reports
  cache size and can clear the generated Victory cache after confirmation; it
  has a sanitized diagnostics ZIP export and does not upload crash reports.

These features should remain unavailable until they are connected to a
correct core API and tested. The core's guest frame clock is not by itself a
host presentation limiter.

## Account and license requirements

The current HLE has no authorized Xbox account or store service. It reports
no default signed-in user and cannot verify a game or add-on license. Titles
that require those services will stop at that point. Do not treat a game
directory, local save namespace, or package-presence result as proof of
account authentication or ownership.

## Representative hardware classes

This is a capability-based expectation matrix, not certification of named GPU
models. Every listed family still depends on the exact device, driver,
Windows D3D12 runtime, and shader/pipeline behavior.

| Hardware class | Source-based expectation | Verified here? |
| --- | --- | --- |
| Intel integrated graphics with Wave16 and no mesh tier (the inspected UHD configuration) | Refused for emulator execution because it reports UMA; the current shader path also has no Wave16 fallback and mesh pipelines are refused. Lower guest resolution does not alter these capabilities. | Specific shader tests on one Intel UHD system only; no game launch. |
| Intel Arc | Potentially suitable only if the selected device reports FL 12_0, SM 6.6, wave max >=32, and the needed mesh tier. | No Arc system verification. |
| AMD Radeon | Same capability checks as other vendors; missing mesh tier limits/refuses mesh pipelines. | No AMD system verification in this audit. |
| NVIDIA GeForce | Wave32 can enable selected paired Wave64 translations; actual SM 6.6 and mesh tier still must be queried. | NVIDIA is referenced in code comments for Wave32 behavior, but no model-wide or current-run verification is claimed. |
| Older D3D12 GPUs below FL 12_0 or without SM 6.6 | Unsupported for the current full graphics path. | Determined from code gates, not hardware tests. |
| Newer GPUs with the reported requirements | Experimental. Resource format/PSO validation, driver behavior, workload-specific shader requirements, memory, and correctness remain. | Not verified merely by capabilities. |

## What each validation stage means

1. The launcher starts: WPF and its .NET runtime opened.
2. The graphics backend initializes: a D3D12 device and backend objects were created.
3. Guest code executes: the loader prepared and entered guest code.
4. A game reaches gameplay: the title passed startup and account/service checks.
5. The game runs correctly: rendering, simulation, stability, and usable performance were tested.

A title folder scan, shader translation test, or successful process start only
proves its corresponding step. None proves later stages.

## Test scope

Record each compatibility claim with the exact GPU, driver, OS, emulator
revision, and test performed. On the previously inspected Intel UHD device,
the shader suite had 237 passing tests, 5 failing hardware-backed pipeline
tests, and 2 ignored tests. The failures involve Float64 operations, LDS
atomic operations, and lane permutation. The six intersection tests passed
after the precision fix. This is one Intel device, not a multi-vendor test.
Shader translation and synthetic GPU tests do not establish that GTA VI
launches or renders correctly; no successful GTA VI launch is verified.

# Compatibility status

Jupiter-VI is the planned frontend name for this Neptune / Victory based
project. The frontend can discover and validate a title directory, but that
does not establish that Victory can execute that title or render it on a
particular PC. No game files are included. Users must supply game files they
are authorized to use.

## Graphics backend

The current Windows graphics path is Direct3D 12. Detecting D3D12 or Shader
Model 6.6 alone is not enough to establish compatibility. The shader
translator and pipeline builder have additional host requirements.

| Capability | Current status | Consequence |
| --- | --- | --- |
| D3D12 | Required by the current Windows graphics backend | A system without a usable D3D12 device cannot use this backend. |
| Host wave size 32 | Supported for selected guest Wave64 compute operations using paired lanes | This is a translator path, not a general equivalence between wave sizes. |
| Host wave size 16 | Unsupported by the current translator | The paired-lane lowering checks for 32 lanes; Wave16 is not treated as Wave32. |
| Mesh shaders | Required for host mesh-shader pipelines | The pipeline builder rejects mesh pipelines when the host lacks the required mesh tier and shader model. No vertex/compute substitute is currently implemented in that path. |
| Shared GPU memory | Some resources can use host-managed memory, but guest memory budgets are emulated | Shared system memory is not dedicated VRAM and does not guarantee the title's memory requirements can be met. |
| Ray-traced lighting | Not implemented as a general rendering path | Neptune's ambient-light stand-in is a separate feature and should not be described as ray tracing. |
| Platform account and store entitlement | Unsupported without an authorized platform account/store provider | User creation, privilege checks, and license queries fail closed. The core does not create signed-in users or active licenses. |

On the Intel UHD configuration previously inspected, the reported host is
Wave16 and lacks mesh shaders. The current translator and mesh pipeline do
not support those capabilities. A Series S guest profile does not change
these host facts.

The BVH triangle-intersection lowering marks its arithmetic `dx.precise`.
Without that annotation, the Intel driver contracted edge products and
produced tiny negative barycentric values for an exact-vertex hit. The
synthetic host-buffer and title-memory intersection tests now pass on this
Intel device. This verifies that specific translated operation only; it does
not verify GTA VI startup or rendering.

## Existing frontend controls

These controls connect to current emulator behavior:

- **Series X / Series S** selects the console identity and guest-reported
  memory profile. Series S also uses a lower target-memory reserve. It does
  not select a different host graphics backend.
- **FidelityFX DLL** redirects the guest FidelityFX modules to a PC DLL. The
  core expects the FidelityFX API exports and compatible Direct3D 12
  descriptions and objects. The GUI currently checks file existence, not
  ABI or export compatibility. Do not select an unrelated DLL.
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

## Test scope

Record each compatibility claim with the exact GPU, driver, OS, emulator
revision, and test performed. After the BVH precision fix, the Intel UHD
shader suite had 237 passing tests, 5 failing hardware-backed pipeline tests,
and 2 ignored tests. The remaining failures involve Float64 operations, LDS
atomic operations, and lane permutation. Shader translation tests and emulator
startup tests do not establish that a commercial game launches or renders
correctly; this run is not a successful game-launch test.

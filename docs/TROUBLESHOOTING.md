# Troubleshooting

## Launch or initialization failed

Check the GUI diagnostic log and the recent Victory crash log under
`%LOCALAPPDATA%\victory\data\<title-id>\crashes.log`. Keep the emulator exit
code and the full exception record. A crash inside the prepared guest image
does not by itself identify a source function; matching guest symbols or
additional debugging evidence are needed to resolve it. Current exception
reports include the loaded module base/RVA, context RIP, thread ID, registers,
host commit snapshot, and tracked guest-range totals. A guest `INT3` is reported
as a guest breakpoint; its cause still needs the preceding failure and guest
control flow to be identified.
Use **Export diagnostics** in the launcher to review and save a local ZIP with
a sanitized hardware/settings summary, launcher log, and the last 400 lines of
the newest Victory crash log. Inspect the preview before saving or sharing it.
The archive is not uploaded. Paths are redacted, so exported logs may omit
details needed to resolve path-specific failures.

## GPU capability warning

Direct3D 12 availability does not guarantee that the current shader
translator can build every title pipeline. In particular, the current
translator has no Wave16 lowering path, and mesh-shader pipelines require
host mesh-shader support. A lower console profile does not add either
capability. See [Compatibility](COMPATIBILITY.md).

## Shader-cache warm fails

Warming reads title shader containers and writes emulator caches. It may
also ask the host driver to create compute pipelines. A nonzero warm-process
exit means the GUI will stop before starting the game. A successful process
exit is not proof that every shader translated or that the game is
compatible; inspect the warm summary and diagnostic log.

## Cache is corrupted or unexpectedly large

Use **Clear Emulator Cache…** in Setup & settings to see the current cache
size and remove generated files under `%LOCALAPPDATA%\victory\cache`. The
launcher refuses cleanup while a Victory process is running and asks before
deleting. Cache data can be rebuilt, so the next shader/pipeline use may take
longer. This action does not target game folders, saves, or the separate
`%LOCALAPPDATA%\victory\data` directory. Reparse-point paths are refused.

## FidelityFX DLL

Only use a PC FidelityFX DLL that implements the API expected by this core
and matches its Direct3D 12 interface. The current GUI does not validate
exports or ABI before launch. Selecting an unrelated DLL can fail later in
the emulator. Do not use a DLL merely because its filename contains
`FidelityFX`.

## Account or license lookup failed

The current core does not provide platform sign-in or a store entitlement
service. It returns an explicit no-default-user or offline-store error rather
than manufacturing an account or license. There is no frontend workaround;
the emulator would need an authorized platform integration to support those
calls.

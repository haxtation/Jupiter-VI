# Launcher configuration

The WPF launcher stores its GUI settings outside the repository at:

```text
%LOCALAPPDATA%\JupiterVI\jupiter_gui_config.json
```

The JSON object uses `schema_version: "1"`. Version 1 records the selected
game folder and FidelityFX path, console mode, shader-warm option, startup
input option, supported Victory environment toggles, and runtime profile
indices. Paths in this file refer to the local PC; do not publish or share it.

The launcher continues to read the previous unversioned string-valued JSON
format. It migrates that file on the next settings save and keeps the preceding
complete file as `jupiter_gui_config.json.bak`. If this new path does not exist,
it also reads `%LOCALAPPDATA%\NeptuneVI\neptune_gui_config.json` without
moving or deleting it; the next save writes a separate Jupiter-VI file. Writes use a temporary file in
the same directory followed by replacement so an interrupted write does not
leave a partially serialized main file.

If the file is malformed or has a newer unsupported schema version, the
launcher logs the issue and disables autosave for that session. This preserves
the original file. Back up or move it manually before asking the launcher to
create fresh settings. The `.bak` file can be restored by closing the launcher,
renaming it to `neptune_gui_config.json`, and starting the launcher again.

This is a single local settings file. Per-game profiles, profile import/export,
and a GUI reset-to-defaults action are not implemented yet.

# First-run setup

On a PC with no existing Jupiter-VI GUI settings, the launcher opens the setup
wizard. Open it later from **Game Setup & Settings → Run Setup Wizard…**.

The steps:

1. Explain the experimental status and legal-material requirements.
2. Select a locally available, legally obtained game folder. The launcher
   checks expected filenames and manifest fields; it does not verify ownership
   or title compatibility.
3. Review detected host CPU, GPU, D3D12, shader model, wave lanes, mesh shader
   support, and system memory. The report calls out host features the current
   emulator does not support.
4. Review whether folder structure checks passed, then finish to save the
   selected folder and current launcher settings.

Cancel closes the wizard without saving its setup changes. On the first run,
the wizard will appear again until setup is finished. Users can finish without
selecting a folder and set one later. The wizard does not change game files,
download files, select an external DLL, or claim a successful launch.

Folder validation and host capability detection are separate from an actual
title launch. See [Compatibility](COMPATIBILITY.md) for known emulator and
Intel UHD limitations.

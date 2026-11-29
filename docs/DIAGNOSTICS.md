# Diagnostics export

The launcher offers **Export diagnostics** in its diagnostic-log panel. Before
saving, it displays the exact text files that will be added to the ZIP:

- `diagnostics.txt`: UTC generation time, launcher/core versions, detected
  hardware and selected settings. It reports only whether a game folder is
  selected, never its name or path. Selected and effective console profiles
  are both shown, including Series X fallback when the Series S DLL is missing.
  Folder validation is explicitly not described as compatibility verification.
- `launcher-log.txt`: the visible launcher log.
- `crash-log-tail.txt`: the final 400 lines from the newest `crashes.log` under
  the local Victory data directory, when present; otherwise a status file says
  no crash log was found.

Unhandled exception entries include the exception code, fault address, context
RIP, faulting thread ID, module name/base/RVA, integer registers and flags, and
best-effort host process/system memory and commit snapshots. The registered
guest-memory totals cover tracked image ranges, mapped page views, virtual
reservations, and large heap blocks; they are logical range sizes, not resident
or committed byte counts. If an earlier host failure was logged, the crash
entry records a short category (for example, Windows commit-limit error 1455)
without duplicating raw error text that might contain a local path. Guest
`OutputDebugString` content is omitted from logs and diagnostics; only its byte
length is recorded. Breakpoint reports include the single opcode byte, not a
code window.

The emulator does not currently write a minidump. Diagnostics export contains
text logs only; the exporter does not include game files, guest memory dumps,
shader caches, saves, or raw emulator configuration.

The exporter redacts known local directories, Windows absolute paths, user
folder names, and common credential patterns. Redaction can remove useful
context. Review the preview before saving or sharing the ZIP. It is saved only
to the location selected in the Save dialog and is never uploaded. It excludes
the game installation, raw emulator configuration, saves, and cache contents.

A diagnostics archive can still contain sensitive information not matched by
these rules. Inspect the preview carefully before sharing. Exporting evidence
does not establish that the game launched or that a crash was solved.

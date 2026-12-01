# libwebp tools

Google's official libwebp 1.6.0 Windows x64 release binaries, unmodified:
https://storage.googleapis.com/downloads.webmproject.org/releases/webp/libwebp-1.6.0-windows-x64.zip

| File | Used by |
|---|---|
| `img2webp.exe` | Tools/RPG Maker Animation Import: encodes frame sequences to animated WebP |
| `cwebp.exe` | Same tool: slices strip images (`-crop`) into cells |
| `webpinfo.exe` | Manual checks (frame count, durations, loop count) |

License: BSD (see `COPYING`).

Note: the Windows `img2webp.exe` can't read arguments from a file ("unavailable with Unicode binaries"), so the importer passes
everything on the command line.

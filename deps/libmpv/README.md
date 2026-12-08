# libmpv native runtime

This directory is populated by `sh manager.sh setup`. Downloaded DLLs and release metadata are intentionally ignored by Git.

The setup script downloads the latest non-v3 x64 `mpv-dev` archive from the `shinchiro/mpv-winbuild-cmake` releases. 7-Zip must be installed to extract the archive.

You can instead place `mpv-2.dll` and its dependent DLLs here manually. During build they are copied to the application's `libmpv` output directory. Another option is setting the `WINNA_LIBMPV_DIR` environment variable to a directory containing `mpv-2.dll` or `mpv-1.dll`.

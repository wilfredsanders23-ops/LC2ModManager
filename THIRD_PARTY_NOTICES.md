# Third-Party Notices

LC2 Mod Manager makes use of the following third-party libraries and external services:

## Bundled / NuGet Dependencies

1. **SharpCompress** (`0.48.0`)
   - License: MIT License
   - Repository: https://github.com/adamhathcock/sharpcompress
   - Used for safe extraction of `.rar` and `.7z` mod archives (with path-traversal/Zip-Slip guards).

2. **Microsoft.Web.WebView2** (`1.0.3179.45`)
   - License: Microsoft WebView2 SDK License
   - Website: https://developer.microsoft.com/en-us/microsoft-edge/webview2/
   - Used for the optional built-in browser window so users can log in and download from Nexus Mods under their own account.

## External Components Downloaded at User Request (Not Bundled)

3. **BepInEx 6 (Unity IL2CPP x64)**
   - License: GNU Lesser General Public License v2.1 (LGPL-2.1)
   - Official builds: https://builds.bepinex.dev/projects/bepinex_be
   - Repository: https://github.com/BepInEx/BepInEx
   - Downloaded directly from official BepInEx CI builds only when the user clicks Install/Update.

## External Platforms & Community Mods

- **Nexus Mods** (`https://www.nexusmods.com/lostcastle2`) — Mod catalog metadata, thumbnails, and file lists fetched via public Nexus Mods APIs. Free-account downloads always respect Nexus Mods' website confirmation flow.
- **GitHub Releases** — Public mod releases fetched only from repositories explicitly listed or added by the user.
- All mods installed through this manager remain the intellectual property of their respective authors.

# DroidLite

Run Android apps on Windows with Google Play and GPU graphics. The launcher is one 30 KB file with no installer.

**[Download DroidLite.exe](https://github.com/salisu062/DroidLite/releases/latest)**

> **Beta.** It builds and starts, but few PCs have tested it. If something breaks, [open an issue](https://github.com/salisu062/DroidLite/issues) with the exact error text.

## What it does

DroidLite downloads Google's official Android Emulator and a Google Play image on first run, then starts them with one click. After that, Android boots from a saved snapshot and opens fast.

- Android 14 with the Play Store
- GPU graphics (DirectX or OpenGL)
- APK install by button, drag and drop, or Open with DroidLite
- Nothing installed outside its own folder

## You need

- Windows 10 or 11, 64-bit
- 8 GB RAM or more
- About 15 GB of free disk space (2.5 GB download)
- Virtualization on in the BIOS
- Windows feature **Windows Hypervisor Platform** turned on

## Install

1. Download `DroidLite.exe` from the [latest release](https://github.com/salisu062/DroidLite/releases/latest). Put it in any folder.
2. Double-click it. If SmartScreen warns you, click **More info**, then **Run anyway**. The file is unsigned.
3. Click **Turn on virtualization**, tick **Windows Hypervisor Platform**, press OK, and restart Windows. Do this once.
4. Click **Launch Android**. The first launch downloads everything and takes a while.
5. Open the Play Store and sign in.

## Buttons

| Button | Action |
| --- | --- |
| Launch Android | Downloads what is missing, then starts Android |
| Install APK | Installs an `.apk` into the running Android |
| Settings | Memory, CPU cores, screen layout, graphics, sound, reset |
| Turn on virtualization | Opens the Windows features dialog |

## Settings

Change them in the app or in `%LOCALAPPDATA%\DroidLite\config.ini`.

| Key | Default | Meaning |
| --- | --- | --- |
| `ram` | `4096` | Memory for Android in MB (minimum 2048) |
| `cores` | `4` | CPU cores |
| `disk` | `12` | Storage in GB. Applies to a new or reset Android |
| `api` | `34` | Android API level of the Play image |
| `gpu` | `auto` | `auto`, `host`, `angle_indirect`, `swiftshader_indirect` |
| `layout` | `phone` | `phone` (portrait) or `tablet` (landscape) |
| `audio` | `1` | `1` for sound, `0` for none |

Games glitching or showing a black screen? Set graphics to **DirectX (ANGLE)** first, then **Hardware (OpenGL)**.

## Files and uninstall

Everything lives in `%LOCALAPPDATA%\DroidLite`: `sdk\` (emulator, adb, Android image), `avd\` (your apps and data) and `config.ini`. To uninstall, delete that folder and `DroidLite.exe`.

## Build from source

On Windows, in Command Prompt:

```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /out:DroidLite.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll ^
  /r:System.Xml.Linq.dll /r:System.IO.Compression.dll ^
  /r:System.IO.Compression.FileSystem.dll DroidLite.cs
```

The whole app is [`DroidLite.cs`](DroidLite.cs). It reads Google's public SDK catalog at `dl.google.com`, downloads the emulator, adb and a `google_apis_playstore` x86_64 image, checks each file against Google's SHA-1 checksum, writes a virtual device config, and starts `emulator.exe`. Nothing from Google is stored in this repository.

## Troubleshooting

- **"Android needs Windows virtualization to run."** Turn on Windows Hypervisor Platform and check the BIOS.
- **Download stops.** Press Launch again. Downloads resume.
- **"Could not find the emulator or the image."** Open an issue with the exact message.
- **Play Store says the device is not certified.** Open an issue. Google decides certification.
- **APK install fails.** Wait for the Android home screen, then retry.

## Limitations

- No key mapping, so touch-first games are awkward with mouse and keyboard.
- Some apps and games refuse to run on emulators.
- ARM-only apps may run slowly or not at all.
- Windows only.

## License

MIT. See [LICENSE](LICENSE).

DroidLite is not affiliated with Google. The Android Emulator, system images and Google Play belong to Google and are downloaded under Google's terms.

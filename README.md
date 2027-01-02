# Silent Hill 4 Enhancement Mod 1.0.0
Mod developed by Mohammed Alzanbahi. العربية: `README-AR.md`

An enhancement mod for the GOG version of Silent Hill 4: The Room, with a newer camera, modern controls and sharper textures. It also adds a full Arabic translation as a language option in the Settings menu.

**[Download the installer: SH4-Mod-Setup.exe](../../releases/latest/download/SH4-Mod-Setup.exe)** (under 1 MB) · [All files](../../releases/latest)

### Before and after
![](docs/before-after.gif)

[Full clip with sound](docs/before-after.mp4)

### Walking and turning
![](docs/movement.gif)

[Full clip with sound](docs/movement.mp4)

### Aiming and shooting
![](docs/shooting.gif)

[Full clip with sound](docs/shooting.mp4)

### Screenshots

| | |
|---|---|
| ![](docs/camera.jpg) | ![](docs/aiming.jpg) |
| ![](docs/title.jpg) | ![](docs/settings.jpg) |
| ![](docs/dialogue.jpg) | ![](docs/door.jpg) |
| ![](docs/intro.jpg) | ![](docs/peephole.jpg) |

## What it adds
- Over-the-shoulder camera and camera-relative movement, set up from the first launch.
- Modern Xbox controller layout: LT/RT, dodge on B, and RB/LB to move between Settings pages.
- Free gun aiming with a centre dot. Melee is unchanged.
- 4K default resolution, MSAA 8x and 16x anisotropic filtering.
- Arabic menus, dialogue, memos and items. Voices stay English.
- Arabic media pack (separate download): maps, signs and the movies that contain writing.
- HD texture pack (five separate files, 3.9 GB download, 8.2 GB installed): 2871 textures upscaled 4x.

## Requirements
- Silent Hill 4 from GOG with an unmodified executable.
- Zealot Camera Mod v1.2, not included because it is not ours; the installer offers to download it from its author's page: https://github.com/zealottormunds/sh4modloader/releases
- Windows 10 or 11, and an Xbox or other XInput controller.

## Install
![](docs/setup-en.jpg)

1. Download [SH4-Mod-Setup.exe](../../releases/latest/download/SH4-Mod-Setup.exe) and open it. It finds the game by itself; if not, press Choose and pick `SILENT HILL 4.exe`.
2. Choose the parts you want, agree to the Zealot camera mod download, and press Install.

It downloads the rest (about 4.2 GB with everything) and continues from where it stopped if the connection drops. With everything selected, keep about 13 GB free while installing; the game folder grows by about 8.5 GB.

The program is not signed, so Windows may say "Windows protected your PC": press More info, then Run anyway. Its source is in `source/Setup`, and its SHA-256 is in `SHA256SUMS.txt` on the release page.

### Manual install
1. From Releases, download all seven files into one folder: the main file, ArabicMedia and the five HDTextures parts (about 4.2 GB).
2. Unpack only the main file, `SH4-Enhancement-Mod-1.0.0.zip`. Leave the others zipped where they are.
3. Close the game and run `Install.bat` from the unpacked folder.
4. Say yes when the installer offers to download Zealot's mod from its author's page.

The installer checks the game version, warns you if a file is missing, and keeps a copy of every file it changes in `SH4Enhancement_backup` inside the game folder. Keep that folder: uninstalling needs it. You need about 9 GB of free space.

## Controls
LT ready weapon, RT attack, B dodge/back, A action, X item info, Y items, LB run, RB look back, D-pad up map, left stick click scrapbook. F1 camera menu (during play only), F3 new movement on/off.

## Existing saves
Movement and resolution options are stored in the save, so set them once in Settings: Head Motion to Off, First Person Movement to the second value. The installer and uninstaller never touch saves.

## Uninstall
Switch the game to English and close it. Then open `SH4-Mod-Setup.exe` again and press Remove the mod, or run `Uninstall.bat`. Either one works, whichever way you installed. Game files go back to how they were before installing.

## Troubleshooting
- "Unsupported game version": repair the game in GOG Galaxy, then install again.
- "Not writable": run the program or `Install.bat` as administrator.
- Low frame rate: in `dxcfg.ini` change `msaa_8x` to `msaa_4x`.
- Logs: `Remaster*.log` and `Controls2D.log` in `plugins`.

## Compatibility
Not compatible with other mods that replace `d3d8.dll`. Non-GOG versions are not supported.

## Credits
- Zealot Camera Mod by zealottormunds (downloaded by the player).
- Controls2D 1.1 by andrewjose, MIT: https://github.com/andrewjose/sh4-2dcontrols-mod
- Target selection notes from Drgwan's project: https://github.com/Drgwan/Silent-Hill-4-The-Room-Remaster. The code here is our own.
- Fonts: Noto Naskh Arabic, Amiri and Tajawal, SIL OFL 1.1.
- Texture upscaling: Real-ESRGAN (realesrgan-x4plus).
- **AI disclosure:** the code, the translation and the image and movie edits were made with Claude (Claude Code by Anthropic), directed and tested in game by Mohammed Alzanbahi.

## License
The mod code (`source` and `installer`) is MIT. This does not cover original game content or the images, movies and text derived from it. Other components keep their own licenses, see `licenses`.

Free, unofficial fan mod, not affiliated with Konami. Trademarks and original content belong to their owners. The original game is required. The plugin source is in `source`.

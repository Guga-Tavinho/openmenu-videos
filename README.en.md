# openMenu with Videos

[Português](README.md) | **English**

A modified [openMenu Virtual Folder Bundle](https://github.com/DerekPascarella/openMenu-Virtual-Folder-Bundle)
for Dreamcast with GDEMU. It adds:

- **Game videos in place of the box art**, with sound, when the cursor stops on a game.
- **A screensaver** that shows the box art or the videos full screen.
- **openMenu and GD MENU Card Manager in Brazilian Portuguese**, with accented letters.
  English is still there and is still the default.
- **A FoldersDefaultPTBR theme**, with the button legend in Portuguese.

![A video playing in place of the box art](docs/capturas/flycast_video_16x9.png)

## What's new

### Videos in place of the box art

When the cursor stops on a game, the menu waits half a second and plays a short
video of it where the box art was. The background music pauses and comes back
afterwards. It works in all four styles: Folders, Scroll, List and Grid. Games
without a video keep showing their box art.

In *Settings → Game Videos*: `Off`, `On` or `On (No Sound)`.

### Screensaver

In *Settings → Screensaver*: `Off`, `Box Art` (the box art of every game on the
SD card, full screen) or `Videos` (the game videos full screen, one after the
other). In *Idle Time*: 3, 5 or 10 minutes without input. Any button takes you
back to the menu exactly as you left it.

| Box Art | Videos |
|---|---|
| ![](docs/capturas/openmenu_protetor_imagens.png) | ![](docs/capturas/openmenu_protetor_videos.png) |

### Brazilian Portuguese

- **In openMenu:** *Settings → Language → Português (BR)*. The menu fonts gained
  the accented letters.
- **In GD MENU Card Manager:** the *Idioma / Language* selector. The first time,
  it follows the Windows language.
- **FoldersDefaultPTBR theme:** the button legend (Start disc, Previous folder...)
  is in Portuguese. Pick it in *Settings → Theme*.

| openMenu | Card Manager |
|---|---|
| ![](docs/capturas/openmenu_tema_ptbr.png) | ![](docs/capturas/cardmanager_ptbr.png) |

## How to use

1. Download the `.zip` from **[Releases](../../releases)** and extract it to a
   folder with a short path, such as `C:\GDMENU` or the Desktop. There is
   nothing to install: .NET and ffmpeg, which converts the videos, are included.
2. Open `GDMENUCardManager.exe` and load your SD card as usual.
3. Add the videos in one of these ways:
   - **All at once:** the **Online Videos** button, above the games list. It
     looks in this repository's [`videos`](videos) folder for a video for every
     game that doesn't have one yet, by the game's name, and shows the list for
     you to check. Exact matches come already ticked. Untick what you don't
     want, double-click a game to pick another video, and click
     **Download and Convert**.
   - **One game:** open the game's artwork window (the same one you use to change
     the box art) and, in the **Game Video** section, choose the length (15, 20
     or 30 s) and click **Search Online** to pick a video from the `videos`
     folder, or **Add Video** to use a file from your computer (MP4, MKV,
     AVI...).
4. Click **Save Changes**. The new menu and the videos are written to the SD card.

| Online Videos (every game) | Search Online (one game) |
|---|---|
| ![](docs/capturas/cardmanager_videos_online.png) | ![](docs/capturas/cardmanager_buscar_online.png) |

To watch a game's video, open the artwork window and click **>**: the video
plays in place of the box art, with sound, the way openMenu will show it (click
it to pause). Another **>** goes to the next game and **<** goes back to the box
art.

| Box art | Video |
|---|---|
| ![](docs/capturas/cardmanager_ptbr_capa.png) | ![](docs/capturas/cardmanager_previa_video.png) |

The screenshots of the Card Manager are in Portuguese; in English the buttons
have the names used above.

**SD card space:** every 10 s of video takes about 4 MB (30 s ≈ 12 MB per game).
Videos are converted to 256×256, 20 fps, with stereo sound.

**Updates:** the Card Manager in this version looks for updates in *this*
repository. That way it doesn't replace itself with the original bundle, which
has no videos.

## Notes

- **Saved settings:** the new options (videos, language, screensaver) change the
  format of openMenu's settings file, on the VMU and on the SD card. If you go
  back to the official openMenu, your settings may reset to the defaults.

## For developers

How to build, the `VIDEO.DAT` format, the translation and theme tools, and
testing in the emulator are covered in [docs/DESENVOLVIMENTO.md](docs/DESENVOLVIMENTO.md)
(in Portuguese).

| Folder | What it is |
|---|---|
| `openMenu/` | openMenu source with the video player, the screensaver and the translation |
| `CardManager/` | GD MENU Card Manager with the video features and the translation |
| `tools/omv/` | video converter for `VIDEO.DAT`, a browser simulator and a test image builder |
| `tools/i18n/` | translations and the generator for the fonts' accented letters |
| `tools/tema/` | theme background converter (PNG ⇄ PVR) and button legend translator |
| `docs/` | file formats, development guide and screenshots |

## Credits

- **Tavinho Games**: game videos, screensaver and PT-BR translation.
  [GitHub](https://github.com/Guga-Tavinho) ·
  [YouTube](https://www.youtube.com/@tavinho-games) ·
  [Instagram](https://www.instagram.com/tavinho.games)
- **[openMenu](https://github.com/mrneo240/openMenu)**: Hayden Kowalchuk (mrneo240)
  and contributors.
- **[openMenu Virtual Folder Bundle](https://github.com/DerekPascarella/openMenu-Virtual-Folder-Bundle)**:
  Derek Pascarella and team. This version starts from the bundle's code.
- **[GD MENU Card Manager](https://github.com/sonik-br/GDMENUCardManager)**:
  sonik-br and contributors.
- **[KallistiOS](https://github.com/KallistiOS/KallistiOS)**: the Dreamcast
  development base.

## Licenses

| Part | License |
|---|---|
| `openMenu/` | Modified BSD, see [openMenu/LICENSE.md](openMenu/LICENSE.md) |
| `CardManager/` | GPL-3.0, see [CardManager/LICENSE](CardManager/LICENSE) |
| `tools/` and the rest of this repository | GPL-3.0, see [LICENSE](LICENSE) |
| ffmpeg included in the `.zip` (`tools\ffmpeg`) | GPL-3.0, build 8.1.1 from [gyan.dev](https://www.gyan.dev/ffmpeg/builds/), unmodified; source code at [ffmpeg.org](https://ffmpeg.org/releases/ffmpeg-8.1.1.tar.xz) |

Changes made to each part follow that part's license. The source code of
everything in the Release `.zip` is in this repository, as the GPL requires.

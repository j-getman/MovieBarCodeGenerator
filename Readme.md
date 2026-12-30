# Movie BarCode Generator

A user friendly tool to generate movie barcodes.

More information here: [zerowidthjoiner.net/movie-barcode-generator](https://zerowidthjoiner.net/movie-barcode-generator)

![GUI](readme-images/gui.png)

## Example results

![Blade Runner 2049](readme-images/blade_runner_1000.jpg)

With the "Smooth bars" feature enabled:

![Blade Runner 2049 Smooth](readme-images/blade_runner_1000_smooth.png)

## Styles, sizes and posters

A film can be analysed once and then drawn in several styles and sizes without decoding it again.
In the window, press "Explore...": scan the video, then pick a style and a size. Move the mouse over
the preview to see the time and frame shown there.

On the command line:

    MovieBarCodeGenerator --in film.mkv --style=columns,rings --size=4k
    MovieBarCodeGenerator --in film.mkv --style=all --size=a3 --crop --skip-credits
    MovieBarCodeGenerator --in "Season 1" --poster --heading="Season 1" --size=1440p
    MovieBarCodeGenerator --in original.mkv --in remake.mkv --compare --style=smooth

| Style | What it shows |
|---|---|
| columns | the classic barcode |
| smooth | one average color per bar |
| palette | the five dominant colors of each moment, stacked by share |
| rings | time grows outwards from the center |
| spiral | time along a spiral |
| strata | time runs downwards, each line is the frame squeezed vertically |
| ridgeline | stacked traces, height is brightness |
| slitscan | the center pixel column of real frames |
| shots | one block per shot, as wide as the shot is long |
| disc | the strip wrapped clockwise from twelve o'clock, top of the frame outermost, empty center |

Palette, rings, spiral and ridgeline are interpretations; use columns or smooth for measured color.
Shot changes and credits are estimated from the sampled frames (2000 by default, `--samples`).

| Option | |
|---|---|
| `--crop` | remove black bars (off by default on the command line, on in the window) |
| `--trim-start`, `--trim-end` | seconds, m:ss or h:mm:ss |
| `--skip-credits` | try to leave out a dark introduction and the end credits |
| `--fast` | decode keyframes only; quicker on long films, but less exact |
| `--size`, `--dpi` | WIDTHxHEIGHT, 12x8in, or a preset (see `--help`) |

In Explore, "Save size" also takes a width and height of your own ("Custom"), optionally keeping the
shape: 16 to 30000 pixels a side, at most 120 megapixels. The preview has the proportions of what
will be saved. The library window offers the same.

Without any of the new options, the command line behaves as before.

Analyses are cached in `%LOCALAPPDATA%\MovieBarCodeGenerator\cache` (`--cache-dir`, `--no-cache`).
The folder can be deleted at any time.

## Gallery posters

Tick "Gallery poster" (Explore) or "Gallery posters" (Library), or use `--layout=gallery`: a print-like
sheet, white by default (`--background=black`), with the title top left, the season top right, six
color swatches from the pictures bottom left, and year, episode count and picture shape bottom right.

    MovieBarCodeGenerator --in "Season 1" --poster --layout=gallery --heading="My Show" --subtitle="Season 1" --year 2022
    MovieBarCodeGenerator --in film.mkv --layout=gallery --heading="My Film" --size=a2-portrait
    MovieBarCodeGenerator --library "D:\Media" --layout=gallery --out "D:\Posters"

A single film or episode becomes a large disc with its name and year; with `--style=disc`, several
become a grid. Strips are unlabeled unless `--labels` (the "Labels" box). Sizes: 4x5 (default, 2400x3000),
2x3, a4-portrait to a1-portrait, or your own. Long titles shrink to fit. The year is taken from the folder
or file name and left out when unknown. In the library window the year and the small line of a show can be
edited (in the corrections file: `year`, `subtitle`). Without `--year`, `--in` prints none.

The posters use Montserrat and Anton, included under the SIL Open Font Licence
([MovieBarCodeGenerator/Fonts](MovieBarCodeGenerator/Fonts)); if they cannot be loaded, installed
Windows fonts are used. No show or film logos are added.

## Canvas prints, printing, wallpapers and TVs

**Shape**, **Color** and **Layout** are chosen separately; any color goes with any shape.

"Canvas" and "Canvas Vivid" are built in colors for prints that hang on a wall: brighter and stronger than the film, fitted to how dark it is, with black kept black. "Canvas print" sets a smooth, full bleed strip in Canvas color at 40x16 in, with black bars, leading logos and end credits removed (a scene after the credits stays). The cuts are listed; "Trim logos and end credits" turns them off.

```
MovieBarCodeGenerator.exe -i "film.mkv" --canvas-print --dpi=300 --out=film.png
MovieBarCodeGenerator.exe -i "film.mkv" --shape=rings --color-preset=canvas-vivid --print=24x36in --bleed=0.125 --out=film.pdf
```

"Print..." writes PNG, 16 bit TIFF or PDF at true size, with optional bleed and a mirrored wrap margin for stretched canvas, up to 200 megapixels. The picture is drawn at the printed size. A scan holds a fixed number of frames, and the dialog says how many and offers a finer scan; a large print never holds more detail than those frames.

"Wallpaper..." (--wallpaper) writes pictures at the pixel size of common screens and phones, or of this PC's monitors, each and spanned. A quiet area for icons and black versions of the round shapes are options.

"For a TV..." (--tv) writes 4K stills and a seamless loop with your FFmpeg. Play them by copying the folder to a USB stick and opening it in the TV's media player, or add the folder to a Plex library of type "Other videos".

### Screensaver

The build puts `MovieBarCodeScreensaver.scr` next to the program. To use it, right click the file and choose **Install**, then **Settings** to pick the folder of pictures. It drifts slowly, crossfades, covers every monitor and leaves on any input. MP4 loops in the folder play too, whole, without sound. It uses no network, adds nothing to startup and writes no registry entries; its settings are a small text file in your local application data.

## Credits posters

`--layout=credits`, or the Explore layout "Credits poster": title and year, the film's picture in any shape, director, writer and cast, and a thin strip of the film as its signature.

```
MovieBarCodeGenerator.exe -i "Film (2010).mkv" --layout=credits --shape=half-disc --paper="Warm cream" --quote="..." --out=poster.png
```

Words come from `Film (2010).nfo` or `movie.nfo` beside the film (as Kodi and Jellyfin write them; only read), else title and year from the file name; type the rest ("Poster text...", or `--director`, `--writer`, `--cast="A;B"`, `--plot`, `--quote`, `--rating`). Empty fields take no room. `--art` puts a picture of yours in place of the film's shape, `--title-image` in place of the typed title. Nothing is looked up online.

## Palettes

"Palette..." (Explore and Library) or `--palette[=4..8] --palette-striking=0..100` picks the striking colors of a film or of several files, plus a ground and a light color, and saves `.png`, `.ase`, `.gpl`, `.css` and `.json`. The year in the JSON is `null` when unknown.

## Animations

"Animate..." or `--animate=unfold|compress` writes an MP4 loop of 10 to 120 seconds (`--animate-seconds`), 1080p or 4K (`--animate-size`).

- **Unfold**: a bar of the strip opens into the frame at that moment, holds, and folds back. The moments are picked from the scan (spread out, not dark, blurred or in the credits); change them with "Pick" and editing, or `--moments=0:12:30,0:47:05`.
- **Compress**: frames are squeezed one after another into the strip, or around the disc.

Frames are read from the film once and kept at modest size in the cache folder. Logos and end credits are left out unless `--keep-credits` (in the window: unless "Trim logos and end credits" is off).

## Exit codes

The newer modes (shapes, posters, printing, wallpapers, TV, library, palettes, animations) end with exit code 1 when something fails. The plain barcode behaves as it always has.

## Round shapes

Half disc runs left to right over the top, Half rings are a rainbow, Rings close up and Sweep fill the frame. "Circle..." changes how much of the circle shows, where it starts, the direction, the hole and the framing; in the preview, rings and spirals can be dragged, and the wheel zooms a filling frame.

```
--shape=disc --arc=270 --start-angle=225 --direction=ccw --hole=0
--shape=rings --framing=free --center=75,30 --zoom=2 --direction=in
```

## Films that change shape

With "Remove black bars" (`--crop`), Explore, Library, Compare and the styles first learn the few picture
shapes a film takes (a widescreen film with full-height scenes, for instance), then crop each shot to its
own. Dark frames, fades and subtitles in a bar do not switch the shape. Columns and slit scan stretch every
shot to full height; "Keep the changing shape" (`--keep-shape`) leaves those bars empty instead. A film of
one shape is analyzed as before. Scans made by earlier versions with bars removed are made again. A shape
seen only very briefly can be missed. Where it is not certain, the narrower shape is taken, so a dark scene can
lose a strip of picture rather than keep black bars.
The original barcode versions on the main window still cut one set of bars per film, and say so in the log.

## HDR films

For Explore, Library, Compare and the styles, PQ and HLG films are brought to SDR with the mobius curve,
203 nits (the reference white of ITU-R BT.2408) as white, no desaturation, and everything up to about 100
nits unchanged. The peak is the file's MaxCLL, else the mastering display's, else 1000 nits. "HDR
brightness" in the Color window (`--hdr-white`, 100 to 400, lower is brighter) is for films that still look
off. "Hable (older, darker)" (`--tonemap=hable`) gives the earlier result. A change needs a new scan.
Files with BT.2020 colors but no PQ or HLG curve are treated as before. Dolby Vision profile 5 has no
HDR10 picture underneath and comes out in wrong colors; a warning says so.

The original barcode versions on the main window still use the older HDR filter, whatever is set here.

## Comparing two copies

"Compare with..." in Explore (after a scan) takes a second video, scans both with black bars removed and
shows their strips one above the other, by proportion or on one time scale, in any style, without color
adjustments. Below are average lightness, contrast, saturation and warmth, the black level, and what each
file says about matrix, primaries, transfer, range, bit depth and HDR. Missing or differing tags are
listed, and black levels about 16 apart are flagged as a likely range mix-up. These are hints, not proof:
two masters of a film can differ on purpose, and an HDR copy is tone mapped first. "Copy text" copies it all.

### Matching an HDR copy to an SDR copy

When one of the two compared copies is HDR, "Match A to B" fits its HDR brightness and a saturation value to the other copy, using the scenes found in both, and shows the numbers before and after. It can be saved for that film (Explore uses it at the next scan) or as a color preset. Nothing changes unless you save.

## Color

`--colour` is accepted as another spelling of `--color`.

"Color..." in Explore, or `--color` on the command line. Nothing changes until something is set: the
defaults give the same files as before. Settings apply to the styles and posters drawn from a scan, not to
the standard and legacy versions of the main window, and need no new scan.

| Setting | `--color` name | |
|---|---|---|
| Exposure | `exposure` | -5 to 5 stops, in linear light |
| Temperature, tint | `temperature`, `tint` | -100 to 100; white balance style gains. Relative, not Kelvin. Positive is warmer, magenta |
| Contrast, black and white point | `contrast`, `black`, `white` | -100 to 100, on OKLab lightness |
| Saturation, vibrance | `saturation`, `vibrance` | -100 to 100, on OKLab chroma; vibrance lifts muted colors most |
| Color from | `from` | `average`, `vivid`, `dominant`, `median`; Smooth and Shots only |
| Mix colors in | `mix` | `linear` (default), `srgb` (as older tools, darker), `oklab`; no effect on palette and slit scan |
| Output space, depth | `space`, `depth` | `srgb`, `p3`, `adobergb`; `8` or `16` |

Colors that do not fit the output space lose chroma at the same hue and lightness; channels are not
clipped one by one. Presets are saved by name from the window (in
`%LOCALAPPDATA%\MovieBarCodeGenerator\color-presets.txt`), chosen in the Library window, or given as
`--color="My look"`.

    MovieBarCodeGenerator --in film.mkv --style=smooth --color=vibrance=25,space=p3 --out film.png
    MovieBarCodeGenerator --in film.mkv --color=space=adobergb,depth=16 --out film.tif

With color settings, files carry an ICC profile (built in the program). PNG is 8 or 16 bit, TIFF is
always 16 bit. What "16 bit" holds:

- Averages of the columns, smooth, rings, spiral, disc, ridgeline and shots styles keep their precision
  (the scan stores 16 bit linear averages of 8 bit frames).
- Slit scan, palette and strata, the vivid, dominant and median choices, and sRGB or OKLab mixing come from
  stored 8 bit pictures. sRGB and OKLab mixing also use the thumbnails, so strips have less vertical detail.
- Posters keep 16 bit inside their pictures (gallery layout; text and paper are 8 bit). The dark
  `--poster`, season sheets and `--compare` are 8 bit inside a 16 bit file.

**Wide gamut.** Frames are decoded to 8 bit RGB treated as sRGB / BT.709, so a Display P3 or Adobe RGB
file holds no extra color from the film; only the adjustments can reach beyond sRGB. HDR films are tone
mapped to BT.709 first. Primaries of SDR films in BT.2020 are not converted. Previews are shown in sRGB.

### Source (needs a new scan)

FFmpeg follows the color matrix and range tagged in a file. For wrongly tagged or untagged ones:
`--source-matrix bt601|bt709|bt2020` and `--source-range limited|full`. For HDR: `--tonemap
mobius|hable|reinhard|bt2390`, `--peak` and `--hdr-white` (nits). BT.2390 needs an FFmpeg with libplacebo and a graphics
device, and is offered in the window only if the filter exists. These are part of the cache key. In the
window they are in Explore's Color panel; the Library window always uses the file's own tags.

## Library mode: whole shows and film series

Press "Library..." in the window, or:

    MovieBarCodeGenerator --library "D:\Media" --plan
    MovieBarCodeGenerator --library "D:\Media" --out "D:\Barcodes" --crop --skip-credits

`--plan` only shows what was found and writes a corrections file. It decodes nothing.

It reads the usual Plex and Jellyfin layouts:

    Show (Year)/Season 01/Show - S01E02 - Title.mkv     (also S01E01-E02, 1x02, "02 - Title.mkv")
    Show (Year)/Season 00/...                           specials
    Film (Year)/Film (Year).mkv
    Some Collection/Film (Year)/Film (Year).mkv         a film series
    Any folder/clip 2.mp4, clip 10.mp4                  sorted naturally

Samples, trailers, extras and second copies are listed but skipped. The largest copy is kept
(`--prefer smallest`, or a word such as `--prefer 1080p`).

It makes a strip per episode or film, a sheet per season, a poster per show grouped by season,
and a poster per film series. A show with one season gets only the season sheet, as a poster of the
show would repeat it. In the gallery layout it also makes a disc poster per episode or film and a page
of discs per season. `--make strips,seasons,shows,series,singles,discs` chooses, `--widths runtime`
makes strips as long as their film, and `--style`, `--size` and `--dpi` work as usual.
`--trim-start` and `--trim-end` leave the same credits out of every file; the corrections file can
set them per show (`skip-start`, `skip-end`). `--skip-credits` guesses per file instead, and can
be wrong on very dark programmes.

Nothing is written, renamed or deleted in the media folder, and an output folder inside it is
refused. Corrections and analyses live in the cache folder. A second run only reads new or changed
files, so an interrupted run can simply be started again. A moved library is recognised by file
name, size and date. Images are redrawn when what they show has changed; an image you edited is
kept unless you give `--overwrite`.

### Repeated openings and credits

`--remove-repeats` ("Remove repeated openings and credits", off by default) compares the episodes of
each season and leaves out stretches of 20 to 200 seconds that recur in at least two others, wherever
they fall: after a cold open, at the start, or at the end. Recaps made of short clips, repeated shots and
still title cards are kept. An opening broken by a short card of its own is joined up when the other
episodes run straight through it. Black lettering near the end of an episode is cut with the credits, to
the end of the file, but a picture after it (a scene after the credits) stays; a few seconds of logo before
an opening at the start go too. A long, very dark scene that runs into the end credits would be taken with
them: check the list. With only two episodes, 40 seconds are asked. Every cut is listed with its
times. To keep an episode whole, tick "Keep them in the selection" or add `cuts = no` to it in the
corrections file. `--trim-start`, `--trim-end` and `--skip-credits` still apply. It works from the sampled
frames, so a cut can be out by a few seconds, and an opening that changes its pictures every time is not found.

The library window shows the selected episode, season or show in the chosen style and layout, drawn from
what has been scanned before; it never reads a film for the preview.

### Over a network share

UNC paths work: `--library "\\tower\media\TV"`. Every file is read in full, so the network sets the
speed; `--jobs 1` is kinder to a slow share or a spinning disk, and `--low-priority` suits overnight
runs. A file that cannot be read is reported at the end and the run goes on. FFmpeg is stopped if
it returns nothing for 10 minutes. For paths over 260 characters, enable long paths in Windows.

## About the code

This tool is mostly a wrapper around [FFmpeg](http://ffmpeg.org/).

A copy of ffmpeg.exe must be placed next to the main executable for it to work.

All the code in this repository is released under the GPL license. see [License.txt](License.txt) for more information.

The code has been written relatively quickly (a few hours), but should be of acceptable quality.

There might be buggy corner cases though.

For the old legacy version based on DirectShow and released in 2011, [see here](https://github.com/mlaily/MovieBarCodeGenerator-Legacy).

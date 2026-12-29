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
| smooth | one average colour per bar |
| palette | the five dominant colours of each moment, stacked by share |
| rings | time grows outwards from the centre |
| spiral | time along a spiral |
| strata | time runs downwards, each line is the frame squeezed vertically |
| ridgeline | stacked traces, height is brightness |
| slitscan | the centre pixel column of real frames |
| shots | one block per shot, as wide as the shot is long |

Palette, rings, spiral and ridgeline are interpretations; use columns or smooth for measured colour.
Shot changes and credits are estimated from the sampled frames (2000 by default, `--samples`).

| Option | |
|---|---|
| `--crop` | remove black bars (off by default on the command line, on in the window) |
| `--trim-start`, `--trim-end` | seconds, m:ss or h:mm:ss |
| `--skip-credits` | try to leave out a dark introduction and the end credits |
| `--fast` | decode keyframes only; quicker on long films, but less exact |
| `--size`, `--dpi` | WIDTHxHEIGHT, 12x8in, or a preset (see `--help`) |

Without any of the new options, the command line behaves as before.

Analyses are cached in `%LOCALAPPDATA%\MovieBarCodeGenerator\cache` (`--cache-dir`, `--no-cache`).
The folder can be deleted at any time.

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
and a poster per film series. `--make strips,seasons,shows,series` chooses, `--widths runtime`
makes strips as long as their film, and `--style`, `--size` and `--dpi` work as usual.
`--trim-start` and `--trim-end` leave the same credits out of every file; the corrections file can
set them per show (`skip-start`, `skip-end`). `--skip-credits` guesses per file instead, and can
be wrong on very dark programmes.

Nothing is written, renamed or deleted in the media folder, and an output folder inside it is
refused. Corrections and analyses live in the cache folder. A second run only reads new or changed
files, so an interrupted run can simply be started again. A moved library is recognised by file
name, size and date. Images are redrawn when what they show has changed; an image you edited is
kept unless you give `--overwrite`.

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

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

## About the code

This tool is mostly a wrapper around [FFmpeg](http://ffmpeg.org/).

A copy of ffmpeg.exe must be placed next to the main executable for it to work.

All the code in this repository is released under the GPL license. see [License.txt](License.txt) for more information.

The code has been written relatively quickly (a few hours), but should be of acceptable quality.

There might be buggy corner cases though.

For the old legacy version based on DirectShow and released in 2011, [see here](https://github.com/mlaily/MovieBarCodeGenerator-Legacy).

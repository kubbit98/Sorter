# sorter app
[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)](https://www.gnu.org/licenses/gpl-3.0)

## Description

This app is a simple web program which is aimed at simplifying the process of sorting various files via simple control panel. Additional features of the sorter app is generation of thumbnails of photos, so that their loading during sorting is much faster than the classic several MB files, and simultaneous support for multiple sessions which do not collide with each other.

Ready-to-run packages are available for Windows (x64) and Linux (x64). macOS isn't packaged, because the app has to be compiled on macOS itself for Apple reasons (https://github.com/dotnet/runtime/issues/49091) and I don't have a Mac to test it. It can be built from source there (see [Building from source](#building-from-source)); HEIC support is included for macOS too, but it hasn't been tested there.

The application supports keyboard shortcuts. Once the application is initialized, the a-z and 0-9 keys can be dynamically assigned to a folder in the settings, the spacebar opens or closes the photo zoom mode, the right and left arrows go forward and backward, and the F2 function key focuses the field to rename a file (you can then exit with ESC, or save with Enter).

Photos with a wrong orientation can be rotated by 90 degrees with the buttons under Back and Next. The change is saved in the file right away, whether it's moved afterwards or not, and its modification date is kept. JPEG photos only get their EXIF orientation changed, so they don't lose any quality; PNG, BMP, TIFF, GIF and lossless WebP files are saved again with rotated pixels and the same compression, which is lossless too, though the file size can change a little. HEIC/HEIF, AVIF, lossy WebP, JPEG-compressed TIFF, photos with more than 8 bits per color, animations and RAW files can't be rotated, they would lose quality or can't be saved. Before rotating, the app asks whether to go on and recommends trying it on copies of a few photos first; once the risk is accepted, it doesn't ask again until the browser tab is closed.

The bottom left corner shows details of the current file: its size and modification date, the resolution of photos and videos, the length of videos and recordings, and, when the file has them, the date taken, the camera and lens, the exposure and the GPS location. The location links to OpenStreetMap; nothing is sent anywhere unless you click it.

## Supported media types
- Photos: jpg, jpeg, jfif, jpe, png, gif, webp, apng, avif, bmp, heic, heif, hif and svg. HEIC/HEIF and BMP are converted for display (to JPG and PNG), because browsers can't show HEIF and only some BMP variants. Thumbnails and conversions are made with [ImageMagick](https://imagemagick.org) (through Magick.NET), restricted to these formats.
- Videos: mp4, m4v, mov, qt and webm
- Audio recordings: mp3, wav, ogg, oga, m4a, m4b and m4r
- Text documents: txt, csv, log, md, html, js, css
- PDF documents

Other files are listed too and can be sorted, they just aren't previewed.

## Presentation
You can watch the presentation here:

[![Watch the presentation](https://img.youtube.com/vi/D4gXkqrmgU8/hqdefault.jpg)](https://youtu.be/D4gXkqrmgU8)

## Installation

To run the application, simply download the latest version appropriate for your operating system from the [releases](https://github.com/kubbit98/Sorter/releases), extract it and run `Sorter` (`Sorter.exe` on Windows). Nothing else needs to be installed.

### Building from source

Building requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0):

```
cd src/Sorter
dotnet run
```

## Configuration

The basic and most important configuration is done inside the application, it is persistent and saved in the config.json and keybinds.json files next to the application.

### File filter

The file filter is optional. Without conditions all files from the source are listed, conditions narrow the list down. Each condition checks the extension or the full file name (with the extension, without the folder) against a list of patterns:

- `*` matches any characters, `?` one character, case is ignored, e.g. `*test*` or `IMG_*.jpg`.
- The extension `.` means files without an extension.
- AND is evaluated before OR. Conditions joined with AND form a group, and a file is listed when all conditions in at least one group are met.

For example, `Extension is none of txt` OR `Name matches any of README*` lists everything except text files, but keeps the README files.

A condition can also check the date taken or the modification date. It is before, on or after, or between the typed dates, given as `2026-07-14`, `2026-07-14 18:30` or `2026-07-14 18:30:15` in local time:

- A value covers the whole day, minute or second it names, so `Date taken is between 2026-07-01 and 2026-07-14` includes 14 July and `is before 2026-07-14` excludes it.
- The date taken is found as in the "Date taken" file order (see below), so files without it use the modification date.
- Date conditions open every file, which makes the scan of a large source noticeably slower. Placing a name or extension condition before them in the same group helps, the dates of files that already failed it aren't read.

In config.json the filter is stored as `FilterConditions`, which can also be edited by hand:

```json
"FilterConditions": [
  { "Join": "And", "Field": "Extension", "Operator": "MatchesNone", "Values": ["txt"] },
  { "Join": "Or", "Field": "Name", "Operator": "MatchesAny", "Values": ["README*"] },
  { "Join": "And", "Field": "DateTaken", "Operator": "Between", "Values": ["2026-07-01", "2026-07-14 18:30"] }
]
```

`Join` connects a condition with the previous one and is ignored for the first condition. `Field` is one of `Extension`, `Name`, `DateTaken` or `Modified`. The text fields take `MatchesAny` or `MatchesNone`, the dates `Before`, `From` (on or after) or `Between` with two values. A date condition with another operator or with invalid dates is never met. Older versions used `UseWhiteListInsteadOfBlackList`, `WhiteList` and `BlackList` instead. These are still read when `FilterConditions` is missing or empty, and the next save from the configuration dialog replaces them with the equivalent condition.

### File order

By default the files are shown folder by folder: first the files of a folder ordered by name, then its subfolders. "Different file order" in the configuration lets you sort the files by name, date taken, creation date, modification date or size, ascending or descending:

- With "Keep files grouped by folder" the folders keep the default order and only the files inside each of them are sorted.
- Without it, all files are sorted together regardless of their folder.

Files with equal values keep the default order, and files whose date or size can't be read are shown last. On file systems that don't record the creation date, the operating system reports another date instead, usually the modification date.

The date taken comes from the first source that has it:

1. EXIF `DateTimeOriginal`, otherwise `DateTimeDigitized`, written by cameras and phones.
2. XMP `exif:DateTimeOriginal`, `photoshop:DateCreated` or `xmp:CreateDate`, e.g. after editing in Lightroom or Photoshop.
3. For MP4 and MOV videos, the Apple creation date, otherwise the creation time in the movie header.
4. A date in the file name, e.g. `IMG_20231014_153012.jpg`, `PXL_20231014_153012345.mp4` or `IMG-20231014-WA0003.jpg`.
5. The modification date.

Dates are compared as the local time where the photo was taken. Dates stored only in UTC (most videos, the modification date) are converted to the computer's time zone. Reading the metadata opens every file, so scanning a large source takes longer. The same explanation is shown under the question mark next to the option.

In config.json the order is stored as `FileOrder`. `SortBy` is one of `Default`, `Name`, `CaptureTime` (date taken), `CreationTime`, `ModificationTime` or `Size`:

```json
"FileOrder": { "SortBy": "ModificationTime", "Descending": true, "GroupByFolder": false }
```

### Advanced settings

The "Advanced settings" section at the bottom of the configuration dialog sets the thumbnail size: the longer side of the thumbnails in pixels, 850 by default, from 200 to 10000. Photos smaller than this size are shown as they are.

**Increasing this value lowers the performance of the app**: larger thumbnails take longer to create, take more space in the temp folder and load slower, which is most noticeable with several sessions at once or over the network. It can be useful when judging RAW photos, where a small thumbnail isn't enough to tell whether the photo is sharp. The new size applies to thumbnails created after saving.

In config.json it's stored as `ThumbnailMaxSize`, values outside the allowed range are clamped:

```json
"ThumbnailMaxSize": 2000
```

## Advanced configuration
You can look at some deeper settings in [appsettings.json](https://github.com/kubbit98/Sorter/blob/master/src/Sorter/appsettings.json) file:
- Logging

  (object)

  Settings of logging in console, the default show some information about the operation of the server itself, but also information about moved files or problems with the application. For more information, see the official documentation https://learn.microsoft.com/en-us/aspnet/core/fundamentals/logging/
- Kestrel
 
  (object) 

  Settings of kestrel web server, the settings are many and there is no reason for me to list them all, some of them can be found in the [link below](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/endpoints)
  - Endpoints.Http.Url

    (string) Default: http://localhost:5000
 
    By default, the application starts in http mode and is only accessible as localhost, you can change this for example to "http://0.0.0.0:5005" to make the application available on the local network on port 5005.
- Password:

  (string) Default: "" (empty)
 
  The application can be run on a local network (see Kestrel settings above), by this we may want to hide some of the configuration from unauthorized people. After entering the password in this file, the behavior of the program will change a bit:
  - Entering the configuration will require a password.
  - Resetting and shutting down the application (before reaching the final screen) will require a password.
  - In the application's configuration, it will be possible to choose whether users without the specified password will be able to rename files.
- TempPath

  (string/path) Default: "Temp"

  The application speeds up loading of photos with thumbnails generated moments before a file is shown, so the browser gets tiny files instead of full multi-megabyte images. Thumbnails and converted images (HEIC, BMP, RAW and the like) are saved in the folder indicated in the above parameter, by default it creates a Temp folder in the application folder. For example, you can set it to "c:\users\tempFiles". **Everything inside this folder is deleted every time the application starts**, so never point it at a folder containing anything else. If you don't know if you need to change it, you probably shouldn't change it.

## Roadmap

This is an early version of the project. Therefore, some unknowns changes are expected. I intend to improve the interface, make it comfortable in use, increase the number of supported files and I want to make sure that the program works on multiple platforms.

## Contributing

Pull requests are welcome. For major changes, please open an issue first to discuss what you would like to change.

The app lives in `src/Sorter`, automated tests (xUnit) in `tests/Sorter.Tests`. Run them with `dotnet test tests/Sorter.Tests`, they also run in CI on Ubuntu and Windows for every pull request.

### UI tests

`tests/Sorter.UiTests` drives the app in Chromium with Playwright. Every test starts its own instance of the app on a free port, in a temporary folder with its own `config.json` and a few generated sample files, so the configuration and files of your own instance are never touched. The first run downloads Chromium for Playwright. The UI tests don't run in CI.

```
dotnet test tests/Sorter.UiTests                  # without a window
HEADED=1 dotnet test tests/Sorter.UiTests         # watch the tests in a browser window
HEADED=1 SLOWMO=1000 dotnet test tests/Sorter.UiTests --filter RotationTests
```

With `HEADED=1` the browser window is shown, every action waits 400 ms (`SLOWMO` sets another delay in milliseconds) and every clicked element is outlined. Tests run one at a time.

VS Code's Test Explorer runs the tests with `tests/Sorter.UiTests/headed.runsettings` (set in `.vscode/settings.json`), so the UI tests started there show the browser window; `SLOWMO` and `TRACE` can be turned on in that file.

Each test is recorded. When it fails, its trace and the app's log are saved in `tests/Sorter.UiTests/TestResults/traces`; with `TRACE=1` the traces of passed tests are kept too. A trace shows every step of the test with snapshots of the page before and after it, the browser console and the network requests. Open the newest one, or a given one, with:

```
dotnet run tests/show-trace.cs
dotnet run tests/show-trace.cs -- tests/Sorter.UiTests/TestResults/traces/RotationTests.Video_HidesTheRotateButtonsWithoutMovingTheFolders.zip
```

The app takes `--OpenBrowser=false` (or `"OpenBrowser": false` in `appsettings.json`) to start without opening a browser, the UI tests use it.

### Test files

`src/Sorter/TestFolder/generate_test_files.py` prepares a manual test environment: it fills `src/Sorter/TestFolder/src` with sample files of every supported type (including edge cases like broken files or special characters in names, and photos and videos with sample camera, exposure and GPS metadata for checking the file details) and recreates empty destination folders `src/Sorter/TestFolder/dst/A`–`E`. It requires Python with `pillow` and `pillow-heif`, and `ffmpeg` (LibreOffice is optional).

```
pip install pillow pillow-heif
python src/Sorter/TestFolder/generate_test_files.py --clean
```

Then, when running in the Development environment, use "Load default config for testing" in the configuration dialog to point the app at these folders.

### Releasing

Releases are built by GitHub Actions. The version comes only from the git tag, local builds are versioned `0.0.0-dev`.

```
git tag v0.13.0-beta
git push origin v0.13.0-beta
```

The workflow builds and tests the app, publishes the Windows and Linux packages using the profiles in `src/Sorter/Properties/PublishProfiles` and creates a draft release with generated notes. Review the notes and publish the draft. The same packages can be built locally with `dotnet publish src/Sorter/Sorter.csproj -c Release -p:PublishProfile=win-x64` (or `linux-x64`).

## License

[GPL-3.0](https://choosealicense.com/licenses/gpl-3.0/)

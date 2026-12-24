# Building ModHub

## Requirements

- Windows with **Peglin** installed (the build references the game's own DLLs, which can't be shared in this repo).
- **BepInEx 5** installed in the game folder ([BepInExPack_Peglin](https://thunderstore.io/c/peglin/p/BepInEx/BepInExPack_Peglin/)).
- **.NET 8 SDK** (`winget install Microsoft.DotNet.SDK.8`).

The project expects the game at the default Steam location,
`C:\Program Files (x86)\Steam\steamapps\common\Peglin`. If yours is elsewhere, add `-p:GamePath="D:\Games\Peglin"`
to the build commands (or `-GamePath` to `pack.ps1`).

## Build

```
dotnet build ModHub.csproj -c Release
```

This builds the startup patcher too, and copies both DLLs into the game: the plugin to `BepInEx\plugins\ModHub\`
and the patcher to `BepInEx\patchers\ModHub\`. Restart Peglin after building.

## Tests

```
dotnet test tests/ModHub.Tests.csproj
```

Everything that decides what to download, where files go and how changes are applied or undone lives in `src/Core` with no
Unity references, so it's tested without the game, using real files in a temporary folder.

## Package

```
powershell -ExecutionPolicy Bypass -File pack.ps1
```

Checks the versions agree, runs the tests, builds Release and writes `dist\PierreMarais-ModHub-<version>.zip`.

## How a change is made

BepInEx can't unload or replace a mod while it's running. The Mods screen downloads into
`BepInEx\ModHub\staged` and writes the file moves each change needs to `pending.txt`. At the next launch the
patcher makes those moves before BepInEx loads any mod, recording each one so an interrupted launch carries on where it
stopped. A move that Windows briefly blocks is retried; if it still fails, that mod's earlier moves are undone. The outcome goes to `result.txt` for the Mods screen.

## The screen's look

The art and font are borrowed from the running game (`src/Ui.cs` lists the sprites by name), so no game files are in this
repo or the package. If a sprite can't be found, that piece is a plain colour and the log says which one is missing.

## Project layout

| Path | What's there |
|---|---|
| `src/UpdateNotice.cs` | "Updates available" on the main menu. Build with `-p:DefineConstants=PREVIEW_NOTICE` to always show it, and again without before releasing |
| `src/ScreenshotTour.cs` | Takes the pictures for the mod's page when built with `-p:DefineConstants=SCREENSHOTS`. Build again without before releasing |
| `src/Core/PackageIndex.cs` | Reads Thunderstore's package list |
| `src/Core/Catalogue.cs` | Which packages Browse shows, and in what order |
| `src/Core/VersionNumber.cs` | Comparing versions |
| `src/Core/ModScanner.cs` | Finds the mods on disk and reads their details without loading them |
| `src/Core/InstalledMod.cs` | Matches installed mods to Thunderstore, and to the mods they need |
| `src/Core/ChangePlanner.cs` | Dependencies to download, and the file moves for each kind of change |
| `src/Core/ZipLayout.cs` | Where a package's files go, and which packages are refused |
| `src/Core/GameCheck.cs` | Checks a mod's code against the installed game |
| `src/Core/InstalledList.cs` | The Installed list's sections, and searching |
| `src/Core/Names.cs` | How mods and authors are written |
| `src/Core/Markdown.cs` | Turns readmes and changelogs into plain text |
| `src/Core/UninstallSteps.cs` | Finds a readme's uninstall steps |
| `src/Core/ChangelogTitles.cs` | Dates and "you have this one" on changelog headings |
| `src/Core/RestartScript.cs` | What waits for Peglin to close and opens it again |
| `src/Core/PaperMap.cs` | Making the parchment any size without stretching it |
| `src/Core/Motion.cs` | How movement is timed |
| `src/Core/BulkChange.cs` | Which mods "Enable all", "Disable all" and "Remove all" change |
| `src/Core/Paging.cs` | Scrolling through long text with a controller |
| `src/Core/Flame.cs` | The flicker of the main menu's "Updates available" button |
| `src/Core/RowText.cs` | Spacing a row's text to match its icon |
| `src/Core/PageLink.cs` | A page's links: which can be clicked, and which are to another mod |
| `src/Core/PictureFile.cs`, `src/Core/Gif.cs` | A page's pictures: allowed addresses, file types, and playing GIFs |
| `src/Core/SettingRules.cs` | Which control each kind of setting gets, reading typed numbers, and the size of - and + steps |
| `src/Core/PngSize.cs` | Checks an icon's size before it's unpacked |
| `src/Core/PendingChanges.cs` | The list of waiting changes, and applying it safely |
| `src/Plugin.cs` | Entry point and config |
| `src/MenuButton.cs` | The Mods entry on the main menu |
| `src/ModService.cs` | Downloads, unpacking and the changes made this session |
| `src/ModPages.cs` | Descriptions, changelogs and icons |
| `src/Restarter.cs` | The Restart button |
| `src/ModsScreen.cs` | Opening, layout and what each button does |
| `src/ModsScreen.List.cs` | The rows and the opened row |
| `src/ModSettings.cs` | Reading and saving mods' BepInEx settings |
| `src/ModsScreen.Settings.cs`, `src/SettingControls.cs` | The Settings page and its controls |
| `src/Picture.cs` | A picture on screen, still or moving |
| `src/TextStop.cs` | Text that keys and controllers can stop at and scroll through |
| `src/ModsScreen.Motion.cs` | Lists sliding, rows opening, pop-ups appearing |
| `src/ModsScreen.Input.cs` | Pop-ups, keyboard and controller |
| `src/Ui.cs` | Panels, text and buttons in the game's style |
| `patcher/` | The startup patcher |
| `tests/` | xUnit tests for `src/Core` |

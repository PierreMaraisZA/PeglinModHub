# PeglinModHub

## Installation

1. Download [BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip) and unzip it into your Peglin folder, so `winhttp.dll` is next to `Peglin.exe`. To find the folder, right-click Peglin in Steam and choose **Manage > Browse local files**. Skip this step if you already use Peglin mods.
2. Download the PeglinModHub zip from the [latest release](https://github.com/PierreMaraisZA/PeglinModHub/releases/latest).
3. Open the zip and copy its `plugins` and `patchers` folders into `Peglin/BepInEx`.
4. Start Peglin and choose **Mods** on the main menu.

## What it does

Get mods without leaving Peglin. A **Mods** entry on the main menu opens a screen where you can browse every mod that suits your version of the game, install it, keep it up to date, and switch any mod on or off.

![Mods on Peglin's main menu](https://raw.githubusercontent.com/PierreMaraisZA/PeglinModHub/main/media/0-menu.png)

## Features

- **Your mods in one list.** Each shows its version, release date, description and author. Mods with an update come first, and mods your version of Peglin can't run come last.

  ![Your installed mods, each with its own on and off button](https://raw.githubusercontent.com/PierreMaraisZA/PeglinModHub/main/media/1-installed.png)

- **Click a mod to open it.** It moves to the top of the list. See its full description with pictures and moving GIFs, read its changelog, and check its downloads, size, when you got it and which mods it needs. Links to other mods open them right in the list, and Ko-fi links open in your browser.

  ![An opened mod, with its description and pictures](https://raw.githubusercontent.com/PierreMaraisZA/PeglinModHub/main/media/2-about.png)

  ![The same mod's changelog](https://raw.githubusercontent.com/PierreMaraisZA/PeglinModHub/main/media/3-changelog.png)

- **Local mods.** Mods on your computer that aren't in the online list have their own section, so you can turn them on and off too. The list is never shared.
- **Browse.** Peglin mods made by the community, sorted by latest release, most popular or name, with or without the ones you already have. Mods last updated before Peglin 2.0.3 are left out, and so are general tools that aren't made for Peglin.

  ![Browsing mods for Peglin from inside the game](https://raw.githubusercontent.com/PierreMaraisZA/PeglinModHub/main/media/5-browse.png)

- **See updates from the main menu.** When a mod has a new version, **Updates available** flickers beside **Mods**. Click it to see what's new.

  ![Updates available beside Mods on the main menu](https://raw.githubusercontent.com/PierreMaraisZA/PeglinModHub/main/media/8-update-notice.png)

- **Updates itself.** PeglinModHub is in the list too, and updates like any other mod, straight from its GitHub page.
- **Install and update.** Update one mod or all of them. Anything else a mod needs comes with it, and its code is checked against your copy of Peglin first.

  ![A mod with an update ready, and the Update all button](https://raw.githubusercontent.com/PierreMaraisZA/PeglinModHub/main/media/9-updates.png)

- **Turn off or delete.** Works for any mod except PeglinModHub itself, however it was installed. You're shown the mod's own uninstall steps if it has any, and warned if another mod needs it or you have a run in progress. Everything under the Installed heading can also be enabled, disabled or removed at once.
- **Change settings.** Open a mod and choose **Settings** to switch things on and off, change numbers, pick from a list or type. Everything is saved straight away, and can be reset one at a time or all together.

  ![Changing a mod's settings from the Mods screen](https://raw.githubusercontent.com/PierreMaraisZA/PeglinModHub/main/media/4-settings.png)

- **Restart from the screen.** Changes are made when Peglin restarts, and the Restart button does that for you. Until then any change can be undone.

  ![A change waiting for a restart, with buttons to undo it or restart](https://raw.githubusercontent.com/PierreMaraisZA/PeglinModHub/main/media/10-restart.png)

- **Help built in.** The **?** button explains what happens when you install, turn off or delete a mod.
- **Mouse, keyboard or controller.** On a controller, Cancel closes an opened mod and then the screen, and Up from the top goes straight to the buttons at the bottom. Searching needs a mouse and keyboard, and typing a setting needs a keyboard.

## Settings

In `BepInEx/config/PeglinModHub.cfg`:

| Setting | Default | What it does |
|---|---|---|
| `CheckForUpdates` | true | Looks for updates when the main menu opens. When off, that waits until you open the Mods screen |
| `CompatibleSince` | 2026-03-19 | Browse leaves out mods last updated before this date |

## Compatibility

- Built for **Peglin v2.0.20**. On other versions the mod writes a warning to the log.
- Requires [BepInEx 5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6).
- If you start Peglin from a mod manager, the Mods screen lists your mods, but changes are made in your mod manager.

## Good to know

- **Mods run their own code on your computer.** Players make them, so only install ones you trust.
- **It goes online when the main menu opens,** to look for updates, and while you use the Mods screen. It only contacts the community mod site its list comes from, and GitHub for its own updates and the pictures on a mod's page. `CheckForUpdates` turns the main menu check off. Nothing about you or your game is sent, and nothing is installed or updated without asking.
- **The compatibility check can't promise a mod works.** It finds code that refers to missing parts of Peglin, but not every kind of problem.
- **Mods you added by hand are never erased.** Deleting one moves it to `BepInEx/PeglinModHub/replaced`, and updating one keeps your old copy. The same goes for a mod you downloaded if files in its folder were added or changed. Settings in `BepInEx/config` are always kept.
- **Some mods only notice a changed setting after a restart.** That's up to each mod. The first time you change a mod's settings after starting Peglin, the old ones are copied to `BepInEx/PeglinModHub/settings`.
- **Shortcut keys aren't on the Settings page.** With [PeglinKeybinds](https://github.com/PierreMaraisZA/PeglinKeybinds), other mods' keys are in Options > Controls. BepInEx's own settings and those of startup-only mods aren't shown either.
- **Finish your run first.** Turning off a mod that adds characters, orbs or relics can break a run that uses them. You're warned if you have a run in progress.
- **On Linux and the Steam Deck** the Restart button only closes Peglin, so open it again yourself.
- **Some mods need two restarts** after installing. The Mods screen tells you when.
- **If Peglin won't start after adding a mod,** open `Peglin/BepInEx/plugins` and delete that mod's folder, or add `.old` to the end of its DLL's name to switch it off. If it has a folder in `Peglin/BepInEx/patchers` too, do the same there.

## Some of my other mods

- [PeglinBalatroScore](https://github.com/PierreMaraisZA/PeglinBalatroScore) — a Balatro-style pegs × damage score, with flames and a bomb chest.
- [PeglinEggAutoDiscard](https://github.com/PierreMaraisZA/PeglinEggAutoDiscard) — spend a discard on the Egg automatically, so you never shoot it by accident.
- [PeglinEnemyIntents](https://github.com/PierreMaraisZA/PeglinEnemyIntents) — see every enemy's next move above its head.
- [PeglinFonts](https://github.com/PierreMaraisZA/PeglinFonts) — change the font of every text in the game.
- [PeglinKeybinds](https://github.com/PierreMaraisZA/PeglinKeybinds) — rebind keyboard and controller controls from inside the game.
- [PeglinMaxSpeed](https://github.com/PierreMaraisZA/PeglinMaxSpeed) — play at up to 15× speed without physics bugs.
- [PeglinOrbOrder](https://github.com/PierreMaraisZA/PeglinOrbOrder) — draw support orbs earlier in your sack more often.
- [PeglinQuickRestart](https://github.com/PierreMaraisZA/PeglinQuickRestart) — hold a button to restart your run.
- [PeglinRelicRerolls](https://github.com/PierreMaraisZA/PeglinRelicRerolls) — reroll the relics you're offered.

[Check out all my Peglin mods](https://github.com/PierreMaraisZA?tab=repositories)

### [Please consider buying me a coffee ☕](https://ko-fi.com/pierremarais)


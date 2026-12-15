# Contributing Guidelines

A big welcome and thank you for considering contributing to open source projects! It’s people like you that make it a reality for users in our community.

Reading and following these guidelines will help us make the contribution process easy and effective for everyone involved. It also communicates that you agree to respect the time of the developers managing and developing these open source projects. In return, we will reciprocate that respect by addressing your issue, assessing changes, and helping you finalize your pull requests.

## Quicklinks

- [Contributing Guidelines](#contributing-guidelines)
  - [Quicklinks](#quicklinks)
  - [Getting Started](#getting-started)
    - [Issues](#issues)
    - [Pull Requests](#pull-requests)
  - [Development](#development)
    - [Building](#building)
    - [Continuous integration](#continuous-integration)
    - [Project layout](#project-layout)
    - [Changing the script](#changing-the-script)
    - [Changing the version](#changing-the-version)
    - [Adding a language](#adding-a-language)
    - [Adding a known app](#adding-a-known-app)
    - [Adding a built-in holiday add-on](#adding-a-built-in-holiday-add-on)
    - [Hidden preview options](#hidden-preview-options)
    - [The icon: tools/make-icon.ps1](#the-icon-toolsmake-iconps1)

## Getting Started

Contributions are made to this repo via Issues and Pull Requests (PRs). A few general guidelines that cover both:

- Search for existing Issues and PRs before creating your own.
- We work hard to makes sure issues are handled in a timely manner but, depending on the impact, it could take a while to investigate the root cause. A friendly ping in the comment thread to the submitter or a contributor can help draw attention if your issue is blocking.
- If you've never contributed before, see [How to Contribute to Open Source](https://opensource.guide/how-to-contribute/) for resources and tips on how to get started.

### Issues

Issues should be used to report problems, request a new feature, or to discuss potential changes before a PR is created. When you create a new Issue, a template will be loaded that will guide you through collecting and providing the information we need to investigate.

If you find an Issue that addresses the problem you're having, please add your own reproduction information to the existing issue rather than creating a new one. Adding a [reaction](https://github.blog/2016-03-10-add-reactions-to-pull-requests-issues-and-comments/) can also help be indicating to our maintainers that a particular problem is affecting more than just the reporter.

### Pull Requests

PRs are always welcome and can be a quick way to get your fix or improvement slated for the next release. In general, PRs should:

- Only fix/add the functionality in question **OR** address wide-spread whitespace/style issues, not both.
- Be tested by hand: there is no test suite yet. For changes to the schedule or holiday logic, use **Test a date** in the app or run the script with `-DryRun` (see the README).
- Address a single concern in the least number of changed lines as possible.
- Include documentation in the repo.
- Be accompanied by a complete Pull Request template (loaded automatically when a PR is created).

For changes that address core functionality or would require breaking changes (e.g. a major release), it's best to open an Issue to discuss your proposal first. This is not required but can save time creating and reviewing changes.

In general, we follow the ["Forking" workflow](https://www.atlassian.com/git/tutorials/comparing-workflows/forking-workflow), known also as "Fork & Pull workflow".

1. Fork the repository to your own Github account
2. Clone the project to your machine
3. Create a branch locally with a succinct but descriptive name
4. Commit changes to the branch
5. Following any formatting and testing guidelines specific to this repo
6. Push changes to your fork
7. Open a PR in our repository and follow the PR template so that we can efficiently review the changes.

## Development

Work Apps Scheduler is a WPF app for .NET Framework 4.8, chosen because 4.8 ships with Windows and keeps the exe small and portable. It uses no NuGet packages; the Windows 11 look comes from its own styles.

### Building

You need Windows, the .NET SDK (6 or newer; the CI uses 11.0) and the .NET Framework 4.8 targeting pack, which comes with Visual Studio's ".NET desktop development" workload. From the top folder:

```powershell
dotnet build src\WorkAppsScheduler\WorkAppsScheduler.csproj -c Release
```

The result is `src\WorkAppsScheduler\bin\Release\net48\WorkAppsScheduler.exe`, a single file of about 250 KB (`-c Debug` builds into `bin\Debug\net48\`). In Visual Studio, open `WorkAppsScheduler.slnx`.

### Continuous integration

[`.github/workflows/build.yml`](workflows/build.yml) builds the Debug configuration on every push to `main` (and on demand from the Actions tab) on a Windows runner, and uploads `WorkAppsScheduler.exe` as the `WorkAppsScheduler-debug-<run number>` artifact. A pull request should keep it green.

Dependabot ([`.github/dependabot.yml`](dependabot.yml)) keeps the actions used by the workflow up to date.

### Project layout

```
WorkAppsScheduler.slnx         Solution: open this in Visual Studio
script/
  StartWorkApps.ps1            The startup script (source of truth; embedded into the exe)
src/
  WorkAppsScheduler/           C# source code of the app (WPF, .NET Framework 4.8)
    WorkAppsScheduler.csproj
    App.xaml, App.xaml.cs      Startup
    app.manifest
    Assets/                    app.ico, and app-icon-source.jpeg (the 2048 px artwork it's made from)
    Core/                      Settings, holiday rules engine, known apps, installer (no UI)
    Localization/              Loading and choosing the UI language
    Resources/
      Addons/                  The built-in holiday add-ons (one JSON file per country)
      Lang/                    The texts of the app (one JSON file per language)
      KnownApps.json           Apps launched in a specific way (start minimized...) and the default apps
    UI/                        The window, dialogs, controls, theme
      Themes/                  Windows 11 control styles
tools/
  make-icon.ps1                Draws app.ico
.github/                       Workflow, Dependabot, issue and pull request templates, README images
```

The folders separate the logic from the screen: `Core/` has no WPF code, `UI/` has all of it, and `Resources/` holds the data files that are embedded into the exe. Every file uses the one namespace `WorkAppsScheduler`, so moving a file between folders needs no code change. Paths below are relative to `src/WorkAppsScheduler/`.

| File | Purpose |
|---|---|
| `WorkAppsScheduler.csproj` | SDK-style project. Embeds `..\..\script\StartWorkApps.ps1`, `Resources\Addons\*.json`, `Resources\Lang\*.json` and `Resources\KnownApps.json` as resources. No `.exe.config` is generated, so the output is one file. |
| `Resources/Addons/*.json` | The built-in holiday add-ons. See [Adding a built-in holiday add-on](#adding-a-built-in-holiday-add-on). |
| `Resources/Lang/*.json` | The texts of the app, one file per language (`en`, `it`, `fr`, `de`). See [Adding a language](#adding-a-language). |
| `Resources/KnownApps.json` | Apps that need their own command or arguments, and the default startup apps. See [Adding a known app](#adding-a-known-app). |
| `Core/KnownApps.cs` | Reads `KnownApps.json` and finds an entry by Start menu AppID or by program file name. |
| `Core/Config.cs` | The settings model, read and written as JSON with `DataContractJsonSerializer`. Saved as UTF-8 with a BOM so Windows PowerShell 5.1 reads accented names correctly. |
| `Core/Holidays.cs` | Holiday add-ons: the file format (`HolidayAddon`, `HolidayRule`, `HolidayRegion`) and its checks, the rules engine (`HolidayEngine`: Western and Orthodox Easter, nth weekday, observed days), and the catalog of built-in and imported add-ons (`AddonCatalog`). |
| `Core/Installer.cs` | Install folder paths, writing the script, settings and chosen add-on, registering and removing the task (PowerShell `Register-ScheduledTask`, run through `conhost.exe --headless`), install status, dry runs (run in a temporary folder), the Start menu app list (`Get-StartApps`), launching apps. |
| `Localization/Loc.cs` | Loads the language files, picks the language (your choice, else the Windows language, else English) and remembers it. XAML takes a text with `{l:Tr Key}`, which follows the language live; code uses `Loc.T("Key")`, or `Loc.N("Key", count)` for a text that depends on a number. |
| `app.manifest` | Runs as the current user (no admin), per-monitor DPI, Windows 10/11 compatibility. |
| `Assets/app.ico` | App icon, made by `tools/make-icon.ps1`. |
| `App.xaml` / `App.xaml.cs` | Startup: loads the styles, starts the theme engine, opens the window. Also has the hidden preview options. |
| `UI/Theme.cs` | Reads light/dark mode and the accent color from the registry and turns them into brushes. Switches live when you change them in Settings. Turns on Mica, the dark title bar and rounded corners through `dwmapi.dll`. |
| `UI/Themes/Styles.xaml` | Windows 11 control styles: buttons (standard, accent, icon-only), side-menu items, toggle switch, pill toggles, combo box, text box, thin scroll bars, list box, tooltip, cards, text styles. |
| `UI/MainWindow.xaml` | Layout: side menu, the pages built from cards, status bar and buttons, and the dialog layer. |
| `UI/MainWindow.xaml.cs` | Page logic: moving settings between the screen and `Config`, choosing / importing / exporting / removing holiday add-ons, holidays calendar, yearly and extra days off, apps list, log, install/uninstall, status, unsaved-changes prompt, the language list (`Relocalize` redoes the texts that code produced). |
| `UI/MainWindow.Dialogs.cs` | Dialogs shown inside the window, like Windows 11 ContentDialogs: messages, add/edit program, Start menu picker (with search and icons), test a date. |
| `UI/Controls.cs` | List row models, `DateSelector` (a day/month/year picker), and `ShellIcons`, which gets app icons through the Windows shell (`IShellItemImageFactory`), keeping transparency. |

### Changing the script

`script\StartWorkApps.ps1` is embedded into the exe, so rebuild the app after changing it. On its next run the app shows **Update available**, because the installed script differs from the one inside the exe; select **Update** to install the new script. The same happens when the task's command changes.

- The holiday rules exist twice: in the script (`Get-AddonHolidays`) and in C# (`HolidayEngine` in `Core/Holidays.cs`) for the app's calendar. If you change one, change the other: the two were checked against each other for every built-in add-on, region and year from 2018 to 2040.
- **Test a date** recognizes the script's `Skipped: ...` lines to translate them (`TranslateSkipReason` in `UI/MainWindow.Dialogs.cs`). If you reword those lines, update it too; a line it doesn't recognize is shown in English.
- Keep the script plain ASCII: Windows PowerShell 5.1 reads a file without a BOM in the system code page.

### Changing the version

The version has one source: `<Version>` in `src\WorkAppsScheduler\WorkAppsScheduler.csproj`. Change it, for example to `1.1.0`, and rebuild. The app reads it from the exe, so it appears with no other change in the side menu (`Version 1.1`), on the About page (`Version 1.1.0`) and in the exe's file properties (**Properties > Details**).

To build a version without editing the file, pass it on the command line:

```powershell
dotnet build src\WorkAppsScheduler\WorkAppsScheduler.csproj -c Release -p:Version=1.1.0
```

Installed copies don't use the version to decide whether they need an update: a version bump alone doesn't prompt anyone to update, and a changed script or task command does.

### Adding a language

1. In `src\WorkAppsScheduler\Resources\Lang\`, copy `en.json` to a file named after the language's two-letter code, for example `es.json`.
2. Set `"_name"` to the language's own name (`"Español"`), which is what the list shows, and translate the other values. Leave the keys as they are.
3. Rebuild. The language appears in the list, and is used automatically on a Windows in that language.

Rules of the file:

- A key that is missing falls back to English, so a partial translation works.
- `{0}`, `{1}` are filled in by the app; keep them, in any order.
- A text that depends on a number comes in two keys, `..._one` and `..._other`. `_one` is used for exactly 1. Add `"_oneBelowTwo": "1"` when the language also uses the singular for 0 and for 1.5, as French does.
- `FmtDayMonth` and `FmtLongDate` are .NET date formats (German uses `d. MMMM`).
- The texts of a built-in add-on are translated with the optional keys `Addon_<id>_Name`, `Addon_<id>_Description`, `Addon_<id>_RegionLabel` and `Addon_<id>_Note_<region>` (see `it.json`).

### Adding a known app

Some apps start minimized only when launched with a specific command or switch. They are listed in `src\WorkAppsScheduler\Resources\KnownApps.json`; add an entry and rebuild:

```json
{
  "name": "Microsoft Teams",
  "appId": "MSTeams_8wekyb3d8bbwe!MSTeams",
  "path": "ms-teams.exe",
  "default": true,
  "minimized": true
}
```

| Field | Meaning |
|---|---|
| `name` | Name shown in the apps list. |
| `path` | Program to start: a full path (`%VARIABLES%` allowed) or a command found on the PATH, such as a Store app alias. |
| `args` | Optional. Arguments, for example the switch that starts the app minimized. |
| `appId` | Optional. The app's Start menu AppID (see `Get-StartApps`). When you pick that app in **Add from Start menu**, `path` and `args` are used instead, and its icon is shown for a bare command. |
| `default` | Optional. `true` adds the app to the startup apps of a new installation. |
| `minimized` | Optional. `true` starts the app with a minimized window, for apps that have no start-minimized switch. |

An app picked from the Start menu by its file path gets `args` and `minimized` when the path's file name matches the file name of `path`. Entries only apply when an app is added; apps already in the settings keep what they have.

A good way to find an app's own start-minimized command is its "start with Windows" entry: the `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` registry key, or a shortcut in the Startup folder.

### Adding a built-in holiday add-on

Add a file to `src\WorkAppsScheduler\Resources\Addons\`, named after its id (for example `PT.json`), in the [add-on format](../README.md#holiday-add-on-format), and rebuild. Check it with **Import** first: the same checks run, and the Holidays page shows the dates year by year to compare with an official calendar. To translate its name and description in the app, add the `Addon_<id>_...` keys to the language files.

### Hidden preview options

These are used to check the design without clicking through the app, and to take the README screenshot:

```powershell
.\src\WorkAppsScheduler\bin\Release\net48\WorkAppsScheduler.exe --theme=light --page=0 --lang=en --screenshot=.github\assets\images\presentation_image.png
```

| Option | Effect |
|---|---|
| `--theme=light` or `--theme=dark` | Uses that theme instead of the Windows setting |
| `--lang=en`, `it`, `fr`, `de` | Uses that language for this run, without remembering it |
| `--page=0..4` | Opens Schedule, Holidays, Startup apps, Log or About |
| `--height=px` | Window height, to capture a long page |
| `--dialog=edit`, `start`, `test`, `uninstall` | Opens that dialog. `uninstall` only shows the confirmation; nothing is removed. |
| `--screenshot=file.png` | Draws the window to a PNG (without Mica) and exits |

The screenshot shows your own settings and install status, so take it on a PC whose state you're happy to publish.

### The icon: tools/make-icon.ps1

This script makes the app icon: one `.ico` file with the sizes Windows uses, 16, 20, 24, 32, 40, 48, 64 and 256 px. It writes `src\WorkAppsScheduler\Assets\app.ico` (use `-Out` to write somewhere else). Then rebuild the app.

With no options, the script takes the artwork `src\WorkAppsScheduler\Assets\app-icon-source.jpeg` (2048 × 2048) and crops it to a circle, with a transparent outside and a smooth edge:

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\make-icon.ps1
```

To change the icon, replace that file and run the command again. The artwork is only used to make `app.ico`; it isn't built into the exe.

| Option | Effect |
|---|---|
| `-Source C:\path\to\icon.png` | Uses another picture: any size, ideally square and 256 px or more. A picture that isn't square is centred on a transparent square, with a warning. |
| `-Square` | Keeps the whole square picture instead of cropping it to a circle. Use a PNG with a transparent background if the design isn't a full square. |
| `-Classic` | Draws the first icon instead: the rounded blue tile with the Fluent calendar symbol. It needs the **Segoe Fluent Icons** font, which comes with Windows 11. |
| `-Out file.ico` | Writes somewhere else. |

Each size is scaled down from the picture in high quality. Small sizes (16-32 px) show less detail than the original, so check them in the taskbar: a design with thin lines or small text may need a simpler version. The one `app.ico` is used everywhere: the exe file, the window and taskbar, the side menu and the About page.

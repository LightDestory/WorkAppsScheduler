<a name="readme-top"></a>

<!-- Presentation Block -->
<br />

<div align="center">

  <a href="https://github.com/LightDestory/WorkAppsScheduler">
    <img src=".github/assets/images/presentation_image.png" alt="Preview" width="90%">
  </a>

  <h2 align="center">Work Apps Scheduler</h2>

  <p align="center">
      Opens your work apps when you sign in to Windows, but only on work days, never on public holidays or your days off, and only before a cutoff time.
  </p>

  <br />
  <br />

</div>

<!-- ToC -->

<details>
  <summary>Table of Contents</summary>
  <ol>
    <li>
      <a href="#book-about-the-project">📖 About The Project</a>
    </li>
    <li>
      <a href="#gear-getting-started">⚙️ Getting Started</a>
      <ul>
        <li><a href="#prerequisites">Prerequisites</a></li>
        <li><a href="#installation">Installation</a></li>
        <li><a href="#usage">Usage</a></li>
        <li><a href="#notes">Notes</a></li>
      </ul>
    </li>
    <li><a href="#dizzy-contributing">💫 Contributing</a></li>
    <li><a href="#handshake-support">🤝 Support</a></li>
    <li><a href="#warning-license">⚠️ License</a></li>
    <li><a href="#hammer_and_wrench-built-with">🛠️ Built With</a></li>
  </ol>
</details>

<!-- About Block -->

## :book: About The Project

Teams, Webex, Outlook and the other work apps are useful on work days, and a distraction on weekends, holidays and days off. Instead of letting them start with Windows every time, Work Apps Scheduler checks the day and the time at each sign-in and starts them only:

- on **work days** (Monday to Friday by default),
- **not on public holidays** of your country, which come from a **holiday add-on** (Italy, Germany, France, Spain, United Kingdom and United States are built in, and you can import more),
- not on days off you add (yearly dates, vacations, closures),
- **before a cutoff time** (18:00 by default). If you sign in later, nothing starts.

It has two parts:

| Part | What it does |
|---|---|
| `StartWorkApps.ps1` | A PowerShell script that Windows runs at every sign-in. It checks the day and time, then starts the apps or skips. |
| `WorkAppsScheduler.exe` | A Windows 11-style app to edit the settings and install or uninstall the script. It is in English, Italian, French and German, and follows the light/dark theme and accent color of Windows. |

The startup step is a **Task Scheduler** task named `StartWorkApps` with a sign-in trigger. It runs as your own user, with no admin rights, and starts the script through `conhost.exe --headless`, so no console window appears at sign-in (a plain `powershell.exe -WindowStyle Hidden` still shows a blank window when Windows Terminal is the default terminal).

<p align="right">(<a href="#readme-top">back to top</a>)</p>

<!-- Setup Block -->

## :gear: Getting Started

The app is a single portable exe: copy it anywhere, such as a USB stick or your Desktop, and run it. Choose your settings, then select **Install**. From the next sign-in on, Windows runs the script, which decides whether to start your apps.

<p align="right">(<a href="#readme-top">back to top</a>)</p>

### Prerequisites

__Windows 10 or 11.__ Nothing else is needed: .NET Framework 4.8 and Windows PowerShell 5.1 are part of Windows, and the app needs no admin rights.

To build the app yourself you need the .NET SDK and the .NET Framework 4.8 targeting pack; see [Development](.github/CONTRIBUTING.md#development).

<p align="right">(<a href="#readme-top">back to top</a>)</p>

### Installation

- **Download a release (recommended):** go to the [Releases page](https://github.com/LightDestory/WorkAppsScheduler/releases) and download `WorkAppsScheduler.exe` from the assets of the [latest release](https://github.com/LightDestory/WorkAppsScheduler/releases/latest).
- **Or download a development build:** every push to `master` is built by the [Build workflow](https://github.com/LightDestory/WorkAppsScheduler/actions/workflows/build.yml). Open the latest successful run and download the `WorkAppsScheduler-debug-<number>` artifact (you need to be signed in to GitHub), then extract `WorkAppsScheduler.exe`.
- **Or build it from source:**
  - Clone the repository anywhere on your PC:

    `git clone https://github.com/LightDestory/WorkAppsScheduler`

  - Build it (see [Development](.github/CONTRIBUTING.md#development) for the details):

    `dotnet build src\WorkAppsScheduler\WorkAppsScheduler.csproj -c Release`

    The result is `src\WorkAppsScheduler\bin\Release\net48\WorkAppsScheduler.exe`.

Then run `WorkAppsScheduler.exe`, check the settings and select **Install**.

<p align="right">(<a href="#readme-top">back to top</a>)</p>

### Usage

| Page | Settings |
|---|---|
| **Schedule** | Work days, latest start time, delay after sign-in, how long to keep the log |
| **Holidays and days off** | Country holidays (a holiday add-on, or None), its region (for Italy, the city's patron saint day; for Germany, the federal state), a year-by-year holiday calendar, importing / exporting / removing add-ons, yearly days off, extra days off (single days or ranges) |
| **Startup apps** | Add from Start menu (including Microsoft Store apps such as the new Teams), add any program, edit, reorder, remove, start one now to try it |
| **Log** | What happened at each sign-in |
| **About** | What the utility is for, its version, the developer, and links to the GitHub profile and the project repository |

Buttons at the bottom:

- **Install / Save / Update** writes the script and settings, then creates or updates the task. **Update** appears when the installed script or task doesn't match the one in the exe.
- **Uninstall** removes the task and deletes the install folder.
- **Test a date** shows what would happen at any date and time, using the settings on screen. Nothing is started.

Teams and Webex are set up to start minimized (`ms-teams.exe` with **Force start minimized** on, and `CiscoCollabHost.exe /minimized /autostartedWithWindows=true`), both as the default apps of a new installation and when you add them from the Start menu.

**Language.** The app starts in the Windows display language, or in English when Windows uses another language. To change it, use the list next to the globe at the bottom of the side menu. The app switches at once; there is nothing to save, and the settings on screen are kept.

- **Windows language** (the first item) follows Windows again.
- Dates, day names and month names follow the chosen language.
- The names of the built-in add-ons (Italy, Germany...) are translated. Holiday names and region names stay in the language of their country, and an imported add-on is shown as it was written.
- The log is always in English, because the script writes it. **Test a date** translates the script's answer.

**Holiday add-ons.** A holiday add-on is a JSON file with the public holiday **rules** of a country, not a list of dates, so it works for every year. It contains no code, so add-ons are safe to share. Built in:

| Id | Add-on | Regions |
|---|---|---|
| `IT` | Italy | Patron saint day of 21 cities |
| `DE` | Germany | The 16 federal states |
| `FR` | France (mainland) | |
| `ES` | Spain (national days only) | |
| `GB` | United Kingdom (England and Wales), with substitute days | |
| `US` | United States (federal), with observed days | |

Check an add-on against an official calendar before relying on it, especially for regions. On the Holidays page:

- **Export** saves the selected add-on as a `.json` file, as a template for another country or to send to someone.
- **Import** checks a file and copies it to an `addons` folder next to the exe, so it travels with a portable copy. If that folder can't be written, it goes to `%USERPROFILE%\Scripts\StartWorkApps\addons`.
- **Remove** deletes an imported add-on.

An imported add-on with the same id as a built-in one replaces it, and removing the imported one brings the built-in one back. Files that fail the checks are skipped and listed on the Holidays page. To write one, see [Holiday add-on format](#holiday-add-on-format).

**Test the script without starting anything:**

```powershell
& "$env:USERPROFILE\Scripts\StartWorkApps\StartWorkApps.ps1" -Date '2027-04-05 09:00' -DryRun
```

`-Date` pretends it's that date and time. `-DryRun` runs all the checks and logs `Would start: ...` without launching anything.

<p align="right">(<a href="#readme-top">back to top</a>)</p>

### Notes

**Good to know**

- The check runs at **every sign-in**: power-on (including Windows Fast Startup), restart, and sign-out then sign-in. **Waking from sleep is not a sign-in**, so nothing starts then.
- Turn off each app's own "start with Windows" option (**Settings > Apps > Startup**, or the **Startup settings** button in the app), otherwise it also starts on days off.
- On first run, the app pre-selects the add-on that matches the Windows region (**Settings > Time & language > Language & region > Country or region**). If that is not your country, pick yours on the Holidays page.

**Where things are installed**

```
%USERPROFILE%\Scripts\StartWorkApps\
  StartWorkApps.ps1            the script (written from the copy inside the exe)
  StartWorkApps.config.json    your settings
  StartWorkApps.holidays.json  a copy of the holiday add-on you chose (missing = no public holidays)
  StartWorkApps.log            the log (entries older than the retention period are removed at each run)
```

A language you choose yourself is kept in the registry, in `HKEY_CURRENT_USER\Software\WorkAppsScheduler` (value `Language`), so it's remembered even before you install. Nothing is written while the app follows the Windows language. **Uninstall** removes the key.

**The script's settings**

Order of checks: work day, then public holiday (from the add-on), then yearly day off, then extra day off, then cutoff time. Each run writes one line per decision or app to the log.

Defaults are at the top of the script. If `StartWorkApps.config.json` sits next to the script, its values override the defaults. Every field is optional, but the apps to start come only from this file: the script's default list is empty, so without `Apps` nothing is started. The app writes the file, with its default apps, on the first install:

```json
{
  "WorkDays": ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday"],
  "CutoffHour": 18,
  "HolidayAddon": "IT",
  "HolidayRegion": "Roma",
  "YearlyDaysOff": ["03-19"],
  "SkipDates": ["2026-12-24", "2026-12-31"],
  "Apps": [
    { "Name": "Microsoft Teams", "Path": "ms-teams.exe", "Args": "", "Minimized": true },
    { "Name": "Webex", "Path": "%LOCALAPPDATA%\\CiscoSparkLauncher\\CiscoCollabHost.exe", "Args": "/minimized /autostartedWithWindows=true" }
  ],
  "DelaySeconds": 10,
  "LogRetentionDays": 7
}
```

- `CutoffHour`: `24` means no limit.
- `HolidayAddon`: the id of the chosen add-on, or `""` for none. The app uses it to find the add-on; the script reads the rules from `StartWorkApps.holidays.json`.
- `HolidayRegion`: the name of one of the add-on's regions (a city, a state), or `""`. Its holidays are skipped too.
- `YearlyDaysOff`: dates as `MM-dd` that are off every year.
- `Path` and `Args` may contain environment variables such as `%LOCALAPPDATA%`. `Path` can also be a command on the PATH, such as `ms-teams.exe`.
- `Minimized`: optional, `true` starts the app with a minimized window (**Force start minimized** in the app). Use it when the program has no startup switch of its own to start minimized or in the tray.
- Other Microsoft Store apps start through `explorer.exe shell:AppsFolder\<AppID>`. To find an AppID, run `Get-StartApps` in PowerShell.
- If the file can't be read, the script logs a warning and uses its defaults, which start no apps.

The holiday dates are worked out for the current year at every sign-in, so nothing needs updating when the year changes.

<a name="holiday-add-on-format"></a>**Holiday add-on format**

```json
{
  "id": "IT",
  "name": "Italy",
  "description": "Shown in the app.",
  "author": "Your name",
  "regionLabel": "Patron saint day (city)",
  "holidays": [
    { "name": "Capodanno", "date": "01-01" },
    { "name": "Lunedì dell'Angelo (Pasquetta)", "easter": 1 },
    { "name": "San Francesco d'Assisi", "date": "10-04", "from": 2026 }
  ],
  "regions": [
    { "name": "Roma", "note": "Santi Pietro e Paolo", "holidays": [ { "name": "Santi Pietro e Paolo", "date": "06-29" } ] }
  ]
}
```

- `id` (1-40 letters, digits, `-`, `_`) and `name` are required.
- `description`, `author`, `regionLabel` and `regions` are optional.
- Each region adds its own holidays to the country's when it's selected.

Each holiday has a `name` and **exactly one** way to give its date:

| Rule | Meaning | Example |
|---|---|---|
| `"date": "MM-dd"` | The same day every year | `"date": "12-25"` |
| `"date": "yyyy-MM-dd"` | One year only (a one-off holiday) | `"date": "2027-05-03"` |
| `"easter": n` | `n` days after Western Easter Sunday (negative = before) | Good Friday `-2`, Easter Monday `1`, Ascension `39`, Whit Monday `50`, Corpus Christi `60` |
| `"orthodoxEaster": n` | `n` days after Orthodox Easter Sunday | Clean Monday `-48` |
| `"month"`, `"weekday"`, `"nth"` | The nth weekday of a month; `nth` is 1-5, or `-1` for the last | Thanksgiving: `"month": 11, "weekday": "Thursday", "nth": 4` |
| `"weekday"`, `"before": "MM-dd"` | The last such weekday strictly before a date | Buß- und Bettag: `"weekday": "Wednesday", "before": "11-23"` |

Optional on every holiday:

- `"from"` and `"to"`: the first and last year it applies.
- `"observed"`: what happens when the holiday falls on a weekend.
  - `"nearest"`: also take Friday off for a Saturday, or Monday off for a Sunday (US style).
  - `"substitute"`: also take the next weekday off that isn't already a holiday (UK style).

Weekdays are in English (`Monday` ... `Sunday`). A `29 February` date only applies in leap years.

**Uninstalling by hand**

If you don't have the app at hand:

```powershell
Unregister-ScheduledTask -TaskName StartWorkApps -Confirm:$false
Remove-Item "$env:USERPROFILE\Scripts\StartWorkApps" -Recurse
Remove-Item "HKCU:\Software\WorkAppsScheduler" -ErrorAction SilentlyContinue
```

The last command removes the remembered language, if you chose one. You can also delete the **StartWorkApps** task in Task Scheduler, then delete the folder in File Explorer.

<p align="right">(<a href="#readme-top">back to top</a>)</p>

<!-- Contribute Block -->

## :dizzy: Contributing

If you are interested in contributing, please refer to [Contributing Guidelines](.github/CONTRIBUTING.md) for more information and take a look at open issues. Ask any questions you may have and you will be provided guidance on how to get started.

The guidelines also contain the developer documentation: building, the project layout, adding a language, a known app or a built-in holiday add-on, and the icon tool.

Thank you for considering contributing.

<p align="right">(<a href="#readme-top">back to top</a>)</p>

<!-- Support Block -->

## :handshake: Support

If you find value in my work, please consider making a donation to help me create, and improve my projects.

Your donation will go a long way in helping me continue to create free software that can benefit people around the world.

<p align="center">
<a href='https://ko-fi.com/M4M6KC01A' target='_blank'><img src='.github/assets/images/support.png' alt='Buy Me a Hot Chocolate at ko-fi.com' width="45%" /></a>
</p>

<p align="right">(<a href="#readme-top">back to top</a>)</p>

<!-- License Block -->

## :warning: License

The content of this repository is distributed under the GNU GPL-3.0 License. See `LICENSE` for more information.

<p align="right">(<a href="#readme-top">back to top</a>)</p>

<!-- Built With Block -->

## :hammer_and_wrench: Built With

- [C#](https://learn.microsoft.com/dotnet/csharp/) and [WPF](https://learn.microsoft.com/dotnet/desktop/wpf/) on [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48)
- [Windows PowerShell 5.1](https://learn.microsoft.com/powershell/scripting/windows-powershell/overview)
- [Task Scheduler](https://learn.microsoft.com/windows/win32/taskschd/task-scheduler-start-page)
- [GitHub Actions](https://docs.github.com/actions)

<p align="right">(<a href="#readme-top">back to top</a>)</p>

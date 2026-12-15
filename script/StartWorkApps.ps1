# StartWorkApps.ps1
# Launches "work" apps at sign-in, but only on work days, not on public holidays or days off,
# and only before the cutoff hour.
#
# Files next to this script (written by the WorkAppsScheduler app):
#   StartWorkApps.config.json     settings (override the defaults below)
#   StartWorkApps.holidays.json   the holiday add-on you picked (no file = no public holidays)
#   StartWorkApps.log             what happened at each sign-in
#
# Testing:  .\StartWorkApps.ps1 -Date '2027-04-25 09:00' -DryRun
#   -Date    pretend it's this date/time
#   -DryRun  run all the checks and log, but don't launch anything

param(
    [datetime]$Date = (Get-Date),
    [switch]$DryRun
)

# ===================== DEFAULTS =====================
# Days on which the apps should start
$WorkDays = @('Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday')

# Don't start anything at or after this hour (24h clock). 18 = 18:00, 24 = no limit
$CutoffHour = 18

# Region of the holiday add-on whose extra holidays also apply (city, state...). '' = none
$HolidayRegion = ''

# Days off every year, format MM-dd (for example a local holiday no add-on knows)
$YearlyDaysOff = @()

# Extra dates to skip (vacation, company closures), format yyyy-MM-dd
$SkipDates = @()

# Apps to launch, from the settings file only: none without it. Each one has
#   Path = exe, shortcut .lnk, URL or a command on the PATH (ms-teams.exe), Args = optional arguments,
#   Minimized = optional, true starts it with a minimized window
$Apps = @()

# Seconds to wait after sign-in before launching (lets Windows settle)
$DelaySeconds = 10

# Log entries older than this many days are removed at each run
$LogRetentionDays = 7
# ====================================================

$ConfigFile   = Join-Path $PSScriptRoot 'StartWorkApps.config.json'
$HolidaysFile = Join-Path $PSScriptRoot 'StartWorkApps.holidays.json'
$LogFile      = Join-Path $PSScriptRoot 'StartWorkApps.log'
$Warnings     = @()

if (Test-Path $ConfigFile) {
    try {
        $cfg = Get-Content $ConfigFile -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($null -ne $cfg.WorkDays)         { $WorkDays         = @($cfg.WorkDays) }
        if ($null -ne $cfg.CutoffHour)       { $CutoffHour       = [int]$cfg.CutoffHour }
        if ($null -ne $cfg.HolidayRegion)    { $HolidayRegion    = [string]$cfg.HolidayRegion }
        if ($null -ne $cfg.YearlyDaysOff)    { $YearlyDaysOff    = @($cfg.YearlyDaysOff) }
        if ($null -ne $cfg.SkipDates)        { $SkipDates        = @($cfg.SkipDates) }
        if ($null -ne $cfg.Apps)             { $Apps             = @($cfg.Apps) }
        if ($null -ne $cfg.DelaySeconds)     { $DelaySeconds     = [int]$cfg.DelaySeconds }
        if ($null -ne $cfg.LogRetentionDays) { $LogRetentionDays = [int]$cfg.LogRetentionDays }
    } catch {
        $Warnings += "could not read $ConfigFile, using defaults - $($_.Exception.Message)"
    }
}

$Addon = $null
if (Test-Path $HolidaysFile) {
    try { $Addon = Get-Content $HolidaysFile -Raw -Encoding UTF8 | ConvertFrom-Json }
    catch { $Warnings += "could not read $HolidaysFile, public holidays are not skipped - $($_.Exception.Message)" }
}

function Log($msg) {
    $prefix = if ($DryRun) { '[dry run] ' } else { '' }
    "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')  $prefix$msg" | Add-Content -Path $LogFile -Encoding UTF8
}

# --- Log cleanup: keep only the last $LogRetentionDays days ---
if (Test-Path $LogFile) {
    $limit = (Get-Date).Date.AddDays(-$LogRetentionDays)
    $lines = @(Get-Content $LogFile -Encoding UTF8)
    $kept  = @($lines | Where-Object {
        $d = [datetime]::MinValue
        # keep lines whose date is recent, or that don't start with a date
        -not [datetime]::TryParseExact($_.Substring(0, [Math]::Min(10, $_.Length)), 'yyyy-MM-dd',
            [Globalization.CultureInfo]::InvariantCulture, 'None', [ref]$d) -or $d -ge $limit
    })
    if ($kept.Count -ne $lines.Count) {
        if ($kept.Count) { Set-Content -Path $LogFile -Value $kept -Encoding UTF8 } else { Clear-Content $LogFile }
    }
}

# --- Holiday add-on rules (same rules as HolidayEngine in the app) ---
function Get-EasterSunday([int]$Y) {
    # Anonymous Gregorian algorithm (Meeus/Jones/Butcher)
    $a = $Y % 19; $b = [Math]::Floor($Y / 100); $c = $Y % 100
    $d = [Math]::Floor($b / 4); $e = $b % 4; $f = [Math]::Floor(($b + 8) / 25)
    $g = [Math]::Floor(($b - $f + 1) / 3); $h = (19 * $a + $b - $d - $g + 15) % 30
    $i = [Math]::Floor($c / 4); $k = $c % 4; $l = (32 + 2 * $e + 2 * $i - $h - $k) % 7
    $m = [Math]::Floor(($a + 11 * $h + 22 * $l) / 451)
    New-Object DateTime $Y, ([Math]::Floor(($h + $l - 7 * $m + 114) / 31)), ((($h + $l - 7 * $m + 114) % 31) + 1)
}

function Get-OrthodoxEasterSunday([int]$Y) {
    # Meeus Julian algorithm, then Julian -> Gregorian calendar
    $a = $Y % 4; $b = $Y % 7; $c = $Y % 19; $d = (19 * $c + 15) % 30; $e = (2 * $a + 4 * $b - $d + 34) % 7
    $j = New-Object DateTime $Y, ([Math]::Floor(($d + $e + 114) / 31)), ((($d + $e + 114) % 31) + 1)
    $j.AddDays([Math]::Floor($Y / 100) - [Math]::Floor($Y / 400) - 2)
}

function Get-MonthDay([string]$s, [int]$Y) {
    if ($s -notmatch '^(\d\d)-(\d\d)$') { return $null }
    $m = [int]$Matches[1]; $d = [int]$Matches[2]
    if ($m -lt 1 -or $m -gt 12 -or $d -lt 1 -or $d -gt [DateTime]::DaysInMonth($Y, $m)) { return $null }
    New-Object DateTime $Y, $m, $d
}

function Resolve-HolidayRule($r, [int]$Y) {
    if ($null -ne $r.from -and $Y -lt [int]$r.from) { return $null }
    if ($null -ne $r.to -and $Y -gt [int]$r.to) { return $null }
    if ($null -ne $r.date) {
        $s = [string]$r.date
        if ($s.Length -eq 10) { if ([int]$s.Substring(0, 4) -ne $Y) { return $null }; return Get-MonthDay $s.Substring(5) $Y }
        return Get-MonthDay $s $Y
    }
    if ($null -ne $r.easter) { return (Get-EasterSunday $Y).AddDays([int]$r.easter) }
    if ($null -ne $r.orthodoxEaster) { return (Get-OrthodoxEasterSunday $Y).AddDays([int]$r.orthodoxEaster) }
    $wd = [DayOfWeek]0
    if (-not [Enum]::TryParse([string]$r.weekday, $true, [ref]$wd)) { return $null }
    if ($null -ne $r.before) {
        $limit = Get-MonthDay ([string]$r.before) $Y
        if ($null -eq $limit) { return $null }
        $d = $limit.AddDays(-1)
        while ($d.DayOfWeek -ne $wd) { $d = $d.AddDays(-1) }
        return $d
    }
    if ($null -ne $r.month -and $null -ne $r.nth) {
        $m = [int]$r.month; $n = [int]$r.nth
        if ($n -gt 0) {
            $d = New-Object DateTime $Y, $m, 1
            while ($d.DayOfWeek -ne $wd) { $d = $d.AddDays(1) }
            $d = $d.AddDays(7 * ($n - 1))
            if ($d.Month -eq $m) { return $d }
            return $null
        }
        $d = New-Object DateTime $Y, $m, ([DateTime]::DaysInMonth($Y, $m))
        while ($d.DayOfWeek -ne $wd) { $d = $d.AddDays(-1) }
        return $d
    }
    return $null
}

# Returns a dictionary 'yyyy-MM-dd' -> holiday name for one year, observed days included
function Get-AddonHolidays($Addon, [string]$Region, [int]$Y) {
    $rules = @($Addon.holidays)
    if ($Region) {
        $reg = @($Addon.regions) | Where-Object { $_.name -eq $Region } | Select-Object -First 1
        if ($reg) { $rules += @($reg.holidays) }
    }
    $resolved = @()
    $result = [ordered]@{}
    foreach ($r in $rules) {
        if ($null -eq $r) { continue }
        $d = Resolve-HolidayRule $r $Y
        if ($null -eq $d) { continue }
        $resolved += , @($r, $d)
        $key = $d.ToString('yyyy-MM-dd')
        if (-not $result.Contains($key)) { $result[$key] = [string]$r.name }
    }
    $taken = @{}; foreach ($k in $result.Keys) { $taken[$k] = $true }
    foreach ($pair in $resolved) {
        $r = $pair[0]; $d = $pair[1]
        $weekend = $d.DayOfWeek -eq 'Saturday' -or $d.DayOfWeek -eq 'Sunday'
        if (-not $weekend -or -not $r.observed) { continue }
        if ($r.observed -eq 'nearest') {
            $o = if ($d.DayOfWeek -eq 'Saturday') { $d.AddDays(-1) } else { $d.AddDays(1) }
            $suffix = ' (observed)'
        } else {
            $o = $d.AddDays(1)
            while ($o.DayOfWeek -eq 'Saturday' -or $o.DayOfWeek -eq 'Sunday' -or $taken.ContainsKey($o.ToString('yyyy-MM-dd'))) { $o = $o.AddDays(1) }
            $suffix = ' (substitute day)'
        }
        $key = $o.ToString('yyyy-MM-dd')
        $taken[$key] = $true
        if (-not $result.Contains($key)) { $result[$key] = [string]$r.name + $suffix }
    }
    $result
}

# --- Checks ---
foreach ($w in $Warnings) { Log "WARNING: $w" }
$today = $Date.ToString('yyyy-MM-dd')

if ($WorkDays -notcontains $Date.DayOfWeek.ToString()) {
    Log "Skipped: $($Date.DayOfWeek) $today is not a work day."
    exit 0
}
if ($Addon) {
    $holidays = Get-AddonHolidays $Addon $HolidayRegion $Date.Year
    if ($holidays.Contains($today)) {
        Log "Skipped: $today is a public holiday ($($holidays[$today]), $($Addon.name))."
        exit 0
    }
}
if ($YearlyDaysOff -contains $Date.ToString('MM-dd')) {
    Log "Skipped: $today is a yearly day off."
    exit 0
}
if ($SkipDates -contains $today) {
    Log "Skipped: $today is in your days off."
    exit 0
}
if ($Date.Hour -ge $CutoffHour) {
    Log "Skipped: it's $($Date.ToString('HH:mm')), past the $($CutoffHour):00 cutoff."
    exit 0
}

# --- Launch ---
if (-not $DryRun) { Start-Sleep -Seconds $DelaySeconds }

foreach ($app in $Apps) {
    $path = [Environment]::ExpandEnvironmentVariables([string]$app.Path)
    $argz = [Environment]::ExpandEnvironmentVariables([string]$app.Args)
    $label = if ($app.Name) { "$($app.Name) ($path)" } else { $path }
    if ($DryRun) { Log "Would start: $label $argz"; continue }
    $window = if ($app.Minimized -eq $true) { 'Minimized' } else { 'Normal' }
    try {
        if ($argz) {
            Start-Process -FilePath $path -ArgumentList $argz -WindowStyle $window -ErrorAction Stop
        } else {
            Start-Process -FilePath $path -WindowStyle $window -ErrorAction Stop
        }
        Log "Started: $label"
    } catch {
        Log "FAILED: $label - $($_.Exception.Message)"
    }
}

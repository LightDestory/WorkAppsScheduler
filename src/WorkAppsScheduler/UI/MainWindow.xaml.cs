using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace WorkAppsScheduler
{
    public partial class MainWindow : Window
    {
        static readonly string[] DayNames = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };

        sealed class Choice
        {
            public int Value; public string Text;
            public override string ToString() => Text;
        }

        sealed class AddonChoice
        {
            public AddonInfo Info; public string Id, Text;
            public override string ToString() => Text;
        }

        sealed class RegionChoice
        {
            public string Name, Text;
            public override string ToString() => Text;
        }

        public sealed class YearlyRow
        {
            public string MonthDay { get; set; }
            public string Text => Loc.T("YearlyRow", DateTime.ParseExact("2024-" + MonthDay, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                                                             .ToString(Loc.T("FmtDayMonth"), Loc.Culture));
        }

        sealed class LanguageChoice
        {
            public string Id, Text;
            public override string ToString() => Text;
        }

        static readonly string[] NavKeys = { "NavSchedule", "NavHolidays", "NavApps", "NavLog", "NavAbout" };
        static readonly int[] DelayValues = { 0, 5, 10, 15, 20, 30, 45, 60, 90, 120 };
        static readonly int[] RetentionValues = { 1, 3, 7, 14, 30, 60, 90, 180, 365 };

        readonly ToggleButton[] _days = new ToggleButton[7];
        readonly ObservableCollection<AppRow> _apps = new ObservableCollection<AppRow>();
        readonly ObservableCollection<DateRow> _skip = new ObservableCollection<DateRow>();
        readonly DateSelector _from = new DateSelector(true, DateTime.Today);
        readonly DateSelector _to = new DateSelector(true, DateTime.Today);
        readonly DateSelector _yearlyDate = new DateSelector(false, new DateTime(2024, 1, 1));
        readonly ObservableCollection<YearlyRow> _yearly = new ObservableCollection<YearlyRow>();
        List<AddonInfo> _addons = new List<AddonInfo>();
        List<string> _addonProblems = new List<string>();
        int _year = DateTime.Today.Year;
        bool _loading, _dirty, _allowClose, _busy;
        InstallState _state = InstallState.NotInstalled;

        public MainWindow()
        {
            InitializeComponent();
            Theme.Attach(this);

            for (int i = 0; i < 7; i++)
            {
                _days[i] = new ToggleButton { Style = (Style)FindResource("PillToggle") };
                _days[i].Checked += AnyChanged; _days[i].Unchecked += AnyChanged;
                DaysPanel.Children.Add(_days[i]);
            }
            _loading = true;
            LocalizeChoices();
            _loading = false;

            YearlyHost.Content = _yearlyDate;
            YearlyItems.ItemsSource = _yearly;
            ReloadAddons(null);

            FromHost.Content = _from; ToHost.Content = _to;
            _from.DateChanged += (s, e) => { if (_to.SelectedDate < _from.SelectedDate) _to.SelectedDate = _from.SelectedDate; };

            AppItems.ItemsSource = _apps;
            SkipItems.ItemsSource = _skip;
            _apps.CollectionChanged += (s, e) => NoAppsCard.Visibility = _apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            _skip.CollectionChanged += (s, e) => UpdateSkipCount();

            LocalizeAbout();
            NavIcon.Source = AboutIcon.Source = LargestAppIcon();
            GitHubProfileButton.ToolTip = GitHubProfileUrl;
            ProjectRepoButton.ToolTip = ProjectRepoUrl;
            PreviewKeyDown += OnPreviewKeyDown;
            Closing += OnClosing;
            Loc.Changed += (s, e) => Relocalize();

            LoadSettings();
            Loaded += async (s, e) => await RefreshStateAsync();
        }

        // ================================================================== language

        static string CutoffLabel(int hour) => hour >= 24 ? Loc.T("NoLimit") : $"{hour:00}:00";

        static string DelayLabel(int seconds) =>
            seconds == 0 ? Loc.T("NoDelay")
            : seconds < 60 || seconds % 30 != 0 ? Loc.N("Seconds", seconds)
            : Loc.N("Minutes", seconds / 60.0, (seconds / 60.0).ToString("0.#", Loc.Culture));

        static string RetentionLabel(int days)
        {
            switch (days)
            {
                case 7: case 14: return Loc.N("Weeks", days / 7);
                case 30: case 60: case 90: case 180: return Loc.N("Months", days / 30);
                case 365: return Loc.N("Years", 1);
                default: return Loc.N("Days", days);
            }
        }

        /// <summary>Refills a list of choices in the current language, keeping the selected value.</summary>
        static void FillChoices(ComboBox box, IEnumerable<int> values, Func<int, string> label)
        {
            int? keep = (box.SelectedItem as Choice)?.Value;
            box.Items.Clear();
            foreach (var v in values) box.Items.Add(new Choice { Value = v, Text = label(v) });
            if (keep is int k) Select(box, k, label);
        }

        /// <summary>The texts of the day buttons and of the lists, which are filled from code. Call with _loading set.</summary>
        void LocalizeChoices()
        {
            var text = Loc.Culture.TextInfo;
            for (int i = 0; i < 7; i++)
            {
                var dow = (DayOfWeek)((i + 1) % 7);
                _days[i].Content = text.ToTitleCase(Loc.Culture.DateTimeFormat.GetAbbreviatedDayName(dow));
                _days[i].ToolTip = text.ToTitleCase(Loc.Culture.DateTimeFormat.GetDayName(dow));
            }
            FillChoices(CutoffBox, Enumerable.Range(1, 24), CutoffLabel);
            FillChoices(DelayBox, DelayValues, DelayLabel);
            FillChoices(RetentionBox, RetentionValues, RetentionLabel);

            LanguageBox.Items.Clear();
            LanguageBox.Items.Add(new LanguageChoice { Id = "", Text = Loc.T("LanguageAuto") });
            foreach (var l in Loc.Languages) LanguageBox.Items.Add(new LanguageChoice { Id = l.Id, Text = l.Name });
            LanguageBox.SelectedItem = LanguageBox.Items.Cast<LanguageChoice>().First(c => c.Id == Loc.Setting);
        }

        void LanguageBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || !(LanguageBox.SelectedItem is LanguageChoice c) || c.Id == Loc.Setting) return;
            // Not from inside the event: switching language refills this very list
            Dispatcher.BeginInvoke(new Action(() => Loc.Set(c.Id)));
        }

        /// <summary>
        /// The language changed. The {l:Tr} texts of the XAML have already followed; this redoes the texts
        /// that code produced. Settings on screen and the unsaved-changes state are not touched.
        /// </summary>
        void Relocalize()
        {
            bool was = _loading; _loading = true;
            try
            {
                LocalizeChoices();
                _from.Relocalize(); _to.Relocalize(); _yearlyDate.Relocalize();
            }
            finally { _loading = was; }

            ReloadAddons(null);
            YearlyItems.Items.Refresh();
            SkipItems.Items.Refresh();
            AppItems.Items.Refresh();
            RefreshHolidays();
            UpdateSkipCount();
            UpdateInstallButton();
            UpdateStatus();
            LocalizeAbout();
            PageTitle.Text = Loc.T(NavKeys[Math.Max(0, Array.FindIndex(Navs, n => n.IsChecked == true))]);
            if (PageLog.Visibility == Visibility.Visible) LoadLog();
        }

        // ================================================================== about

        /// <summary>The version set in WorkAppsScheduler.csproj (&lt;Version&gt;), for example 1.0.0.</summary>
        static Version AppVersion => typeof(MainWindow).Assembly.GetName().Version;

        sealed class AboutRule
        {
            public string Glyph { get; set; }
            public string Text { get; set; }
        }

        const string GitHubProfileUrl = "https://github.com/LightDestory";
        const string ProjectRepoUrl = "https://github.com/LightDestory/WorkAppsScheduler";

        void GitHubProfile_Click(object sender, RoutedEventArgs e) => OpenUrl(GitHubProfileUrl);
        void ProjectRepo_Click(object sender, RoutedEventArgs e) => OpenUrl(ProjectRepoUrl);

        /// <summary>Opens a web page in the default browser.</summary>
        async void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) { await MessageAsync(Loc.T("OpenLinkFailed"), url + "\n\n" + ex.Message); }
        }

        /// <summary>
        /// The largest frame of the app icon (256 px). WPF would show an .ico through its first, smallest frame,
        /// which looks blurry at 64 px; scaling the largest one down keeps it sharp at any display scale.
        /// </summary>
        static ImageSource LargestAppIcon()
        {
            try
            {
                var decoder = new IconBitmapDecoder(new Uri("pack://application:,,,/Assets/app.ico"),
                                                    BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                return decoder.Frames.OrderByDescending(f => f.PixelWidth).FirstOrDefault();
            }
            catch { return null; } // no picture rather than no About page
        }

        /// <summary>The version texts and the list of rules on the About page, in the current language.</summary>
        void LocalizeAbout()
        {
            VersionText.Text = Loc.T("Version", AppVersion.ToString(2));
            AboutVersionText.Text = Loc.T("Version", AppVersion.ToString(3));
            AboutRules.ItemsSource = new[]
            {
                new AboutRule { Glyph = "\uE787", Text = Loc.T("AboutRuleWorkDays") },
                new AboutRule { Glyph = "\uE7C1", Text = Loc.T("AboutRuleHolidays") },
                new AboutRule { Glyph = "\uE709", Text = Loc.T("AboutRuleDaysOff") },
                new AboutRule { Glyph = "\uE823", Text = Loc.T("AboutRuleCutoff") },
            };
        }

        // ================================================================== settings <-> UI

        void LoadSettings()
        {
            Config cfg = Config.Default();
            cfg.HolidayAddon = AddonCatalog.DefaultId(_addons); // first run: the add-on of the Windows region, if any
            string error = null;
            if (File.Exists(Installer.ConfigPath))
            {
                try { cfg = Config.Load(Installer.ConfigPath); }
                catch (Exception ex) { error = ex.Message; }
            }
            ShowConfig(cfg);
            if (error != null)
                Dispatcher.BeginInvoke(new Action(async () =>
                    await MessageAsync(Loc.T("SettingsErrorTitle"), Loc.T("SettingsErrorText") + "\n\n" + error)));
        }

        static void Select(ComboBox box, int value, Func<int, string> label)
        {
            var match = box.Items.OfType<Choice>().FirstOrDefault(c => c.Value == value);
            if (match == null)
            {
                match = new Choice { Value = value, Text = label(value) };
                int i = 0;
                while (i < box.Items.Count && ((Choice)box.Items[i]).Value < value) i++;
                box.Items.Insert(i, match);
            }
            box.SelectedItem = match;
        }

        void ShowConfig(Config c)
        {
            _loading = true;
            for (int i = 0; i < 7; i++) _days[i].IsChecked = c.WorkDays.Contains(DayNames[i], StringComparer.OrdinalIgnoreCase);
            Select(CutoffBox, Math.Max(1, Math.Min(24, c.CutoffHour)), CutoffLabel);
            Select(DelayBox, Math.Max(0, c.DelaySeconds), DelayLabel);
            Select(RetentionBox, Math.Max(1, c.LogRetentionDays), RetentionLabel);
            SelectAddon(c.HolidayAddon, c.HolidayRegion);

            _yearly.Clear();
            foreach (var md in c.YearlyDaysOff.Where(md => HolidayEngine.Resolve(new HolidayRule { Date = md }, 2024) != null))
                _yearly.Add(new YearlyRow { MonthDay = md });

            _skip.Clear();
            foreach (var s in c.SkipDates)
                if (DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    _skip.Add(new DateRow { Date = d });

            _apps.Clear();
            foreach (var a in c.Apps) _apps.Add(MakeRow(a));
            NoAppsCard.Visibility = _apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            _loading = false;
            RefreshHolidays();
            UpdateSkipCount();
            SetDirty(false);
        }

        Config CurrentConfig()
        {
            return new Config
            {
                WorkDays = DayNames.Where((d, i) => _days[i].IsChecked == true).ToList(),
                CutoffHour = (CutoffBox.SelectedItem as Choice)?.Value ?? 18,
                HolidayAddon = (AddonBox.SelectedItem as AddonChoice)?.Id ?? "",
                HolidayRegion = (RegionBox.SelectedItem as RegionChoice)?.Name ?? "",
                YearlyDaysOff = _yearly.Select(y => y.MonthDay).ToList(),
                SkipDates = _skip.Select(d => d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList(),
                Apps = _apps.Select(r => r.Entry.Clone()).ToList(),
                DelaySeconds = (DelayBox.SelectedItem as Choice)?.Value ?? 10,
                LogRetentionDays = (RetentionBox.SelectedItem as Choice)?.Value ?? 7,
            };
        }

        void AnyChanged(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            SetDirty(true);
            if (sender is ToggleButton) RefreshHolidays(); // work days change which holidays are dimmed
        }

        void SetDirty(bool dirty)
        {
            _dirty = dirty;
            Title = (dirty ? "• " : "") + "Work Apps Scheduler";
            UpdateStatus();
        }

        // ================================================================== navigation

        void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (PageAbout == null) return; // during InitializeComponent
            var pages = Pages;
            int index = Array.IndexOf(Navs, sender);
            for (int i = 0; i < pages.Length; i++) pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            PageTitle.Text = Loc.T(NavKeys[index]);
            if (pages[index] == PageLog) LoadLog();

            // Subtle entrance animation, like Windows 11 page navigation
            var page = pages[index];
            page.RenderTransform = new TranslateTransform(0, 24);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            page.RenderTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(250)) { EasingFunction = ease });
            page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        }

        // The side menu and its pages, in the same order as NavKeys
        RadioButton[] Navs => new[] { NavSchedule, NavHolidays, NavApps, NavLog, NavAbout };
        FrameworkElement[] Pages => new FrameworkElement[] { PageSchedule, PageHolidays, PageApps, PageLog, PageAbout };

        public void ShowPage(int index) { if (index >= 0 && index < Navs.Length) Navs[index].IsChecked = true; }

        void OpenStartupSettings_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true }); } catch { }
        }

        // ================================================================== holidays

        void HolidaySettingChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            SetDirty(true);
            RefreshHolidays();
        }

        AddonInfo SelectedAddon => (AddonBox.SelectedItem as AddonChoice)?.Info;

        /// <summary>Reloads built-in and imported add-ons, keeping (or setting) the selection.</summary>
        void ReloadAddons(string selectId)
        {
            _addonProblems = new List<string>();
            try { _addons = AddonCatalog.LoadAll(_addonProblems); }
            catch (Exception ex) { _addons = new List<AddonInfo>(); _addonProblems.Add(ex.Message); }
            _addons = _addons.OrderBy(i => i.DisplayName, StringComparer.Create(Loc.Culture, true)).ToList(); // built-in names are translated
            bool was = _loading; _loading = true;
            string keepRegion = (RegionBox.SelectedItem as RegionChoice)?.Name ?? "";
            selectId ??= (AddonBox.SelectedItem as AddonChoice)?.Id ?? "";
            AddonBox.Items.Clear();
            AddonBox.Items.Add(new AddonChoice { Id = "", Text = Loc.T("NoneCountry") });
            foreach (var i in _addons)
                AddonBox.Items.Add(new AddonChoice { Info = i, Id = i.Addon.Id, Text = i.BuiltIn ? i.DisplayName : Loc.T("AddonImported", i.DisplayName) });
            _loading = was;
            SelectAddon(selectId, keepRegion);
        }

        void SelectAddon(string id, string region)
        {
            bool was = _loading; _loading = true;
            var choices = AddonBox.Items.Cast<AddonChoice>().ToList();
            var sel = choices.FirstOrDefault(c => string.Equals(c.Id, id ?? "", StringComparison.OrdinalIgnoreCase));
            if (sel == null)
            {
                // Settings name an add-on this PC doesn't have (for example settings copied from another PC)
                sel = new AddonChoice { Id = id, Text = Loc.T("AddonNotFound", id) };
                AddonBox.Items.Add(sel);
            }
            AddonBox.SelectedItem = sel;
            FillRegions(region);
            _loading = was;
            UpdateAddonInfo();
        }

        void FillRegions(string region)
        {
            bool was = _loading; _loading = true;
            var addon = SelectedAddon?.Addon;
            RegionBox.Items.Clear();
            RegionBox.Items.Add(new RegionChoice { Name = "", Text = Loc.T("NoneRegion") });
            if (addon != null)
                foreach (var g in addon.Regions)
                    RegionBox.Items.Add(new RegionChoice { Name = g.Name, Text = SelectedAddon.RegionNote(g) is string note && note.Length > 0 ? $"{g.Name}  ·  {note}" : g.Name });
            var match = RegionBox.Items.Cast<RegionChoice>().FirstOrDefault(r => string.Equals(r.Name, region ?? "", StringComparison.OrdinalIgnoreCase));
            if (match == null)
            {
                match = new RegionChoice { Name = region, Text = Loc.T("RegionNotInAddon", region) };
                RegionBox.Items.Add(match);
            }
            RegionBox.SelectedItem = match;
            RegionCard.Visibility = addon != null && addon.Regions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            RegionTitle.Text = string.IsNullOrWhiteSpace(SelectedAddon?.DisplayRegionLabel) ? Loc.T("Region") : SelectedAddon.DisplayRegionLabel;
            _loading = was;
        }

        void AddonBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            FillRegions(""); // regions belong to an add-on: start from None
            UpdateAddonInfo();
            HolidaySettingChanged(sender, e);
        }

        void UpdateAddonInfo()
        {
            if (AddonInfoText == null) return;
            var info = SelectedAddon;
            string text;
            if (info == null)
                text = (AddonBox.SelectedItem as AddonChoice)?.Id is string id && id.Length > 0
                    ? Loc.T("AddonMissingInfo", id)
                    : Loc.N("AddonsAvailable", _addons.Count, _addons.Count, string.Join(", ", _addons.Select(a => a.DisplayName)));
            else
            {
                // Short sentences joined by spaces, so that every language can word and order its own
                var a = info.Addon;
                string label = info.DisplayRegionLabel;
                var parts = new List<string> { Loc.N("AddonInfoHolidays", a.Holidays.Count, info.DisplayName, a.Holidays.Count) };
                if (a.Regions.Count > 0)
                    parts.Add(string.IsNullOrEmpty(label) ? Loc.N("AddonInfoRegions", a.Regions.Count)
                                                          : Loc.N("AddonInfoChoices", a.Regions.Count, a.Regions.Count, label));
                parts.Add(info.BuiltIn ? Loc.T("AddonInfoBuiltIn") : Loc.T("AddonInfoImported", info.Source));
                if (!info.BuiltIn && !string.IsNullOrEmpty(a.Author)) parts.Add(Loc.T("AddonInfoAuthor", a.Author));
                text = string.Join(" ", parts);
                if (!string.IsNullOrEmpty(info.DisplayDescription)) text += "\n" + info.DisplayDescription;
            }
            if (_addonProblems.Count > 0) text += "\n" + Loc.T("AddonSkippedFiles", string.Join("; ", _addonProblems));
            AddonInfoText.Text = text;
            ExportAddonButton.IsEnabled = info != null;
            RemoveAddonButton.IsEnabled = info != null && !info.BuiltIn;
        }

        async void ImportAddon_Click(object sender, RoutedEventArgs e)
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = Loc.T("AddonFileType") + " (*.json)|*.json|" + Loc.T("AllFiles") + "|*.*", Title = Loc.T("ImportTitle") };
            if (d.ShowDialog(this) != true) return;
            AddonInfo info;
            try { info = AddonCatalog.Import(d.FileName); }
            catch (Exception ex) { await MessageAsync(Loc.T("ImportFailed"), ex.Message); return; }
            ReloadAddons(info.Addon.Id);
            SetDirty(true);
            RefreshHolidays();
            await MessageAsync(Loc.T("ImportedTitle", info.DisplayName), Loc.T("ImportedText", info.Source, Loc.T(InstallKey)));
        }

        async void ExportAddon_Click(object sender, RoutedEventArgs e)
        {
            var info = SelectedAddon; if (info == null) return;
            var d = new Microsoft.Win32.SaveFileDialog { Filter = Loc.T("AddonFileType") + " (*.json)|*.json", FileName = info.Addon.Id + ".json", Title = Loc.T("ExportTitle") };
            if (d.ShowDialog(this) != true) return;
            try { File.WriteAllText(d.FileName, info.Json, new UTF8Encoding(true)); }
            catch (Exception ex) { await MessageAsync(Loc.T("ExportFailed"), ex.Message); }
        }

        async void RemoveAddon_Click(object sender, RoutedEventArgs e)
        {
            var info = SelectedAddon; if (info == null || info.BuiltIn) return;
            bool hasBuiltIn = typeof(MainWindow).Assembly.GetManifestResourceNames().Contains("Addons." + info.Addon.Id + ".json");
            if (await ShowDialogAsync(Loc.T("RemoveTitle", info.DisplayName),
                    Text(Loc.T("RemoveAddonText", info.Source) + (hasBuiltIn ? " " + Loc.T("RemoveAddonBuiltIn") : "")),
                    Loc.T("Remove"), null, Loc.T("Cancel")) != DialogChoice.Primary) return;
            try { AddonCatalog.Remove(info); }
            catch (Exception ex) { await MessageAsync(Loc.T("RemoveAddonFailed"), ex.Message); return; }
            ReloadAddons(hasBuiltIn ? info.Addon.Id : "");
            SetDirty(true);
            RefreshHolidays();
        }

        void AddYearly_Click(object sender, RoutedEventArgs e)
        {
            string md = _yearlyDate.SelectedDate.ToString("MM-dd", CultureInfo.InvariantCulture);
            if (_yearly.Any(y => y.MonthDay == md)) return;
            var all = _yearly.Select(y => y.MonthDay).Concat(new[] { md }).OrderBy(x => x, StringComparer.Ordinal).ToList();
            _yearly.Clear();
            foreach (var x in all) _yearly.Add(new YearlyRow { MonthDay = x });
            HolidaySettingChanged(sender, e);
        }

        void RemoveYearly_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is YearlyRow r) { _yearly.Remove(r); HolidaySettingChanged(sender, e); }
        }

        void PrevYear_Click(object sender, RoutedEventArgs e) { _year--; RefreshHolidays(); }
        void NextYear_Click(object sender, RoutedEventArgs e) { _year++; RefreshHolidays(); }

        void RefreshHolidays()
        {
            if (YearText == null || AddonBox == null) return;
            YearText.Text = _year.ToString();
            var cfg = CurrentConfig();
            var days = new List<Holiday>();
            if (SelectedAddon != null) days.AddRange(HolidayEngine.Compute(SelectedAddon.Addon, cfg.HolidayRegion, _year));
            foreach (var md in cfg.YearlyDaysOff)
                if (HolidayEngine.Resolve(new HolidayRule { Date = md }, _year) is DateTime d) days.Add(new Holiday { Date = d, Name = Loc.T("YearlyDayOff") });

            var rows = new List<HolidayRow>();
            foreach (var h in days.OrderBy(x => x.Date))
            {
                bool dayOff = !cfg.WorkDays.Contains(h.Date.DayOfWeek.ToString());
                rows.Add(new HolidayRow
                {
                    DateText = h.Date.ToString(Loc.T("FmtDayMonth"), Loc.Culture),
                    DayText = Loc.Culture.TextInfo.ToTitleCase(h.Date.ToString("dddd", Loc.Culture)),
                    Name = h.Name,
                    Note = dayOff ? Loc.T("AlreadyDayOff") : "",
                    Opacity = dayOff ? 0.5 : 1,
                });
            }
            HolidayItems.ItemsSource = rows;
            NoHolidaysText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void AddDaysOff_Click(object sender, RoutedEventArgs e)
        {
            DateTime a = _from.SelectedDate, b = _to.SelectedDate;
            if (b < a) (a, b) = (b, a);
            if ((b - a).TotalDays > 366) { _ = MessageAsync(Loc.T("RangeTooLongTitle"), Loc.T("RangeTooLongText")); return; }
            var all = new HashSet<DateTime>(_skip.Select(r => r.Date));
            for (var d = a; d <= b; d = d.AddDays(1)) all.Add(d);
            SetSkipDates(all);
            SetDirty(true);
        }

        void SetSkipDates(IEnumerable<DateTime> dates)
        {
            _skip.Clear();
            foreach (var d in dates.OrderBy(x => x)) _skip.Add(new DateRow { Date = d });
        }

        void RemoveDay_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is DateRow r) { _skip.Remove(r); SetDirty(true); }
        }

        void RemovePast_Click(object sender, RoutedEventArgs e)
        {
            var past = _skip.Where(r => r.Date < DateTime.Today).ToList();
            if (past.Count == 0) return;
            foreach (var r in past) _skip.Remove(r);
            SetDirty(true);
        }

        void UpdateSkipCount()
        {
            if (SkipCountText == null) return;
            int n = _skip.Count, upcoming = _skip.Count(r => r.Date >= DateTime.Today);
            SkipCountText.Text = n == 0 ? Loc.T("SkipCountNone") : Loc.N("SkipCount", n, n, upcoming);
        }

        // ================================================================== apps

        static AppRow MakeRow(AppEntry a) => new AppRow { Entry = a, Icon = ShellIcons.For(a) };

        static AppRow RowOf(object sender) => (sender as FrameworkElement)?.Tag as AppRow;

        async void AddFromStart_Click(object sender, RoutedEventArgs e)
        {
            var picked = await PickFromStartMenuAsync();
            if (picked == null || picked.Count == 0) return;
            foreach (var a in picked) _apps.Add(MakeRow(a));
            SetDirty(true);
        }

        async void AddProgram_Click(object sender, RoutedEventArgs e)
        {
            var a = await EditAppAsync(null);
            if (a == null) return;
            _apps.Add(MakeRow(a));
            SetDirty(true);
        }

        async void EditApp_Click(object sender, RoutedEventArgs e)
        {
            var row = RowOf(sender); if (row == null) return;
            var a = await EditAppAsync(row.Entry);
            if (a == null) return;
            _apps[_apps.IndexOf(row)] = MakeRow(a);
            SetDirty(true);
        }

        void MoveUp_Click(object sender, RoutedEventArgs e) => Move(RowOf(sender), -1);
        void MoveDown_Click(object sender, RoutedEventArgs e) => Move(RowOf(sender), 1);

        void Move(AppRow row, int delta)
        {
            if (row == null) return;
            int i = _apps.IndexOf(row), j = i + delta;
            if (j < 0 || j >= _apps.Count) return;
            _apps.Move(i, j);
            SetDirty(true);
        }

        async void RemoveApp_Click(object sender, RoutedEventArgs e)
        {
            var row = RowOf(sender); if (row == null) return;
            if (await ShowDialogAsync(Loc.T("RemoveTitle", row.Name), Text(Loc.T("RemoveAppText")),
                                      Loc.T("Remove"), null, Loc.T("Cancel")) != DialogChoice.Primary) return;
            _apps.Remove(row);
            SetDirty(true);
        }

        async void LaunchApp_Click(object sender, RoutedEventArgs e)
        {
            var row = RowOf(sender); if (row == null) return;
            try { Installer.Launch(row.Entry); }
            catch (Exception ex) { await MessageAsync(Loc.T("StartFailed", row.Name), ex.Message); }
        }

        // ================================================================== log

        void LoadLog()
        {
            // The script writes the log in English whatever the language of the app: the other languages say so
            string note = Loc.T("LogEnglishNote");
            LogCaption.Text = Loc.T("LogCaption", RetentionLabel((RetentionBox.SelectedItem as Choice)?.Value ?? 7)) + (note.Length > 0 ? " " + note : "");
            try
            {
                string text = File.Exists(Installer.LogPath) ? File.ReadAllText(Installer.LogPath, Encoding.UTF8).TrimEnd() : "";
                LogBox.Text = text.Length > 0 ? text : Loc.T("LogEmpty");
                LogBox.ScrollToEnd();
            }
            catch (Exception ex) { LogBox.Text = Loc.T("LogReadFailed", ex.Message); }
        }

        void RefreshLog_Click(object sender, RoutedEventArgs e) => LoadLog();

        async void ClearLog_Click(object sender, RoutedEventArgs e)
        {
            if (!File.Exists(Installer.LogPath)) return;
            if (await ShowDialogAsync(Loc.T("ClearLogTitle"), Text(Loc.T("ClearLogText")), Loc.T("Clear"), null, Loc.T("Cancel")) != DialogChoice.Primary) return;
            try { File.WriteAllText(Installer.LogPath, ""); LoadLog(); }
            catch (Exception ex) { await MessageAsync(Loc.T("ClearLogFailed"), ex.Message); }
        }

        async void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (Directory.Exists(Installer.InstallDir)) Process.Start("explorer.exe", "\"" + Installer.InstallDir + "\"");
            else await MessageAsync(Loc.T("NotInstalledYetTitle"), Loc.T("NotInstalledYetText"));
        }

        // ================================================================== install / status

        async Task RefreshStateAsync()
        {
            try { _state = await Task.Run(() => Installer.GetState()); }
            catch { _state = InstallState.NotInstalled; }
            UpdateInstallButton();
            UninstallButton.IsEnabled = _state != InstallState.NotInstalled;
            UpdateStatus();
        }

        /// <summary>The text key of the main button: Install, Save or Update.</summary>
        string InstallKey => _state == InstallState.Installed ? "Save" : _state == InstallState.NotInstalled ? "Install" : "Update";

        void UpdateInstallButton()
        {
            InstallButton.Content = Loc.T(InstallKey);
            // Button texts changed width (new state or language): re-check the footer once the layout has them
            Dispatcher.BeginInvoke(new Action(() => Footer_SizeChanged(null, null)), System.Windows.Threading.DispatcherPriority.Loaded);
            InstallButton.Tag = _state == InstallState.Installed ? "\uE74E" : _state == InstallState.NotInstalled ? "\uE896" : "\uE72C";
        }

        void UpdateStatus()
        {
            if (StatusBar == null) return;
            string sev, title, msg;
            switch (_state)
            {
                case InstallState.Installed: sev = "Success"; title = Loc.T("StatusInstalled"); msg = Loc.T("StatusInstalledMsg"); break;
                case InstallState.OldVersion: sev = "Warning"; title = Loc.T("StatusUpdateAvailable"); msg = Loc.T("StatusUpdateMsg"); break;
                case InstallState.FilesWithoutTask: sev = "Warning"; title = Loc.T("StatusTaskMissing"); msg = Loc.T("StatusTaskMissingMsg"); break;
                default: sev = "Neutral"; title = Loc.T("StatusNotInstalled"); msg = Loc.T("StatusNotInstalledMsg"); break;
            }
            if (_dirty && _state != InstallState.NotInstalled) { sev = "Warning"; msg = Loc.T("StatusUnsaved"); }
            if (_busy) { sev = "Neutral"; msg = Loc.T("StatusWorking"); }
            SetInfo(sev, title, msg);
            NavStatus.Text = _state == InstallState.Installed ? Loc.T("StatusInstalled") + (_dirty ? " · " + Loc.T("NavUnsaved") : "")
                           : _state == InstallState.NotInstalled ? Loc.T("StatusNotInstalled") : Loc.T("NavUpdateNeeded");
        }

        /// <summary>Width the status needs to stay readable next to the buttons (title and a few words per line).</summary>
        const double StatusMinWidth = 260;

        /// <summary>
        /// Puts the buttons under the status when both don't fit on one row: in a narrow window, or in a language
        /// with long button texts. Otherwise the status would be squeezed to a column one letter wide.
        /// </summary>
        void Footer_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            FooterButtons.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            bool stack = Footer.ActualWidth < FooterButtons.DesiredSize.Width + StatusMinWidth;
            Grid.SetRow(FooterButtons, stack ? 1 : 0);
            Grid.SetColumn(FooterButtons, stack ? 0 : 1);
            Grid.SetColumnSpan(FooterButtons, stack ? 2 : 1);
            Grid.SetColumnSpan(StatusBar, stack ? 2 : 1);
            FooterButtons.Margin = new Thickness(0, stack ? 12 : 0, 0, 0);
            StatusBar.Margin = new Thickness(0, 0, stack ? 0 : 16, 0);
        }

        void SetInfo(string severity, string title, string message)
        {
            StatusBar.SetResourceReference(Border.BackgroundProperty, "Info" + severity + "Bg");
            StatusDot.SetResourceReference(Shape.FillProperty, "Info" + severity + "Icon");
            StatusGlyph.Text = severity == "Success" ? "\uE73E" : severity == "Warning" ? "!" : "i";
            StatusGlyph.FontFamily = severity == "Success" ? (FontFamily)FindResource("IconFont") : new FontFamily("Segoe UI");
            StatusGlyph.FontSize = severity == "Success" ? 9 : 11;
            StatusTitle.Text = title;
            StatusMessage.Text = message;
        }

        void SetBusy(bool busy)
        {
            _busy = busy;
            InstallButton.IsEnabled = TestButton.IsEnabled = !busy;
            UninstallButton.IsEnabled = !busy && _state != InstallState.NotInstalled;
            Cursor = busy ? Cursors.AppStarting : null;
            UpdateStatus();
        }

        async void Install_Click(object sender, RoutedEventArgs e) => await InstallAsync();

        async Task<bool> InstallAsync()
        {
            var cfg = CurrentConfig();
            var warnings = new List<string>();
            if (cfg.WorkDays.Count == 0) warnings.Add(Loc.T("WarnNoWorkDay"));
            if (cfg.Apps.Count == 0) warnings.Add(Loc.T("WarnNoApps"));
            if (cfg.HolidayAddon.Length > 0 && SelectedAddon == null)
                warnings.Add(Loc.T("WarnAddonMissing", cfg.HolidayAddon));
            if (warnings.Count > 0 &&
                await ShowDialogAsync(Loc.T("SaveAnywayTitle"), Text(string.Join("\n", warnings)), Loc.T("SaveAnyway"), null, Loc.T("Cancel")) != DialogChoice.Primary)
                return false;

            SetBusy(true);
            try
            {
                var addon = SelectedAddon;
                await Task.Run(() => Installer.Install(cfg, addon));
                SetDirty(false);
                await RefreshStateAsync();
                return true;
            }
            catch (Exception ex)
            {
                await MessageAsync(Loc.T("InstallFailed"), ex.Message);
                return false;
            }
            finally { SetBusy(false); }
        }

        async void Uninstall_Click(object sender, RoutedEventArgs e)
        {
            var body = new StackPanel();
            body.Children.Add(Text(Loc.T("UninstallText1")));
            body.Children.Add(new TextBlock { Text = Installer.InstallDir, FontFamily = (FontFamily)FindResource("MonoFont"), FontSize = 12.5,
                                              Margin = new Thickness(0, 10, 0, 10), TextWrapping = TextWrapping.Wrap });
            body.Children.Add(Text(Loc.T("UninstallText2")));
            if (await ShowDialogAsync(Loc.T("UninstallTitle"), body, Loc.T("Uninstall"), null, Loc.T("Cancel")) != DialogChoice.Primary) return;

            SetBusy(true);
            try
            {
                await Task.Run(() => Installer.Uninstall());
                await RefreshStateAsync();
                SetDirty(true);
                if (PageLog.Visibility == Visibility.Visible) LoadLog();
            }
            catch (Exception ex) { await MessageAsync(Loc.T("UninstallFailed"), ex.Message); await RefreshStateAsync(); }
            finally { SetBusy(false); }
        }

        async void Test_Click(object sender, RoutedEventArgs e) => await TestDateAsync();

        void OnClosing(object sender, CancelEventArgs e)
        {
            if (_allowClose || !_dirty) return;
            e.Cancel = true;
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                if (DialogLayer.Visibility == Visibility.Visible) return;
                var r = await ShowDialogAsync(Loc.T(_state == InstallState.NotInstalled ? "CloseInstallTitle" : "CloseSaveTitle"),
                                              Text(Loc.T(_state == InstallState.NotInstalled ? "CloseInstallText" : "CloseSaveText")),
                                              Loc.T(_state == InstallState.NotInstalled ? "Install" : "Save"), Loc.T("DontSave"), Loc.T("Cancel"));
                if (r == DialogChoice.Primary && !await InstallAsync()) return;
                if (r == DialogChoice.None) return;
                _allowClose = true;
                Close();
            }));
        }
    }
}

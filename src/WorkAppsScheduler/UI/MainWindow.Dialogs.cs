using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace WorkAppsScheduler
{
    public enum DialogChoice { None, Primary, Secondary }

    public partial class MainWindow
    {
        TaskCompletionSource<DialogChoice> _dialogTcs;
        Func<bool> _dialogCanAccept;

        // ================================================================== dialog host

        /// <summary>Shows a Windows 11 ContentDialog over the window. Close (Esc) returns None.</summary>
        public Task<DialogChoice> ShowDialogAsync(string title, object content, string primary, string secondary, string close,
                                                  Func<bool> canAccept = null)
        {
            _dialogTcs?.TrySetResult(DialogChoice.None);
            var tcs = _dialogTcs = new TaskCompletionSource<DialogChoice>();
            _dialogCanAccept = canAccept;

            DialogTitle.Text = title;
            DialogContent.Content = content;
            Configure(DialogPrimary, primary, DialogChoice.Primary);
            Configure(DialogSecondary, secondary, DialogChoice.Secondary);
            Configure(DialogClose, close, DialogChoice.None);
            // A lone "Close" button sits in the right half, like WinUI: keep an empty (Hidden) cell on its left
            if (string.IsNullOrEmpty(primary) && string.IsNullOrEmpty(secondary)) DialogPrimary.Visibility = Visibility.Hidden;
            // Spacing between the buttons that take a cell
            var cells = new[] { DialogPrimary, DialogSecondary, DialogClose }.Where(b => b.Visibility != Visibility.Collapsed).ToList();
            for (int i = 0; i < cells.Count; i++)
                cells[i].Margin = new Thickness(i == 0 ? 0 : 4, 0, i == cells.Count - 1 ? 0 : 4, 0);
            DialogButtons.Columns = cells.Count;
            RefreshPrimary();

            DialogLayer.Visibility = Visibility.Visible;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            DialogScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.05, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            DialogScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.05, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            DialogCard.RenderTransformOrigin = new Point(0.5, 0.5);
            DialogLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));

            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                var first = FindFocusable(DialogContent) ?? (UIElement)(DialogPrimary.Visibility == Visibility.Visible ? DialogPrimary : DialogClose);
                first.Focus();
            }));
            return tcs.Task;
        }

        void Configure(Button b, string text, DialogChoice choice)
        {
            b.Content = text;
            b.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            b.Tag = choice;
            b.Click -= DialogButton_Click;
            b.Click += DialogButton_Click;
        }

        void DialogButton_Click(object sender, RoutedEventArgs e) => CloseDialog((DialogChoice)((Button)sender).Tag);

        /// <summary>Re-evaluates whether the primary button is enabled (call when dialog content changes).</summary>
        void RefreshPrimary() => DialogPrimary.IsEnabled = _dialogCanAccept?.Invoke() ?? true;

        void CloseDialog(DialogChoice choice)
        {
            if (_dialogTcs == null) return;
            if (choice == DialogChoice.Primary && !(_dialogCanAccept?.Invoke() ?? true)) return;
            var tcs = _dialogTcs; _dialogTcs = null;
            DialogLayer.Visibility = Visibility.Collapsed;
            DialogContent.Content = null;
            tcs.TrySetResult(choice);
        }

        void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (DialogLayer.Visibility != Visibility.Visible) return;
            if (e.Key == Key.Escape) { CloseDialog(DialogChoice.None); e.Handled = true; }
            else if (e.Key == Key.Enter && !(Keyboard.FocusedElement is Button) && DialogPrimary.Visibility == Visibility.Visible)
            { CloseDialog(DialogChoice.Primary); e.Handled = true; }
        }

        static UIElement FindFocusable(DependencyObject root)
        {
            if (root == null) return null;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                if (c is TextBox t && t.IsEnabled && !t.IsReadOnly && t.IsVisible) return t;
                var deeper = FindFocusable(c);
                if (deeper != null) return deeper;
            }
            return null;
        }

        static TextBlock Text(string s) => new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, MaxWidth = 560 };

        TextBlock Label(string s, double top = 0) => new TextBlock { Text = s, Margin = new Thickness(0, top, 0, 6) };

        Task MessageAsync(string title, string message) => ShowDialogAsync(title, Text(message), null, null, Loc.T("Close"));

        // ================================================================== edit app

        async Task<AppEntry> EditAppAsync(AppEntry existing)
        {
            var name = new TextBox { Text = existing?.Name ?? "", Tag = Loc.T("AppNameHint") };
            var path = new TextBox { Text = existing?.Path ?? "", Tag = @"C:\Program Files\...\app.exe" };
            var args = new TextBox { Text = existing?.Args ?? "", Tag = Loc.T("Optional") };
            var minimized = new CheckBox
            {
                Style = (Style)FindResource("ToggleSwitch"), IsChecked = existing?.Minimized ?? false,
                VerticalAlignment = VerticalAlignment.Center,
            };
            System.Windows.Automation.AutomationProperties.SetName(minimized, Loc.T("AppMinimized"));
            var browse = new Button { Content = Loc.T("Browse"), Margin = new Thickness(8, 0, 0, 0) };
            browse.Click += (s, e) =>
            {
                var d = new Microsoft.Win32.OpenFileDialog
                {
                    Filter = Loc.T("ProgramFilter") + "|*.exe;*.lnk;*.bat;*.cmd|" + Loc.T("AllFiles") + "|*.*",
                    DereferenceLinks = false, Title = Loc.T("ChooseProgram"),
                };
                if (d.ShowDialog(this) != true) return;
                path.Text = Installer.Shorten(d.FileName);
                if (string.IsNullOrWhiteSpace(name.Text)) name.Text = System.IO.Path.GetFileNameWithoutExtension(d.FileName);
            };
            path.TextChanged += (s, e) => RefreshPrimary();

            var pathRow = new DockPanel();
            DockPanel.SetDock(browse, Dock.Right);
            pathRow.Children.Add(browse); pathRow.Children.Add(path);

            var body = new StackPanel { Width = 500 };
            body.Children.Add(Label(Loc.T("AppName")));
            body.Children.Add(name);
            body.Children.Add(Label(Loc.T("AppProgram"), 14));
            body.Children.Add(pathRow);
            body.Children.Add(Label(Loc.T("AppArgs"), 14));
            body.Children.Add(args);
            var minimizedRow = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            DockPanel.SetDock(minimized, Dock.Right);
            minimizedRow.Children.Add(minimized);
            minimizedRow.Children.Add(new TextBlock { Text = Loc.T("AppMinimized"), VerticalAlignment = VerticalAlignment.Center });
            body.Children.Add(minimizedRow);
            body.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Caption"), Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap, Text = Loc.T("AppMinimizedHint"),
            });
            body.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Caption"), Margin = new Thickness(0, 12, 0, 0),
                Text = Loc.T("ProgramHint"),
            });

            var r = await ShowDialogAsync(existing == null ? Loc.T("AddProgramTitle")
                                          : existing.Name.Length > 0 ? Loc.T("EditTitle", existing.Name) : Loc.T("EditProgramTitle"),
                                          body, Loc.T("Save"), null, Loc.T("Cancel"), () => path.Text.Trim().Length > 0);
            if (r != DialogChoice.Primary) return null;
            string n = name.Text.Trim();
            if (n.Length == 0) n = System.IO.Path.GetFileNameWithoutExtension(Environment.ExpandEnvironmentVariables(path.Text.Trim()));
            return new AppEntry { Name = n, Path = path.Text.Trim(), Args = args.Text.Trim(), Minimized = minimized.IsChecked == true };
        }

        // ================================================================== Start menu picker

        sealed class PickRow : INotifyPropertyChanged
        {
            public StartMenuApp App { get; set; }
            public string Name => App.Name;
            public string Id => App.AppID;
            ImageSource _icon;
            public ImageSource Icon { get => _icon; set { _icon = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon))); } }
            public event PropertyChangedEventHandler PropertyChanged;
        }

        static readonly Dictionary<string, ImageSource> IconCache = new Dictionary<string, ImageSource>();

        async Task<List<AppEntry>> PickFromStartMenuAsync()
        {
            var search = new TextBox { Tag = Loc.T("SearchApps") };
            var list = new ListBox { Height = 360, Width = 540, SelectionMode = SelectionMode.Extended, Margin = new Thickness(0, 10, 0, 0) };
            list.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse(@"
<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>
  <Grid>
    <Grid.ColumnDefinitions><ColumnDefinition Width='40'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
    <Image Source='{Binding Icon}' Width='24' Height='24' HorizontalAlignment='Left' RenderOptions.BitmapScalingMode='HighQuality'/>
    <StackPanel Grid.Column='1'>
      <TextBlock Text='{Binding Name}'/>
      <TextBlock Text='{Binding Id}' FontSize='12' Opacity='0.65' TextTrimming='CharacterEllipsis'/>
    </StackPanel>
  </Grid>
</DataTemplate>");
            var status = new TextBlock { Style = (Style)FindResource("Caption"), Margin = new Thickness(0, 10, 0, 0), Text = Loc.T("LoadingStart") };
            var body = new StackPanel();
            body.Children.Add(search); body.Children.Add(list); body.Children.Add(status);

            List<PickRow> all = new List<PickRow>();
            void Filter()
            {
                string f = search.Text.Trim();
                list.ItemsSource = all.Where(r => f.Length == 0 || r.Name.IndexOf(f, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
            }
            search.TextChanged += (s, e) => Filter();
            list.SelectionChanged += (s, e) =>
            {
                RefreshPrimary();
                status.Text = list.SelectedItems.Count == 0 ? Loc.T("SelectApps") : Loc.N("SelectedCount", list.SelectedItems.Count);
            };
            list.MouseDoubleClick += (s, e) => { if (list.SelectedItems.Count > 0) CloseDialog(DialogChoice.Primary); };

            var dialog = ShowDialogAsync(Loc.T("AddFromStart"), body, Loc.T("Add"), null, Loc.T("Cancel"), () => list.SelectedItems.Count > 0);

            try
            {
                var apps = await Task.Run(() => Installer.GetStartMenuApps());
                all = apps.Select(a => new PickRow { App = a }).ToList();
                Filter();
                status.Text = Loc.N("StartAppsCount", all.Count);
                // Load icons gradually in the background so the list stays responsive
                foreach (var row in all)
                {
                    if (dialog.IsCompleted) break;
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (!IconCache.TryGetValue(row.Id, out var icon))
                            IconCache[row.Id] = icon = ShellIcons.For(Installer.FromStartMenu(row.App));
                        row.Icon = icon;
                    }, DispatcherPriority.Background);
                }
            }
            catch (Exception ex) { status.Text = Loc.T("StartReadFailed", ex.Message); }

            if (await dialog != DialogChoice.Primary) return null;
            return list.SelectedItems.Cast<PickRow>().Select(r => Installer.FromStartMenu(r.App)).ToList();
        }

        // ================================================================== test a date

        /// <summary>Preview support (--dialog=edit|start|test|uninstall): opens a dialog without user input.</summary>
        public void DemoDialog(string name)
        {
            switch (name)
            {
                case "edit": _ = EditAppAsync(_apps.Count > 0 ? _apps[0].Entry : null); break;
                case "start": _ = PickFromStartMenuAsync(); break;
                case "test": _ = TestDateAsync(DateTime.Today.AddDays(1).AddHours(9)); break;
                case "uninstall": Uninstall_Click(null, null); break;
            }
        }

        async Task TestDateAsync(DateTime? autoRun = null)
        {
            var date = new DateSelector(true, DateTime.Today);
            var hour = new ComboBox { MinWidth = 76, Width = 76, Margin = new Thickness(12, 0, 0, 0) };
            var minute = new ComboBox { MinWidth = 76, Width = 76, Margin = new Thickness(4, 0, 0, 0) };
            for (int h = 0; h < 24; h++) hour.Items.Add(h.ToString("00"));
            foreach (var m in new[] { "00", "15", "30", "45" }) minute.Items.Add(m);
            hour.SelectedIndex = DateTime.Now.Hour;
            minute.SelectedIndex = Math.Min(3, DateTime.Now.Minute / 15);
            var run = new Button { Content = Loc.T("RunTest"), Style = (Style)FindResource("AccentButton"), Margin = new Thickness(12, 0, 0, 0) };

            var row = new WrapPanel();
            row.Children.Add(date); row.Children.Add(hour); row.Children.Add(minute); row.Children.Add(run);
            var results = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
            var body = new StackPanel { Width = 560 };
            body.Children.Add(Text(Loc.T("TestIntro")));
            body.Children.Add(new Border { Height = 14 });
            body.Children.Add(row);
            body.Children.Add(results);

            if (autoRun is DateTime ar)
            {
                date.SelectedDate = ar.Date; hour.SelectedIndex = ar.Hour; minute.SelectedIndex = ar.Minute / 15;
                _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))));
            }

            run.Click += async (s, e) =>
            {
                run.IsEnabled = false;
                results.Children.Clear();
                results.Children.Add(new TextBlock { Text = Loc.T("Running"), Style = (Style)FindResource("Caption") });
                var when = date.SelectedDate.AddHours(hour.SelectedIndex).AddMinutes(minute.SelectedIndex * 15);
                var cfg = CurrentConfig();
                var addon = SelectedAddon;
                string output;
                try { output = await Task.Run(() => Installer.DryRun(cfg, addon, when)); }
                catch (Exception ex) { output = "FAILED: " + ex.Message; }
                ShowTestResults(results, output, when, addon);
                run.IsEnabled = true;
            };

            await ShowDialogAsync(Loc.T("TestDate"), body, null, null, Loc.T("Close"));
        }

        static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpper(s[0], Loc.Culture) + s.Substring(1);

        /// <summary>
        /// The reason the script gives after "Skipped:", in the language of the app. The script logs in English
        /// (see the Log calls under "Checks" in StartWorkApps.ps1); a text this doesn't recognize is shown as it is.
        /// </summary>
        static string TranslateSkipReason(string reason, DateTime when, AddonInfo addon)
        {
            string day = Capitalize(when.ToString(Loc.T("FmtLongDate"), Loc.Culture));
            if (reason.EndsWith(" is not a work day.")) return Loc.T("TestNotWorkDay", day);
            if (reason.EndsWith(" is a yearly day off.")) return Loc.T("TestYearly", day);
            if (reason.EndsWith(" is in your days off.")) return Loc.T("TestDayOff", day);

            // "<date> is a public holiday (<holiday>, <add-on name>)."
            const string holiday = " is a public holiday (";
            int start = reason.IndexOf(holiday, StringComparison.Ordinal);
            string end = ", " + addon?.Addon.Name + ").";
            if (start >= 0 && addon != null && reason.EndsWith(end))
            {
                string name = reason.Substring(start + holiday.Length, reason.Length - end.Length - start - holiday.Length);
                foreach (var (suffix, key) in new[] { (" (observed)", "HolidayObserved"), (" (substitute day)", "HolidaySubstitute") })
                    if (name.EndsWith(suffix)) name = Loc.T(key, name.Substring(0, name.Length - suffix.Length));
                return Loc.T("TestHoliday", day, name, addon.DisplayName);
            }

            var cutoff = System.Text.RegularExpressions.Regex.Match(reason, @"^it's (\d\d:\d\d), past the (\d+:00) cutoff\.$");
            return cutoff.Success ? Loc.T("TestCutoff", cutoff.Groups[1].Value, cutoff.Groups[2].Value) : reason;
        }

        void ShowTestResults(Panel results, string output, DateTime when, AddonInfo addon)
        {
            results.Children.Clear();
            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                              .Select(l => l.Replace("[dry run] ", "").Trim()).ToList();
            var starts = lines.Where(l => l.StartsWith("Would start:")).Select(l => l.Substring(12).Trim()).ToList();
            var skipped = lines.FirstOrDefault(l => l.StartsWith("Skipped:"));
            var problems = lines.Where(l => l.StartsWith("WARNING") || l.StartsWith("FAILED") || l.StartsWith("Errors")).ToList();

            if (skipped != null)
                results.Children.Add(InfoBar("Warning", Loc.T("TestNothingTitle"), TranslateSkipReason(skipped.Substring(8).Trim(), when, addon)));
            else if (starts.Count > 0)
            {
                results.Children.Add(InfoBar("Success", Loc.T("TestStartTitle"), Loc.N("TestStartCount", starts.Count)));
                foreach (var s in starts)
                {
                    var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 8, 0, 0) };
                    sp.Children.Add(new TextBlock { Text = "\uE768", Style = (Style)FindResource("Icon"), FontSize = 12, Margin = new Thickness(0, 1, 10, 0) });
                    sp.Children.Add(new TextBlock { Text = s, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 500 });
                    results.Children.Add(sp);
                }
            }
            foreach (var p in problems.Concat(lines.Count == 0 ? new[] { Loc.T("TestNoOutput") } : new string[0]))
                results.Children.Add(InfoBar("Error", Loc.T("Problem"), p));
        }

        Border InfoBar(string severity, string title, string message)
        {
            var dot = new System.Windows.Shapes.Ellipse { Width = 16, Height = 16 };
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Info" + severity + "Icon");
            var glyph = new TextBlock
            {
                Text = severity == "Success" ? "\uE73E" : severity == "Error" ? "\uE711" : "!",
                FontFamily = severity == "Warning" ? new FontFamily("Segoe UI") : (FontFamily)FindResource("IconFont"),
                FontSize = severity == "Warning" ? 11 : 8, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            glyph.SetResourceReference(TextBlock.ForegroundProperty, "OnAccent");
            var icon = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 12, 0) };
            icon.Children.Add(dot); icon.Children.Add(glyph);

            var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
            text.Inlines.Add(new System.Windows.Documents.Run(title) { FontWeight = FontWeights.SemiBold });
            text.Inlines.Add(new System.Windows.Documents.Run("   " + message));

            var dp = new DockPanel();
            DockPanel.SetDock(icon, Dock.Left);
            dp.Children.Add(icon); dp.Children.Add(text);
            var b = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 11, 14, 12), BorderThickness = new Thickness(1), Child = dp };
            b.SetResourceReference(Border.BackgroundProperty, "Info" + severity + "Bg");
            b.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
            return b;
        }
    }
}

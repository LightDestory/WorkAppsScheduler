using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WorkAppsScheduler
{
    // ------------------------------------------------------------------ list rows

    public class AppRow
    {
        public AppEntry Entry { get; set; }
        public string Name => string.IsNullOrWhiteSpace(Entry.Name) ? Entry.Path : Entry.Name;
        public string Detail
        {
            get
            {
                const string apps = @"shell:AppsFolder\";
                if (Entry.Path.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) && Entry.Args.StartsWith(apps, StringComparison.OrdinalIgnoreCase))
                    return Loc.T("StoreApp") + "  ·  " + Entry.Args.Substring(apps.Length);
                return string.IsNullOrEmpty(Entry.Args) ? Entry.Path : Entry.Path + "   " + Entry.Args;
            }
        }
        public ImageSource Icon { get; set; }
        public bool HasIcon => Icon != null;
    }

    public class DateRow
    {
        public DateTime Date { get; set; }
        public string Text => Date.ToString(Loc.T("FmtLongDate"), Loc.Culture);
        public string Note => Date < DateTime.Today ? Loc.T("Past") : Date == DateTime.Today ? Loc.T("Today") : "";
        public double Opacity => Date < DateTime.Today ? 0.55 : 1;
    }

    public class HolidayRow
    {
        public string DateText { get; set; }
        public string DayText { get; set; }
        public string Name { get; set; }
        public string Note { get; set; }
        public double Opacity { get; set; } = 1;
    }

    // ------------------------------------------------------------------ date picker

    /// <summary>
    /// Windows 11 style date picker: day / month / year segments (like WinUI's DatePicker),
    /// built from styled ComboBoxes so it follows the light/dark theme.
    /// </summary>
    public class DateSelector : StackPanel
    {
        readonly ComboBox _day = new ComboBox { MinWidth = 70, Width = 70 };
        readonly ComboBox _month = new ComboBox { MinWidth = 130, Width = 130, Margin = new Thickness(4, 0, 0, 0) };
        readonly ComboBox _year = new ComboBox { MinWidth = 90, Width = 90, Margin = new Thickness(4, 0, 0, 0) };
        readonly bool _showYear;
        bool _updating;

        public event EventHandler DateChanged;

        public DateSelector(bool showYear, DateTime initial)
        {
            _showYear = showYear;
            Orientation = Orientation.Horizontal;
            FillMonths();
            if (showYear)
                for (int y = DateTime.Today.Year - 1; y <= DateTime.Today.Year + 5; y++) _year.Items.Add(y);
            Children.Add(_day); Children.Add(_month);
            if (showYear) Children.Add(_year);

            _day.SelectionChanged += (s, e) => Raise();
            _month.SelectionChanged += (s, e) => { FillDays(); Raise(); };
            _year.SelectionChanged += (s, e) => { FillDays(); Raise(); };
            SelectedDate = initial;
        }

        void FillMonths()
        {
            foreach (var m in Loc.Culture.DateTimeFormat.MonthNames.Take(12)) _month.Items.Add(Loc.Culture.TextInfo.ToTitleCase(m));
        }

        /// <summary>Month names in the current language; the selected date stays.</summary>
        public void Relocalize()
        {
            bool old = _updating; _updating = true;
            int keep = _month.SelectedIndex;
            _month.Items.Clear();
            FillMonths();
            _month.SelectedIndex = keep;
            _updating = old;
        }

        int Year => _showYear && _year.SelectedItem is int y ? y : 2024; // leap year so 29 Feb is allowed for yearly dates

        void FillDays()
        {
            if (_month.SelectedIndex < 0) return;
            bool old = _updating; _updating = true;
            int keep = _day.SelectedItem is int d ? d : 1;
            int max = DateTime.DaysInMonth(Year, _month.SelectedIndex + 1);
            if (_day.Items.Count != max)
            {
                _day.Items.Clear();
                for (int i = 1; i <= max; i++) _day.Items.Add(i);
            }
            _day.SelectedItem = Math.Min(keep, max);
            _updating = old;
        }

        public DateTime SelectedDate
        {
            get => new DateTime(Year, Math.Max(0, _month.SelectedIndex) + 1, _day.SelectedItem is int d ? d : 1);
            set
            {
                _updating = true;
                if (_showYear)
                {
                    if (!_year.Items.Contains(value.Year))
                    {
                        int i = 0;
                        while (i < _year.Items.Count && (int)_year.Items[i] < value.Year) i++;
                        _year.Items.Insert(i, value.Year);
                    }
                    _year.SelectedItem = value.Year;
                }
                _month.SelectedIndex = value.Month - 1;
                FillDays();
                _day.SelectedItem = value.Day;
                _updating = false;
            }
        }

        void Raise() { if (!_updating) DateChanged?.Invoke(this, EventArgs.Empty); }
    }

    // ------------------------------------------------------------------ app icons from the shell

    public static class ShellIcons
    {
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { void GetImage(SIZE size, int flags, out IntPtr phbm); }

        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
                                                       [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, out BITMAP bmp);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);

        const int SIIGBF_ICONONLY = 0x4, SIIGBF_BIGGERSIZEOK = 0x1;

        /// <summary>Icon for an app row: Start menu / Store apps through shell:AppsFolder, a bare command listed in
        /// KnownApps.json through its Start menu AppID, files through their path.</summary>
        public static ImageSource For(AppEntry a)
        {
            const string apps = @"shell:AppsFolder\";
            string target;
            if (a.Path.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) && a.Args.StartsWith(apps, StringComparison.OrdinalIgnoreCase))
                target = apps + a.Args.Substring(apps.Length);
            else if (KnownApps.ByPath(a.Path) is KnownApp k && !string.IsNullOrEmpty(k.AppID)
                     && !System.IO.Path.IsPathRooted(Environment.ExpandEnvironmentVariables(a.Path)))
                target = apps + k.AppID; // a bare command (an app alias) has no icon of its own: use the Start menu one
            else
            {
                target = Environment.ExpandEnvironmentVariables(a.Path);
                if (!System.IO.Path.IsPathRooted(target) || !System.IO.File.Exists(target)) return null;
            }
            return Load(target, 64);
        }

        static ImageSource Load(string parsingName, int size)
        {
            IntPtr hbm = IntPtr.Zero;
            try
            {
                SHCreateItemFromParsingName(parsingName, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var f);
                f.GetImage(new SIZE { cx = size, cy = size }, SIIGBF_ICONONLY | SIIGBF_BIGGERSIZEOK, out hbm);
                Marshal.ReleaseComObject(f);
                if (hbm == IntPtr.Zero || GetObject(hbm, Marshal.SizeOf(typeof(BITMAP)), out var bmp) == 0 || bmp.bmBits == IntPtr.Zero || bmp.bmBitsPixel != 32)
                    return null;
                int h = Math.Abs(bmp.bmHeight);
                // Read the DIB directly to keep the alpha channel (CreateBitmapSourceFromHBitmap drops it)
                var src = BitmapSource.Create(bmp.bmWidth, h, 96, 96, PixelFormats.Pbgra32, null, bmp.bmBits, bmp.bmWidthBytes * h, bmp.bmWidthBytes);
                BitmapSource result = src;
                if (bmp.bmHeight > 0) // bottom-up DIB: flip it
                    result = new TransformedBitmap(src, new ScaleTransform(1, -1));
                var frozen = new WriteableBitmap(result);
                frozen.Freeze();
                return frozen;
            }
            catch { return null; }
            finally { if (hbm != IntPtr.Zero) DeleteObject(hbm); }
        }
    }
}

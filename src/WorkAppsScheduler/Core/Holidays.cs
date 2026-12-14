using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace WorkAppsScheduler
{
    // ====================================================================== add-on file format

    /// <summary>One holiday rule. Exactly one of: Date, Easter, OrthodoxEaster, Month+Weekday+Nth, Weekday+Before.</summary>
    [DataContract]
    public class HolidayRule
    {
        [DataMember(Name = "name", Order = 1)] public string Name { get; set; }
        /// <summary>"MM-dd" every year, or "yyyy-MM-dd" for one year only.</summary>
        [DataMember(Name = "date", Order = 2, EmitDefaultValue = false)] public string Date { get; set; }
        /// <summary>Days after (or before, if negative) Western Easter Sunday.</summary>
        [DataMember(Name = "easter", Order = 3, EmitDefaultValue = false)] public int? Easter { get; set; }
        /// <summary>Days after Orthodox Easter Sunday.</summary>
        [DataMember(Name = "orthodoxEaster", Order = 4, EmitDefaultValue = false)] public int? OrthodoxEaster { get; set; }
        [DataMember(Name = "month", Order = 5, EmitDefaultValue = false)] public int? Month { get; set; }
        /// <summary>Monday ... Sunday (English).</summary>
        [DataMember(Name = "weekday", Order = 6, EmitDefaultValue = false)] public string Weekday { get; set; }
        /// <summary>1-5 = first..fifth, -1 = last weekday of the month.</summary>
        [DataMember(Name = "nth", Order = 7, EmitDefaultValue = false)] public int? Nth { get; set; }
        /// <summary>"MM-dd": the last Weekday strictly before this date.</summary>
        [DataMember(Name = "before", Order = 8, EmitDefaultValue = false)] public string Before { get; set; }
        [DataMember(Name = "from", Order = 9, EmitDefaultValue = false)] public int? From { get; set; }
        [DataMember(Name = "to", Order = 10, EmitDefaultValue = false)] public int? To { get; set; }
        /// <summary>"nearest": Saturday -> Friday, Sunday -> Monday. "substitute": weekend -> next free weekday.</summary>
        [DataMember(Name = "observed", Order = 11, EmitDefaultValue = false)] public string Observed { get; set; }
    }

    [DataContract]
    public class HolidayRegion
    {
        [DataMember(Name = "name", Order = 1)] public string Name { get; set; }
        [DataMember(Name = "note", Order = 2, EmitDefaultValue = false)] public string Note { get; set; }
        [DataMember(Name = "holidays", Order = 3)] public List<HolidayRule> Holidays { get; set; }
    }

    [DataContract]
    public class HolidayAddon
    {
        [DataMember(Name = "id", Order = 1)] public string Id { get; set; }
        [DataMember(Name = "name", Order = 2)] public string Name { get; set; }
        [DataMember(Name = "description", Order = 3, EmitDefaultValue = false)] public string Description { get; set; }
        [DataMember(Name = "author", Order = 4, EmitDefaultValue = false)] public string Author { get; set; }
        [DataMember(Name = "regionLabel", Order = 5, EmitDefaultValue = false)] public string RegionLabel { get; set; }
        [DataMember(Name = "holidays", Order = 6)] public List<HolidayRule> Holidays { get; set; }
        [DataMember(Name = "regions", Order = 7, EmitDefaultValue = false)] public List<HolidayRegion> Regions { get; set; }

        public static HolidayAddon Parse(string json)
        {
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json.TrimStart('\uFEFF'))))
            {
                var a = (HolidayAddon)new DataContractJsonSerializer(typeof(HolidayAddon)).ReadObject(ms);
                a.Holidays ??= new List<HolidayRule>();
                a.Regions ??= new List<HolidayRegion>();
                foreach (var r in a.Regions) r.Holidays ??= new List<HolidayRule>();
                return a;
            }
        }

        /// <summary>Problems that would make the add-on unusable; empty when valid.</summary>
        public List<string> Validate()
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(Id) || !Regex.IsMatch(Id, "^[A-Za-z0-9_-]{1,40}$"))
                errors.Add(Loc.T("ErrId"));
            if (string.IsNullOrWhiteSpace(Name)) errors.Add(Loc.T("ErrName"));
            if (Holidays.Count == 0 && Regions.Count == 0) errors.Add(Loc.T("ErrNoHolidays"));
            void Check(IEnumerable<HolidayRule> rules, string where)
            {
                foreach (var r in rules) errors.AddRange(HolidayEngine.CheckRule(r).Select(e => $"{where}\"{r.Name}\": {e}"));
            }
            Check(Holidays, "");
            foreach (var g in Regions)
            {
                if (string.IsNullOrWhiteSpace(g.Name)) errors.Add(Loc.T("ErrRegionNoName"));
                Check(g.Holidays, $"{g.Name} / ");
            }
            if (Regions.Select(g => g.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Regions.Count)
                errors.Add(Loc.T("ErrRegionDup"));
            return errors;
        }
    }

    // ====================================================================== rules engine

    public struct Holiday
    {
        public DateTime Date;
        public string Name;
    }

    /// <summary>
    /// Same rules as Get-AddonHolidays in StartWorkApps.ps1 (the script decides at sign-in, this is used for the preview).
    /// </summary>
    public static class HolidayEngine
    {
        public static DateTime EasterSunday(int y)
        {
            // Anonymous Gregorian algorithm (Meeus/Jones/Butcher)
            int a = y % 19, b = y / 100, c = y % 100, d = b / 4, e = b % 4, f = (b + 8) / 25;
            int g = (b - f + 1) / 3, h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4;
            int l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
            int month = (h + l - 7 * m + 114) / 31, day = (h + l - 7 * m + 114) % 31 + 1;
            return new DateTime(y, month, day);
        }

        public static DateTime OrthodoxEasterSunday(int y)
        {
            // Meeus Julian algorithm, then Julian -> Gregorian calendar
            int a = y % 4, b = y % 7, c = y % 19, d = (19 * c + 15) % 30, e = (2 * a + 4 * b - d + 34) % 7;
            int month = (d + e + 114) / 31, day = (d + e + 114) % 31 + 1;
            int shift = y / 100 - y / 400 - 2;
            return new DateTime(y, month, day).AddDays(shift);
        }

        static bool TryWeekday(string s, out DayOfWeek d) => Enum.TryParse(s ?? "", true, out d) && Enum.IsDefined(typeof(DayOfWeek), d);

        static bool TryMonthDay(string s, int year, out DateTime date)
        {
            date = default;
            if (s == null || !Regex.IsMatch(s, @"^\d\d-\d\d$")) return false;
            int m = int.Parse(s.Substring(0, 2)), d = int.Parse(s.Substring(3, 2));
            if (m < 1 || m > 12 || d < 1 || d > DateTime.DaysInMonth(year, m)) return false;
            date = new DateTime(year, m, d);
            return true;
        }

        public static List<string> CheckRule(HolidayRule r)
        {
            var e = new List<string>();
            if (string.IsNullOrWhiteSpace(r.Name)) e.Add(Loc.T("RuleNoName"));
            int kinds = (r.Date != null ? 1 : 0) + (r.Easter != null ? 1 : 0) + (r.OrthodoxEaster != null ? 1 : 0)
                      + (r.Nth != null || r.Month != null ? 1 : 0) + (r.Before != null ? 1 : 0);
            if (kinds != 1) e.Add(Loc.T("RuleOneKind"));
            if (r.Date != null && !Regex.IsMatch(r.Date, @"^(\d{4}-)?\d\d-\d\d$")) e.Add(Loc.T("RuleDateFormat"));
            else if (r.Date != null && !TryMonthDay(r.Date.Substring(r.Date.Length - 5), 2024, out _)) e.Add(Loc.T("RuleDateReal"));
            if (r.Month != null || r.Nth != null)
            {
                if (r.Month == null || r.Month < 1 || r.Month > 12) e.Add(Loc.T("RuleMonth"));
                if (r.Nth == null || r.Nth == 0 || r.Nth < -1 || r.Nth > 5) e.Add(Loc.T("RuleNth"));
                if (!TryWeekday(r.Weekday, out _)) e.Add(Loc.T("RuleWeekday"));
            }
            if (r.Before != null)
            {
                if (!TryMonthDay(r.Before, 2024, out _)) e.Add(Loc.T("RuleBefore"));
                if (!TryWeekday(r.Weekday, out _)) e.Add(Loc.T("RuleWeekday"));
            }
            if (r.Easter is int eo && Math.Abs(eo) > 200) e.Add(Loc.T("RuleEaster"));
            if (r.OrthodoxEaster is int oo && Math.Abs(oo) > 200) e.Add(Loc.T("RuleOrthodox"));
            if (r.Observed != null && r.Observed != "nearest" && r.Observed != "substitute") e.Add(Loc.T("RuleObserved"));
            return e;
        }

        /// <summary>Date of a rule in a year, or null when it doesn't apply that year.</summary>
        public static DateTime? Resolve(HolidayRule r, int y)
        {
            if (r.From is int from && y < from) return null;
            if (r.To is int to && y > to) return null;
            if (r.Date != null)
            {
                if (r.Date.Length == 10)
                    return int.Parse(r.Date.Substring(0, 4)) == y && TryMonthDay(r.Date.Substring(5), y, out var once) ? once : (DateTime?)null;
                return TryMonthDay(r.Date, y, out var every) ? every : (DateTime?)null; // 29 Feb only in leap years
            }
            if (r.Easter is int e) return EasterSunday(y).AddDays(e);
            if (r.OrthodoxEaster is int o) return OrthodoxEasterSunday(y).AddDays(o);
            if (!TryWeekday(r.Weekday, out var wd)) return null;
            if (r.Before != null)
            {
                if (!TryMonthDay(r.Before, y, out var limit)) return null;
                var d = limit.AddDays(-1);
                while (d.DayOfWeek != wd) d = d.AddDays(-1);
                return d;
            }
            if (r.Month is int m && r.Nth is int n)
            {
                if (n > 0)
                {
                    var d = new DateTime(y, m, 1);
                    while (d.DayOfWeek != wd) d = d.AddDays(1);
                    d = d.AddDays(7 * (n - 1));
                    return d.Month == m ? d : (DateTime?)null;
                }
                var last = new DateTime(y, m, DateTime.DaysInMonth(y, m));
                while (last.DayOfWeek != wd) last = last.AddDays(-1);
                return last;
            }
            return null;
        }

        /// <summary>All holidays of an add-on (plus the chosen region) in a year, observed days included.</summary>
        public static List<Holiday> Compute(HolidayAddon addon, string region, int year)
        {
            var rules = new List<HolidayRule>(addon?.Holidays ?? new List<HolidayRule>());
            var reg = addon?.Regions?.FirstOrDefault(g => string.Equals(g.Name, region, StringComparison.OrdinalIgnoreCase));
            if (reg != null) rules.AddRange(reg.Holidays);

            var result = new List<Holiday>();
            var resolved = new List<(HolidayRule rule, DateTime date)>();
            foreach (var r in rules)
                if (Resolve(r, year) is DateTime d) { resolved.Add((r, d)); result.Add(new Holiday { Date = d, Name = r.Name }); }

            var taken = new HashSet<DateTime>(result.Select(h => h.Date));
            foreach (var (r, d) in resolved)
            {
                bool weekend = d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday;
                if (!weekend || r.Observed == null) continue;
                DateTime obs;
                if (r.Observed == "nearest") obs = d.AddDays(d.DayOfWeek == DayOfWeek.Saturday ? -1 : 1);
                else
                {
                    obs = d.AddDays(1);
                    while (obs.DayOfWeek == DayOfWeek.Saturday || obs.DayOfWeek == DayOfWeek.Sunday || taken.Contains(obs)) obs = obs.AddDays(1);
                }
                taken.Add(obs);
                result.Add(new Holiday { Date = obs, Name = Loc.T(r.Observed == "nearest" ? "HolidayObserved" : "HolidaySubstitute", r.Name) });
            }
            return result.OrderBy(h => h.Date).ThenBy(h => h.Name, StringComparer.CurrentCulture).ToList();
        }
    }

    // ====================================================================== installed add-ons

    public class AddonInfo
    {
        public HolidayAddon Addon { get; set; }
        public string Json { get; set; }
        /// <summary>"Built-in", or the path of the imported file.</summary>
        public string Source { get; set; }
        public bool BuiltIn => Source == "Built-in";

        // The texts of a built-in add-on can be translated in the language files, as "Addon_<id>_Name",
        // "Addon_<id>_Description", "Addon_<id>_RegionLabel" and "Addon_<id>_Note_<region>". Holiday and region
        // names stay in the language of their country. An imported add-on is shown as it was written.
        public string DisplayName => Translated("Name") ?? Addon.Name;
        public string DisplayDescription => Translated("Description") ?? Addon.Description;
        public string DisplayRegionLabel => Translated("RegionLabel") ?? Addon.RegionLabel;
        public string RegionNote(HolidayRegion region) => Translated("Note_" + region.Name) ?? region.Note;

        string Translated(string what) => BuiltIn ? Loc.Find("Addon_" + Addon.Id + "_" + what) : null;
    }

    public static class AddonCatalog
    {
        /// <summary>Imported add-ons: an "addons" folder next to the exe (portable), else the install folder.</summary>
        public static IEnumerable<string> Folders
        {
            get
            {
                yield return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "addons");
                yield return Path.Combine(Installer.InstallDir, "addons");
            }
        }

        public static List<AddonInfo> LoadAll(List<string> problems = null)
        {
            var byId = new Dictionary<string, AddonInfo>(StringComparer.OrdinalIgnoreCase);
            var asm = typeof(AddonCatalog).Assembly;
            foreach (var res in asm.GetManifestResourceNames().Where(n => n.StartsWith("Addons.") && n.EndsWith(".json")).OrderBy(n => n))
            {
                using (var s = asm.GetManifestResourceStream(res))
                using (var r = new StreamReader(s, Encoding.UTF8))
                {
                    string json = r.ReadToEnd();
                    var a = HolidayAddon.Parse(json);
                    byId[a.Id] = new AddonInfo { Addon = a, Json = json, Source = "Built-in" };
                }
            }
            foreach (var dir in Folders.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
                foreach (var file in Directory.GetFiles(dir, "*.json").OrderBy(f => f))
                {
                    try
                    {
                        string json = File.ReadAllText(file, Encoding.UTF8);
                        var a = HolidayAddon.Parse(json);
                        var errors = a.Validate();
                        if (errors.Count > 0) { problems?.Add($"{Path.GetFileName(file)}: {errors[0]}"); continue; }
                        byId[a.Id] = new AddonInfo { Addon = a, Json = json, Source = file }; // an imported file replaces a built-in one
                    }
                    catch (Exception ex) { problems?.Add($"{Path.GetFileName(file)}: {ex.Message}"); }
                }
            return byId.Values.OrderBy(i => i.Addon.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>Checks an add-on file and copies it into the first writable add-ons folder.</summary>
        public static AddonInfo Import(string path)
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            HolidayAddon a;
            try { a = HolidayAddon.Parse(json); }
            catch (Exception ex) { throw new InvalidDataException(Loc.T("ErrNotAddon", ex.Message)); }
            var errors = a.Validate();
            if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors.Take(8)));

            Exception last = null;
            foreach (var dir in Folders)
            {
                try
                {
                    Directory.CreateDirectory(dir);
                    string target = Path.Combine(dir, a.Id + ".json");
                    File.WriteAllText(target, json, new UTF8Encoding(true));
                    return new AddonInfo { Addon = a, Json = json, Source = target };
                }
                catch (Exception ex) { last = ex; }
            }
            throw new IOException(Loc.T("ErrSaveAddon", last?.Message));
        }

        public static void Remove(AddonInfo info)
        {
            if (!info.BuiltIn && File.Exists(info.Source)) File.Delete(info.Source);
        }

        /// <summary>A country guess for new users: the add-on matching the Windows region, if any.</summary>
        public static string DefaultId(List<AddonInfo> all)
        {
            try
            {
                string region = RegionInfo.CurrentRegion.TwoLetterISORegionName;
                return all.Any(i => i.Addon.Id.Equals(region, StringComparison.OrdinalIgnoreCase)) ? region.ToUpperInvariant() : "";
            }
            catch { return ""; }
        }
    }
}

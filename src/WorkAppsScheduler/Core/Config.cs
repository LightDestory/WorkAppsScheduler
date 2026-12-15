using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace WorkAppsScheduler
{
    [DataContract]
    public class AppEntry
    {
        [DataMember(Order = 1)] public string Name { get; set; } = "";
        [DataMember(Order = 2)] public string Path { get; set; } = "";
        [DataMember(Order = 3)] public string Args { get; set; } = "";
        /// <summary>Start with a minimized window.</summary>
        [DataMember(Order = 4, EmitDefaultValue = false)] public bool Minimized { get; set; }

        public AppEntry Clone() => new AppEntry { Name = Name, Path = Path, Args = Args, Minimized = Minimized };
    }

    /// <summary>Settings shared with StartWorkApps.ps1 through StartWorkApps.config.json.</summary>
    [DataContract]
    public class Config
    {
        [DataMember(Order = 1)] public List<string> WorkDays { get; set; }
        [DataMember(Order = 2)] public int CutoffHour { get; set; }
        /// <summary>Id of the holiday add-on (for example "IT"), or "" for no public holidays.</summary>
        [DataMember(Order = 3)] public string HolidayAddon { get; set; }
        /// <summary>Region of the add-on (city, state...) whose extra holidays also apply; "" for none.</summary>
        [DataMember(Order = 4)] public string HolidayRegion { get; set; }
        /// <summary>MM-dd, days off every year (for example a local holiday no add-on knows).</summary>
        [DataMember(Order = 5)] public List<string> YearlyDaysOff { get; set; }
        /// <summary>yyyy-MM-dd</summary>
        [DataMember(Order = 6)] public List<string> SkipDates { get; set; }
        [DataMember(Order = 7)] public List<AppEntry> Apps { get; set; }
        [DataMember(Order = 8)] public int DelaySeconds { get; set; }
        [DataMember(Order = 9)] public int LogRetentionDays { get; set; }

        public static Config Default() => new Config
        {
            WorkDays = new List<string> { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" },
            CutoffHour = 18,
            HolidayAddon = "",
            HolidayRegion = "",
            YearlyDaysOff = new List<string>(),
            SkipDates = new List<string>(),
            Apps = KnownApps.Defaults(), // the "default": true entries of Resources\KnownApps.json
            DelaySeconds = 10,
            LogRetentionDays = 7,
        };

        // DataContract deserialization skips constructors, so fill defaults before reading
        [OnDeserializing]
        private void OnDeserializing(StreamingContext _)
        {
            var d = Default();
            WorkDays = d.WorkDays; CutoffHour = d.CutoffHour;
            HolidayAddon = d.HolidayAddon; HolidayRegion = d.HolidayRegion; YearlyDaysOff = new List<string>();
            SkipDates = d.SkipDates; Apps = new List<AppEntry>();
            DelaySeconds = d.DelaySeconds; LogRetentionDays = d.LogRetentionDays;
        }

        private void Normalize()
        {
            WorkDays ??= new List<string>();
            SkipDates ??= new List<string>();
            Apps ??= new List<AppEntry>();
            HolidayAddon ??= "";
            HolidayRegion ??= "";
            YearlyDaysOff ??= new List<string>();
            YearlyDaysOff = YearlyDaysOff.Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
            foreach (var a in Apps) { a.Name ??= ""; a.Path ??= ""; a.Args ??= ""; }
            SkipDates = SkipDates.Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        }

        public Config Clone()
        {
            var c = (Config)MemberwiseClone();
            c.WorkDays = new List<string>(WorkDays);
            c.SkipDates = new List<string>(SkipDates);
            c.YearlyDaysOff = new List<string>(YearlyDaysOff);
            c.Apps = Apps.Select(a => a.Clone()).ToList();
            return c;
        }

        public static Config Load(string path)
        {
            // ReadAllText strips the BOM, which the JSON reader would otherwise choke on
            using (var fs = new MemoryStream(Encoding.UTF8.GetBytes(File.ReadAllText(path, Encoding.UTF8))))
            {
                var c = (Config)new DataContractJsonSerializer(typeof(Config)).ReadObject(fs);
                c.Normalize();
                return c;
            }
        }

        public string ToJson()
        {
            Normalize();
            using (var ms = new MemoryStream())
            {
                using (var w = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, false, true, "  "))
                {
                    new DataContractJsonSerializer(typeof(Config)).WriteObject(w, this);
                    w.Flush();
                }
                // The serializer escapes '/' as '\/'; valid JSON, but unescape for readability
                return Encoding.UTF8.GetString(ms.ToArray()).Replace("\\/", "/");
            }
        }

        public void Save(string path)
        {
            // UTF-8 with BOM so Windows PowerShell 5.1 reads accented app names correctly
            File.WriteAllText(path, ToJson(), new UTF8Encoding(true));
        }
    }
}

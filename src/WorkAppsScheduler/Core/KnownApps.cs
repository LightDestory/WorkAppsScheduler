using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace WorkAppsScheduler
{
    /// <summary>
    /// An app that needs a specific way to be launched (a command, start-minimized arguments...).
    /// The list lives in Resources\KnownApps.json, embedded in the exe: to support a new app, add an entry there.
    /// </summary>
    [DataContract]
    public class KnownApp
    {
        /// <summary>Name shown in the app list.</summary>
        [DataMember(Name = "name", Order = 1)] public string Name { get; set; }
        /// <summary>Start menu AppID (Get-StartApps). When the user picks it, Path and Args are used instead. Optional.</summary>
        [DataMember(Name = "appId", Order = 2, EmitDefaultValue = false)] public string AppID { get; set; }
        /// <summary>Program to start: a full path (%VARIABLES% allowed) or a command found on the PATH.
        /// Its file name also recognises the app when it is picked from the Start menu by its path.</summary>
        [DataMember(Name = "path", Order = 3)] public string Path { get; set; }
        /// <summary>Arguments, for example the switch that starts the app minimized.</summary>
        [DataMember(Name = "args", Order = 4, EmitDefaultValue = false)] public string Args { get; set; }
        /// <summary>Included in the startup apps of a new installation.</summary>
        [DataMember(Name = "default", Order = 5, EmitDefaultValue = false)] public bool Default { get; set; }
        /// <summary>Start with a minimized window, for apps that have no start-minimized switch.</summary>
        [DataMember(Name = "minimized", Order = 6, EmitDefaultValue = false)] public bool Minimized { get; set; }

        public string FileName => System.IO.Path.GetFileName(Environment.ExpandEnvironmentVariables(Path ?? ""));

        public AppEntry ToEntry(string name = null) =>
            new AppEntry { Name = name ?? Name ?? "", Path = Path ?? "", Args = Args ?? "", Minimized = Minimized };
    }

    [DataContract]
    class KnownAppList
    {
        [DataMember(Name = "apps")] public List<KnownApp> Apps { get; set; }
    }

    public static class KnownApps
    {
        public const string ResourceName = "KnownApps.json";

        static readonly Lazy<IReadOnlyList<KnownApp>> _all = new Lazy<IReadOnlyList<KnownApp>>(Load);

        public static IReadOnlyList<KnownApp> All => _all.Value;

        static IReadOnlyList<KnownApp> Load()
        {
            using (var s = typeof(KnownApps).Assembly.GetManifestResourceStream(ResourceName))
            {
                if (s == null) throw new InvalidOperationException("Embedded known apps list missing");
                var list = (KnownAppList)new DataContractJsonSerializer(typeof(KnownAppList)).ReadObject(s);
                return (list?.Apps ?? new List<KnownApp>())
                       .Where(a => !string.IsNullOrWhiteSpace(a.Path)).ToList();
            }
        }

        /// <summary>The startup apps of a new installation.</summary>
        public static List<AppEntry> Defaults() => All.Where(a => a.Default).Select(a => a.ToEntry()).ToList();

        /// <summary>The known app with this Start menu AppID, or null.</summary>
        public static KnownApp ByAppID(string appId) =>
            string.IsNullOrEmpty(appId) ? null
            : All.FirstOrDefault(a => !string.IsNullOrEmpty(a.AppID) && a.AppID.Equals(appId, StringComparison.OrdinalIgnoreCase));

        /// <summary>The known app whose program has this file name (path or bare command), or null.</summary>
        public static KnownApp ByPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string file = System.IO.Path.GetFileName(Environment.ExpandEnvironmentVariables(path));
            return All.FirstOrDefault(a => a.FileName.Equals(file, StringComparison.OrdinalIgnoreCase));
        }
    }
}

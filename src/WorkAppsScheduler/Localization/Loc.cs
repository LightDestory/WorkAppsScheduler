using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows.Data;
using System.Windows.Markup;
using Microsoft.Win32;

namespace WorkAppsScheduler
{
    public sealed class UiLanguage
    {
        /// <summary>Two-letter code, the name of the file in Lang\ (for example "it").</summary>
        public string Id { get; set; }
        /// <summary>The language's own name (for example "Italiano").</summary>
        public string Name { get; set; }
    }

    /// <summary>
    /// The UI texts. Each language is a flat JSON file in Lang\ (key -> text), embedded into the exe like the
    /// holiday add-ons. A text missing from a language is taken from English.
    /// XAML uses {l:Tr Key}, which follows the language live; code uses Loc.T / Loc.N and listens to Loc.Changed.
    /// </summary>
    public sealed class Loc : INotifyPropertyChanged
    {
        public const string FallbackId = "en";
        const string RegistryKey = @"Software\WorkAppsScheduler";
        const string RegistryValue = "Language";

        /// <summary>Binding source of {l:Tr Key}.</summary>
        public static Loc Instance { get; } = new Loc();

        static readonly Dictionary<string, Dictionary<string, string>> Tables = LoadTables();
        static Dictionary<string, string> _texts = TableOf(FallbackId);
        static bool _persist = true;

        /// <summary>The languages in the exe, sorted by their own name.</summary>
        public static IReadOnlyList<UiLanguage> Languages { get; } = Tables
            .Select(t => new UiLanguage { Id = t.Key, Name = t.Value.TryGetValue("_name", out var n) ? n : t.Key })
            .OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>The user's choice: a language id, or "" to follow the Windows display language.</summary>
        public static string Setting { get; private set; } = "";
        /// <summary>The language in use.</summary>
        public static string Current { get; private set; } = FallbackId;
        /// <summary>Culture for dates and numbers: the Windows regional format when it is in the same language.</summary>
        public static CultureInfo Culture { get; private set; } = CultureInfo.InvariantCulture;

        /// <summary>Raised after the language changed, once the {l:Tr} texts are updated.</summary>
        public static event EventHandler Changed;
        public event PropertyChangedEventHandler PropertyChanged;

        Loc() { }

        public string this[string key] => T(key);

        // ------------------------------------------------------------------ texts

        /// <summary>The text of a key, or null when neither the language nor English has it.</summary>
        public static string Find(string key)
        {
            if (_texts.TryGetValue(key, out var s)) return s;
            return TableOf(FallbackId).TryGetValue(key, out s) ? s : null;
        }

        public static string T(string key) => Find(key) ?? key;

        public static string T(string key, params object[] args) => string.Format(Culture, T(key), args);

        /// <summary>
        /// A text that depends on a count: uses "Key_one" or "Key_other". With no args, {0} is the count.
        /// "One" is exactly 1, or anything below 2 in a language that sets "_oneBelowTwo" (French: 0 jour, 1,5 minute).
        /// </summary>
        public static string N(string key, double n, params object[] args)
        {
            bool one = _texts.ContainsKey("_oneBelowTwo") ? n >= 0 && n < 2 : n == 1;
            return string.Format(Culture, T(key + (one ? "_one" : "_other")), args.Length > 0 ? args : new object[] { n });
        }

        // ------------------------------------------------------------------ choosing the language

        /// <summary>Call once at startup. A forced language (the --lang preview option) is not remembered.</summary>
        public static void Init(string forced)
        {
            _persist = forced == null;
            Apply(forced ?? ReadSetting());
        }

        /// <summary>Switches language now and remembers the choice. "" follows Windows.</summary>
        public static void Set(string setting)
        {
            Apply(setting);
            SaveSetting();
            Instance.PropertyChanged?.Invoke(Instance, new PropertyChangedEventArgs(Binding.IndexerName));
            Changed?.Invoke(null, EventArgs.Empty);
        }

        static void Apply(string setting)
        {
            Setting = Tables.Keys.FirstOrDefault(k => k.Equals(setting ?? "", StringComparison.OrdinalIgnoreCase)) ?? "";
            string windows = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            Current = Setting.Length > 0 ? Setting : Tables.ContainsKey(windows) ? windows : FallbackId;
            _texts = TableOf(Current);

            var regional = CultureInfo.CurrentCulture;
            try { Culture = regional.TwoLetterISOLanguageName == Current ? regional : CultureInfo.GetCultureInfo(Current); }
            catch (CultureNotFoundException) { Culture = regional; }
        }

        // The choice is kept in the registry (not in the settings file, which exists only once installed).
        // Nothing is written while the app follows Windows.

        static string ReadSetting()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RegistryKey))
                    return k?.GetValue(RegistryValue) as string ?? "";
            }
            catch { return ""; }
        }

        public static void SaveSetting()
        {
            if (!_persist) return;
            if (Setting.Length == 0) { ForgetSetting(); return; }
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RegistryKey))
                    k.SetValue(RegistryValue, Setting);
            }
            catch { /* the choice still applies until the app closes */ }
        }

        /// <summary>Removes the app's registry key (uninstall leaves nothing behind).</summary>
        public static void ForgetSetting()
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(RegistryKey, false); } catch { }
        }

        // ------------------------------------------------------------------ language files

        static Dictionary<string, string> TableOf(string id) =>
            Tables.TryGetValue(id, out var t) ? t : new Dictionary<string, string>();

        static Dictionary<string, Dictionary<string, string>> LoadTables()
        {
            var tables = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            var asm = typeof(Loc).Assembly;
            var serializer = new DataContractJsonSerializer(typeof(Dictionary<string, string>),
                new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
            foreach (var res in asm.GetManifestResourceNames().Where(n => n.StartsWith("Lang.") && n.EndsWith(".json")))
            {
                try
                {
                    string json;
                    using (var s = asm.GetManifestResourceStream(res))
                    using (var r = new StreamReader(s, Encoding.UTF8))
                        json = r.ReadToEnd();
                    using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                        tables[res.Substring(5, res.Length - 10).ToLowerInvariant()] = (Dictionary<string, string>)serializer.ReadObject(ms);
                }
                catch { /* a broken language file is left out; English is the fallback */ }
            }
            return tables;
        }
    }

    /// <summary>{l:Tr Key} in XAML: the text of a key, updated when the language changes.</summary>
    [MarkupExtensionReturnType(typeof(object))]
    public sealed class TrExtension : MarkupExtension
    {
        public TrExtension() { }
        public TrExtension(string key) { Key = key; }

        [ConstructorArgument("key")]
        public string Key { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider) =>
            new Binding("[" + Key + "]") { Source = Loc.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
    }
}

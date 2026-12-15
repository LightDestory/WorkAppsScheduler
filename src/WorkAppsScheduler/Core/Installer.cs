using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace WorkAppsScheduler
{
    public enum InstallState { NotInstalled, Installed, OldVersion, FilesWithoutTask }

    [DataContract]
    public class StartMenuApp
    {
        [DataMember] public string Name { get; set; }
        [DataMember] public string AppID { get; set; }
    }

    public static class Installer
    {
        public const string TaskName = "StartWorkApps";
        public const string ScriptName = "StartWorkApps.ps1";
        public const string ConfigName = "StartWorkApps.config.json";
        public const string LogName = "StartWorkApps.log";
        public const string HolidaysName = "StartWorkApps.holidays.json";

        public static string InstallDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Scripts", "StartWorkApps");
        public static string ScriptPath => Path.Combine(InstallDir, ScriptName);
        public static string ConfigPath => Path.Combine(InstallDir, ConfigName);
        public static string LogPath => Path.Combine(InstallDir, LogName);

        /// <summary>Writes the chosen holiday add-on next to the script, or removes it when none is chosen.</summary>
        static void WriteHolidays(string dir, AddonInfo addon)
        {
            string file = Path.Combine(dir, HolidaysName);
            if (addon == null) { if (File.Exists(file)) File.Delete(file); return; }
            File.WriteAllText(file, addon.Json, new UTF8Encoding(true));
        }

        public static string EmbeddedScript()
        {
            using (var s = typeof(Installer).Assembly.GetManifestResourceStream(ScriptName))
            using (var r = new StreamReader(s ?? throw new InvalidOperationException("Embedded script missing")))
                return r.ReadToEnd();
        }

        public static bool TaskExists()
        {
            var psi = new ProcessStartInfo("schtasks.exe", $"/Query /TN \"{TaskName}\"")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
            };
            using (var p = Process.Start(psi))
            {
                p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
                p.WaitForExit();
                return p.ExitCode == 0;
            }
        }

        // What the logon task runs. powershell.exe is a console program: Windows opens a console window for it before
        // -WindowStyle Hidden can act, and when Windows Terminal is the default terminal that window can't be hidden
        // at all (a blank window stays open while the script runs). conhost --headless gives it a console with no window.
        public const string TaskExecute = @"%SystemRoot%\System32\conhost.exe";
        public static string TaskArguments =>
            $"--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{ScriptPath}\"";

        /// <summary>Program and arguments of the logon task's action, or null when the task doesn't exist.</summary>
        static (string Execute, string Arguments)? TaskAction()
        {
            string output = RunPowerShellChecked($@"
$t = Get-ScheduledTask -TaskName {PsQuote(TaskName)} -ErrorAction SilentlyContinue
if ($t) {{ $a = @($t.Actions)[0]; 'TASK'; [string]$a.Execute; [string]$a.Arguments }}");
            var lines = output.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            if (lines.Length == 0 || lines[0] != "TASK") return null;
            return (lines.Length > 1 ? lines[1] : "", lines.Length > 2 ? lines[2] : "");
        }

        public static InstallState GetState()
        {
            var action = TaskAction();
            bool script = File.Exists(ScriptPath);
            if (action == null) return script ? InstallState.FilesWithoutTask : InstallState.NotInstalled;
            if (!script || File.ReadAllText(ScriptPath) != EmbeddedScript()) return InstallState.OldVersion;
            // A task whose command doesn't match what this exe registers (changed by hand, or by a different build) is updated too
            if (!string.Equals(action.Value.Execute, TaskExecute, StringComparison.OrdinalIgnoreCase) || action.Value.Arguments != TaskArguments)
                return InstallState.OldVersion;
            return InstallState.Installed;
        }

        static string PsQuote(string s) => "'" + s.Replace("'", "''") + "'";

        /// <summary>Writes the script and settings, then (re)registers the logon task.</summary>
        public static void Install(Config config, AddonInfo addon)
        {
            Directory.CreateDirectory(InstallDir);
            File.WriteAllText(ScriptPath, EmbeddedScript(), new UTF8Encoding(true));
            config.Save(ConfigPath);
            WriteHolidays(InstallDir, addon);
            Loc.SaveSetting(); // the language choice comes back after an uninstall removed it

            RunPowerShellChecked($@"
$user = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
$action = New-ScheduledTaskAction -Execute {PsQuote(TaskExecute)} -Argument {PsQuote(TaskArguments)}
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 10)
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
Register-ScheduledTask -TaskName {PsQuote(TaskName)} -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Description 'Starts work apps at logon on working days (WorkAppsScheduler)' -Force | Out-Null
");
        }

        public static void Uninstall()
        {
            if (TaskExists())
                RunPowerShellChecked($"Unregister-ScheduledTask -TaskName {PsQuote(TaskName)} -Confirm:$false");
            if (Directory.Exists(InstallDir))
                Directory.Delete(InstallDir, true);
            Loc.ForgetSetting(); // the language choice, kept in the registry
        }

        /// <summary>Runs the script with -DryRun in a temporary folder using the given (unsaved) settings.</summary>
        public static string DryRun(Config config, AddonInfo addon, DateTime when)
        {
            string dir = Path.Combine(Path.GetTempPath(), "WorkAppsScheduler-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string script = Path.Combine(dir, ScriptName);
                File.WriteAllText(script, EmbeddedScript(), new UTF8Encoding(true));
                config.Save(Path.Combine(dir, ConfigName));
                WriteHolidays(dir, addon);
                var psi = new ProcessStartInfo("powershell.exe",
                    $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Date \"{when:yyyy-MM-dd HH:mm}\" -DryRun")
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                };
                string err;
                using (var p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEnd(); err = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                }
                string log = Path.Combine(dir, LogName);
                string result = File.Exists(log) ? File.ReadAllText(log, Encoding.UTF8) : "(the script wrote nothing)";
                // Drop the timestamp of the real run, it only confuses the preview
                result = string.Join(Environment.NewLine, result.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(l => l.Length > 21 && char.IsDigit(l[0]) ? l.Substring(21) : l));
                return string.IsNullOrWhiteSpace(err) ? result : result + Environment.NewLine + "Errors:" + Environment.NewLine + err;
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { /* temp folder, ignore */ }
            }
        }

        public static List<StartMenuApp> GetStartMenuApps()
        {
            string json = RunPowerShellChecked("ConvertTo-Json -Compress -InputObject @(Get-StartApps | Select-Object Name, AppID)");
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var list = (StartMenuApp[])new DataContractJsonSerializer(typeof(StartMenuApp[])).ReadObject(ms);
                return list.Where(a => !string.IsNullOrEmpty(a.AppID))
                           .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
        }

        /// <summary>Turns a Start menu AppID into something Start-Process can launch.
        /// Apps listed in KnownApps.json get their own command and arguments.</summary>
        public static AppEntry FromStartMenu(StartMenuApp a)
        {
            var known = KnownApps.ByAppID(a.AppID);
            if (known != null) return known.ToEntry(a.Name);
            if (Path.IsPathRooted(a.AppID) && File.Exists(a.AppID))
            {
                var byPath = KnownApps.ByPath(a.AppID);
                return new AppEntry { Name = a.Name, Path = Shorten(a.AppID), Args = byPath?.Args ?? "",
                                     Minimized = byPath?.Minimized ?? false };
            }
            if (a.AppID.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                return new AppEntry { Name = a.Name, Path = a.AppID, Args = "" };
            return new AppEntry { Name = a.Name, Path = "explorer.exe", Args = @"shell:AppsFolder\" + a.AppID };
        }

        /// <summary>Replaces the user's folders with %VARIABLES% so settings survive a user rename.</summary>
        public static string Shorten(string path)
        {
            foreach (var v in new[] { "LOCALAPPDATA", "APPDATA", "USERPROFILE" })
            {
                string val = Environment.GetEnvironmentVariable(v);
                if (!string.IsNullOrEmpty(val) && path.StartsWith(val + "\\", StringComparison.OrdinalIgnoreCase))
                    return "%" + v + "%" + path.Substring(val.Length);
            }
            return path;
        }

        public static void Launch(AppEntry a)
        {
            var psi = new ProcessStartInfo(Environment.ExpandEnvironmentVariables(a.Path),
                                           Environment.ExpandEnvironmentVariables(a.Args ?? "")) { UseShellExecute = true };
            if (a.Minimized) psi.WindowStyle = ProcessWindowStyle.Minimized;
            Process.Start(psi)?.Dispose();
        }

        /// <summary>Runs a PowerShell snippet hidden; throws with PowerShell's message on failure.</summary>
        static string RunPowerShellChecked(string body)
        {
            string wrapped = "$ProgressPreference='SilentlyContinue'; $ErrorActionPreference='Stop'; " +
                             "[Console]::OutputEncoding=[Text.Encoding]::UTF8; " +
                             "try {\n" + body + "\n} catch { [Console]::Out.Write('PSERROR: ' + $_.Exception.Message); exit 1 }";
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(wrapped));
            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using (var p = Process.Start(psi))
            {
                var errTask = p.StandardError.ReadToEndAsync();
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                string err = errTask.Result;
                int i = output.IndexOf("PSERROR: ", StringComparison.Ordinal);
                if (p.ExitCode != 0 || i >= 0)
                    throw new InvalidOperationException(i >= 0 ? output.Substring(i + 9).Trim() : (err + output).Trim());
                return output.Trim();
            }
        }
    }
}

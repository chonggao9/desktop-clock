using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using DesktopClock.Models;

namespace DesktopClock.Services
{
    public static class ConfigService
    {
        private const string AutoStartKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string AutoStartAppName = "DesktopClockWidget";

        private static readonly string ConfigDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DesktopClock");

        private static readonly string ConfigPath = Path.Combine(ConfigDir, "config.json");

        public static AppConfig Load()
        {
            try
            {
                if (!File.Exists(ConfigPath))
                {
                    return AppConfig.CreateDefault();
                }

                string json = File.ReadAllText(ConfigPath);
                var serializer = new JavaScriptSerializer();
                var loaded = serializer.Deserialize<AppConfig>(json);
                if (loaded == null)
                {
                    return AppConfig.CreateDefault();
                }

                if (loaded.Opacity < 0.2 || loaded.Opacity > 1.0)
                {
                    loaded.Opacity = 0.88;
                }
                if (loaded.Cities == null || loaded.Cities.Count == 0)
                {
                    loaded.Cities = AppConfig.GetDefaultCities();
                }
                else
                {
                    var defaults = AppConfig.GetDefaultCities();
                    for (int i = 0; i < defaults.Count; i++)
                    {
                        bool exists = false;
                        for (int j = 0; j < loaded.Cities.Count; j++)
                        {
                            if (loaded.Cities[j].TimeZoneId == defaults[i].TimeZoneId)
                            {
                                exists = true;
                                break;
                            }
                        }
                        if (!exists)
                        {
                            defaults[i].Enabled = false;
                            loaded.Cities.Add(defaults[i]);
                        }
                    }
                }
                if (string.IsNullOrEmpty(loaded.PrimaryCityName))
                {
                    loaded.PrimaryCityName = "本地时间";
                    loaded.PrimaryTimeZoneId = "";
                }
                if (loaded.MaxDisplayCities < 0)
                {
                    loaded.MaxDisplayCities = 0;
                }
                if (loaded.NoteText == null)
                {
                    loaded.NoteText = "";
                }
                if (string.IsNullOrEmpty(loaded.ActiveNoteTab))
                {
                    loaded.ActiveNoteTab = "Draft";
                }
                if (loaded.TodoItems == null)
                {
                    loaded.TodoItems = new List<TodoItem>();
                }
                if (string.IsNullOrEmpty(loaded.ViewMode))
                {
                    loaded.ViewMode = "Full";
                }
                if (string.IsNullOrEmpty(loaded.ThemeName))
                {
                    loaded.ThemeName = "TechBlue";
                }
                if (loaded.PomodoroDate == null)
                {
                    loaded.PomodoroDate = "";
                }
                if (loaded.Countdowns == null)
                {
                    loaded.Countdowns = new List<CountdownTarget>
                    {
                        new CountdownTarget { Title = "下班", TargetSpec = "18:00", IsDailyTime = true, Enabled = true }
                    };
                }
                if (loaded.WeatherCityName == null)
                {
                    loaded.WeatherCityName = "";
                }
                return loaded;
            }
            catch
            {
                return AppConfig.CreateDefault();
            }
        }

        public static void Save(AppConfig config)
        {
            if (config == null) return;
            try
            {
                if (!Directory.Exists(ConfigDir))
                {
                    Directory.CreateDirectory(ConfigDir);
                }

                var serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(config);
                string tempPath = ConfigPath + ".tmp";
                File.WriteAllText(tempPath, json);
                if (File.Exists(ConfigPath))
                {
                    File.Delete(ConfigPath);
                }
                File.Move(tempPath, ConfigPath);
            }
            catch
            {
                // Ignore transient IO failures so UI never crashes on background save.
            }
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(AutoStartKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AutoStartAppName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetAutoStart(bool enable, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(AutoStartKeyPath, true))
                {
                    if (key == null) return false;
                    if (enable)
                    {
                        key.SetValue(AutoStartAppName, "\"" + exePath + "\"");
                    }
                    else
                    {
                        if (key.GetValue(AutoStartAppName) != null)
                        {
                            key.DeleteValue(AutoStartAppName, false);
                        }
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}

using System.Collections.Generic;

namespace DesktopClock.Models
{
    public class CityTimeZone
    {
        public string DisplayName { get; set; }
        public string TimeZoneId { get; set; }
        public bool Enabled { get; set; }
    }

    public class TodoItem
    {
        public string Text { get; set; }
        public bool IsDone { get; set; }
    }

    public class CountdownTarget
    {
        public string Title { get; set; }
        public string TargetSpec { get; set; } // "HH:mm" for daily, or "yyyy-MM-dd" for date
        public bool IsDailyTime { get; set; }
        public bool Enabled { get; set; }
    }

    public class AppConfig
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public double Opacity { get; set; }
        public bool Topmost { get; set; }
        public bool ClickThrough { get; set; }
        public bool ShowMilliseconds { get; set; }
        public bool EnableEdgeAutoHide { get; set; }
        public bool ShowSystemMonitor { get; set; }
        public bool ShowWeather { get; set; }
        public bool ShowLunar { get; set; }
        public bool EnableReminderSound { get; set; }
        public string WeatherCityName { get; set; }
        public double WeatherLatitude { get; set; }
        public double WeatherLongitude { get; set; }
        public string PrimaryCityName { get; set; }
        public string PrimaryTimeZoneId { get; set; }
        public int MaxDisplayCities { get; set; }
        public string ViewMode { get; set; } // "Compact", "Standard", "Full"
        public string ThemeName { get; set; } // "TechBlue", "DarkMinimal", "PaperLight"
        public string PomodoroDate { get; set; }
        public int PomodoroCountToday { get; set; }
        public int PomodoroMinutesToday { get; set; }
        public string NoteText { get; set; }
        public string ActiveNoteTab { get; set; }
        public bool IsNoteCollapsed { get; set; }
        public List<TodoItem> TodoItems { get; set; }
        public List<CountdownTarget> Countdowns { get; set; }
        public List<CityTimeZone> Cities { get; set; }

        public static List<CityTimeZone> GetDefaultCities()
        {
            return new List<CityTimeZone>
            {
                new CityTimeZone { DisplayName = "北京", TimeZoneId = "China Standard Time", Enabled = true },
                new CityTimeZone { DisplayName = "东京", TimeZoneId = "Tokyo Standard Time", Enabled = true },
                new CityTimeZone { DisplayName = "纽约", TimeZoneId = "Eastern Standard Time", Enabled = true },
                new CityTimeZone { DisplayName = "伦敦", TimeZoneId = "GMT Standard Time", Enabled = false },
                new CityTimeZone { DisplayName = "新加坡", TimeZoneId = "Singapore Standard Time", Enabled = false },
                new CityTimeZone { DisplayName = "首尔", TimeZoneId = "Korea Standard Time", Enabled = false },
                new CityTimeZone { DisplayName = "巴黎", TimeZoneId = "Romance Standard Time", Enabled = false },
                new CityTimeZone { DisplayName = "法兰克福", TimeZoneId = "W. Europe Standard Time", Enabled = false },
                new CityTimeZone { DisplayName = "迪拜", TimeZoneId = "Arabian Standard Time", Enabled = false },
                new CityTimeZone { DisplayName = "洛杉矶", TimeZoneId = "Pacific Standard Time", Enabled = false },
                new CityTimeZone { DisplayName = "悉尼", TimeZoneId = "AUS Eastern Standard Time", Enabled = false }
            };
        }

        public static AppConfig CreateDefault()
        {
            var config = new AppConfig();
            config.Left = -1;
            config.Top = -1;
            config.Opacity = 0.88;
            config.Topmost = true;
            config.ClickThrough = false;
            config.ShowMilliseconds = true;
            config.EnableEdgeAutoHide = true;
            config.ShowSystemMonitor = true;
            config.ShowWeather = true;
            config.ShowLunar = true;
            config.EnableReminderSound = true;
            config.WeatherCityName = "";
            config.WeatherLatitude = 0;
            config.WeatherLongitude = 0;
            config.PrimaryCityName = "本地时间";
            config.PrimaryTimeZoneId = "";
            config.MaxDisplayCities = 0;
            config.ViewMode = "Full";
            config.ThemeName = "TechBlue";
            config.PomodoroDate = "";
            config.PomodoroCountToday = 0;
            config.PomodoroMinutesToday = 0;
            config.NoteText = "";
            config.ActiveNoteTab = "Draft";
            config.IsNoteCollapsed = false;
            config.TodoItems = new List<TodoItem>();
            config.Countdowns = new List<CountdownTarget>
            {
                new CountdownTarget { Title = "下班", TargetSpec = "18:00", IsDailyTime = true, Enabled = true }
            };
            config.Cities = GetDefaultCities();
            return config;
        }
    }
}

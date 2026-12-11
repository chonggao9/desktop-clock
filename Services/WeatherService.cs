using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DesktopClock.Services
{
    public class WeatherCityOption
    {
        public string Name { get; set; }
        public string Country { get; set; }
        public string Admin1 { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }

        public string DisplayLabel
        {
            get
            {
                if (!string.IsNullOrEmpty(Admin1) && !string.Equals(Admin1, Name, StringComparison.OrdinalIgnoreCase))
                {
                    return Name + " · " + Country + " " + Admin1;
                }
                if (!string.IsNullOrEmpty(Country))
                {
                    return Name + " · " + Country;
                }
                return Name;
            }
        }
    }

    public class WeatherInfo
    {
        public bool Success { get; set; }
        public string City { get; set; }
        public double TemperatureC { get; set; }
        public string Icon { get; set; }
        public string Condition { get; set; }
        public string DisplayText { get; set; }
        public string DetailTooltip { get; set; }
    }

    public static class WeatherService
    {
        public static List<WeatherCityOption> GetPresetCities()
        {
            return new List<WeatherCityOption>
            {
                new WeatherCityOption { Name = "北京", Country = "中国", Admin1 = "北京市", Latitude = 39.9042, Longitude = 116.4074 },
                new WeatherCityOption { Name = "上海", Country = "中国", Admin1 = "上海市", Latitude = 31.2222, Longitude = 121.4581 },
                new WeatherCityOption { Name = "广州", Country = "中国", Admin1 = "广东省", Latitude = 23.1291, Longitude = 113.2644 },
                new WeatherCityOption { Name = "深圳", Country = "中国", Admin1 = "广东省", Latitude = 22.5431, Longitude = 114.0579 },
                new WeatherCityOption { Name = "杭州", Country = "中国", Admin1 = "浙江省", Latitude = 30.2741, Longitude = 120.1551 },
                new WeatherCityOption { Name = "成都", Country = "中国", Admin1 = "四川省", Latitude = 30.5728, Longitude = 104.0668 },
                new WeatherCityOption { Name = "武汉", Country = "中国", Admin1 = "湖北省", Latitude = 30.5928, Longitude = 114.3055 },
                new WeatherCityOption { Name = "南京", Country = "中国", Admin1 = "江苏省", Latitude = 32.0603, Longitude = 118.7969 },
                new WeatherCityOption { Name = "香港", Country = "中国", Admin1 = "香港", Latitude = 22.3193, Longitude = 114.1694 },
                new WeatherCityOption { Name = "台北", Country = "中国", Admin1 = "台湾", Latitude = 25.0330, Longitude = 121.5654 },
                new WeatherCityOption { Name = "东京", Country = "日本", Admin1 = "东京都", Latitude = 35.6762, Longitude = 139.6503 },
                new WeatherCityOption { Name = "纽约", Country = "美国", Admin1 = "纽约州", Latitude = 40.7128, Longitude = -74.0060 },
                new WeatherCityOption { Name = "伦敦", Country = "英国", Admin1 = "英格兰", Latitude = 51.5074, Longitude = -0.1278 }
            };
        }

        public static Task<List<WeatherCityOption>> SearchCitiesAsync(string query)
        {
            return Task.Run(() =>
            {
                var list = new List<WeatherCityOption>();
                if (string.IsNullOrWhiteSpace(query)) return list;

                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    string encoded = Uri.EscapeDataString(query.Trim());
                    string url = "https://geocoding-api.open-meteo.com/v1/search?name=" + encoded + "&count=10&language=zh&format=json";

                    using (var wc = new WebClient())
                    {
                        wc.Encoding = Encoding.UTF8;
                        string json = wc.DownloadString(url);
                        var serializer = new JavaScriptSerializer();
                        var root = serializer.Deserialize<Dictionary<string, object>>(json);
                        if (root == null || !root.ContainsKey("results")) return list;

                        var results = root["results"] as ArrayList;
                        if (results == null) return list;

                        for (int i = 0; i < results.Count; i++)
                        {
                            var item = results[i] as Dictionary<string, object>;
                            if (item == null) continue;

                            var opt = new WeatherCityOption();
                            opt.Name = item.ContainsKey("name") && item["name"] != null ? item["name"].ToString() : "";
                            opt.Country = item.ContainsKey("country") && item["country"] != null ? item["country"].ToString() : "";
                            opt.Admin1 = item.ContainsKey("admin1") && item["admin1"] != null ? item["admin1"].ToString() : "";
                            opt.Latitude = item.ContainsKey("latitude") ? Convert.ToDouble(item["latitude"], CultureInfo.InvariantCulture) : 0;
                            opt.Longitude = item.ContainsKey("longitude") ? Convert.ToDouble(item["longitude"], CultureInfo.InvariantCulture) : 0;
                            if (!string.IsNullOrEmpty(opt.Name))
                            {
                                list.Add(opt);
                            }
                        }
                    }
                }
                catch
                {
                    // Return empty list on network failure.
                }

                return list;
            });
        }

        public static Task<WeatherInfo> FetchAsync(string cityName, double latitude, double longitude)
        {
            return Task.Run(() =>
            {
                if (string.IsNullOrEmpty(cityName))
                {
                    return new WeatherInfo
                    {
                        Success = false,
                        DisplayText = "📍 选择城市"
                    };
                }

                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    var serializer = new JavaScriptSerializer();

                    using (var wc = new WebClient())
                    {
                        wc.Encoding = Encoding.UTF8;
                        string url = string.Format(
                            CultureInfo.InvariantCulture,
                            "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&current=temperature_2m,relative_humidity_2m,apparent_temperature,weather_code&daily=temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=2",
                            latitude, longitude);
                        string weatherJson = wc.DownloadString(url);
                        var wObj = serializer.Deserialize<Dictionary<string, object>>(weatherJson);
                        if (wObj == null || !wObj.ContainsKey("current"))
                        {
                            return new WeatherInfo
                            {
                                Success = false,
                                City = cityName,
                                DisplayText = cityName + " ☁️ 获取失败",
                                DetailTooltip = cityName + "：天气接口返回异常，点击重试"
                            };
                        }

                        var current = wObj["current"] as Dictionary<string, object>;
                        double temp = Convert.ToDouble(current["temperature_2m"], CultureInfo.InvariantCulture);
                        int code = Convert.ToInt32(current["weather_code"], CultureInfo.InvariantCulture);
                        double feelsLike = current.ContainsKey("apparent_temperature")
                            ? Convert.ToDouble(current["apparent_temperature"], CultureInfo.InvariantCulture)
                            : temp;
                        int humidity = current.ContainsKey("relative_humidity_2m")
                            ? Convert.ToInt32(current["relative_humidity_2m"], CultureInfo.InvariantCulture)
                            : 0;

                        string tomorrowPart = "";
                        if (wObj.ContainsKey("daily"))
                        {
                            var daily = wObj["daily"] as Dictionary<string, object>;
                            if (daily != null && daily.ContainsKey("temperature_2m_max") && daily.ContainsKey("temperature_2m_min"))
                            {
                                var maxArr = daily["temperature_2m_max"] as ArrayList;
                                var minArr = daily["temperature_2m_min"] as ArrayList;
                                if (maxArr != null && minArr != null && maxArr.Count >= 2 && minArr.Count >= 2)
                                {
                                    double tMin = Convert.ToDouble(minArr[1], CultureInfo.InvariantCulture);
                                    double tMax = Convert.ToDouble(maxArr[1], CultureInfo.InvariantCulture);
                                    tomorrowPart = string.Format(CultureInfo.InvariantCulture, "\n明日预报：{0:0.#}°C ~ {1:0.#}°C", tMin, tMax);
                                }
                            }
                        }

                        string icon;
                        string cond;
                        MapWmoCode(code, out icon, out cond);

                        string tip = string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} · {1}\n当前 {2:0.#}°C（体感 {3:0.#}°C · 湿度 {4}%）{5}\n左键点击刷新，右键菜单可换城市",
                            cityName, cond, temp, feelsLike, humidity, tomorrowPart);

                        return new WeatherInfo
                        {
                            Success = true,
                            City = cityName,
                            TemperatureC = temp,
                            Icon = icon,
                            Condition = cond,
                            DisplayText = string.Format(CultureInfo.InvariantCulture, "{0} {1} {2:0.#}°C", cityName, icon, temp),
                            DetailTooltip = tip
                        };
                    }
                }
                catch (Exception ex)
                {
                    return new WeatherInfo
                    {
                        Success = false,
                        City = cityName,
                        DisplayText = cityName + " ☁️ 离线",
                        DetailTooltip = cityName + " 天气获取失败：" + ex.Message
                    };
                }
            });
        }

        private static void MapWmoCode(int code, out string icon, out string condition)
        {
            if (code == 0) { icon = "☀️"; condition = "晴"; return; }
            if (code == 1 || code == 2) { icon = "⛅"; condition = "多云"; return; }
            if (code == 3) { icon = "☁️"; condition = "阴"; return; }
            if (code == 45 || code == 48) { icon = "🌫"; condition = "雾"; return; }
            if (code >= 51 && code <= 67) { icon = "🌧"; condition = "雨"; return; }
            if (code >= 71 && code <= 77) { icon = "❄️"; condition = "雪"; return; }
            if (code >= 80 && code <= 82) { icon = "🌦"; condition = "阵雨"; return; }
            if (code >= 85 && code <= 86) { icon = "🌨"; condition = "阵雪"; return; }
            if (code >= 95) { icon = "⛈"; condition = "雷雨"; return; }
            icon = "🌤";
            condition = "舒适";
        }
    }
}

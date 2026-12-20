using System.Globalization;
using Avalonia.Media;
using ClassIsland.Core.Models.Weather;

namespace AdvancedWeather.Services;

/// <summary>
/// 天气预警等级解析与显示辅助。
/// </summary>
public static class WeatherAlertLevels
{
    public const int Unknown = 0;
    public const int Blue = 1;
    public const int Yellow = 2;
    public const int Orange = 3;
    public const int Red = 4;

    public static int Parse(WeatherAlert alert)
    {
        if (alert is null)
        {
            return Unknown;
        }

        var level = ParseText(alert.Level);
        if (level != Unknown)
        {
            return level;
        }

        var title = ParseText(alert.Title);
        if (title != Unknown)
        {
            return title;
        }

        return ParseText(alert.Detail);
    }

    public static string GetLabel(int level)
    {
        return level switch
        {
            Blue => "蓝色预警",
            Yellow => "黄色预警",
            Orange => "橙色预警",
            Red => "红色预警",
            _ => "天气预警"
        };
    }

    public static string GetLevelName(int level)
    {
        return level switch
        {
            Blue => "蓝色",
            Yellow => "黄色",
            Orange => "橙色",
            Red => "红色",
            _ => "未知"
        };
    }

    private static int ParseText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Unknown;
        }

        var trimmed = text.Trim();
        if (trimmed.Length <= 2 && int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numeric)
            && numeric is >= Blue and <= Red)
        {
            return numeric;
        }

        if (Contains(trimmed, "红") || Contains(trimmed, "red"))
        {
            return Red;
        }

        if (Contains(trimmed, "橙") || Contains(trimmed, "orange"))
        {
            return Orange;
        }

        if (Contains(trimmed, "黄") || Contains(trimmed, "yellow"))
        {
            return Yellow;
        }

        if (Contains(trimmed, "蓝") || Contains(trimmed, "blue"))
        {
            return Blue;
        }

        return Unknown;
    }

    private static bool Contains(string text, string value)
    {
        return text.Contains(value, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// 天气预警过滤规则。
/// </summary>
public static class WeatherAlertFilter
{
    public static IReadOnlyList<WeatherAlert> Apply(
        IEnumerable<WeatherAlert>? alerts,
        int minimumLevel,
        string? includeText,
        string? excludeText)
    {
        if (alerts is null)
        {
            return [];
        }

        var includeKeywords = SplitKeywords(includeText);
        var excludeKeywords = SplitKeywords(excludeText);

        var result = new List<WeatherAlert>();
        foreach (var alert in alerts)
        {
            if (alert is null)
            {
                continue;
            }

            var level = WeatherAlertLevels.Parse(alert);
            if (level < Math.Clamp(minimumLevel, 0, WeatherAlertLevels.Red))
            {
                continue;
            }

            if (excludeKeywords.Count > 0 && excludeKeywords.Any(keyword => MatchesKeyword(alert, keyword)))
            {
                continue;
            }

            if (includeKeywords.Count > 0 && !includeKeywords.Any(keyword => MatchesKeyword(alert, keyword)))
            {
                continue;
            }

            result.Add(alert);
        }

        return result
            .OrderByDescending(WeatherAlertLevels.Parse)
            .ThenByDescending(alert => alert.PubTime)
            .ToList();
    }

    public static IReadOnlyList<WeatherAlert> SortBySeverity(IEnumerable<WeatherAlert>? alerts)
    {
        if (alerts is null)
        {
            return [];
        }

        return alerts
            .Where(alert => alert is not null)
            .OrderByDescending(WeatherAlertLevels.Parse)
            .ThenByDescending(alert => alert.PubTime)
            .ToList();
    }

    public static IReadOnlyList<string> SplitKeywords(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        return text
            .Split(['\r', '\n', ',', '，', ';', '；', '、'], StringSplitOptions.RemoveEmptyEntries)
            .Select(keyword => keyword.Trim())
            .Where(keyword => keyword.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool MatchesKeyword(WeatherAlert alert, string keyword)
    {
        return Contains(alert.Type, keyword)
               || Contains(alert.Title, keyword)
               || Contains(alert.Detail, keyword);
    }

    private static bool Contains(string? text, string keyword)
    {
        return !string.IsNullOrEmpty(text)
               && text.Contains(keyword, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// 记录已经见过的天气预警，用于判断哪些预警是新出现的。
/// </summary>
public sealed class WeatherAlertTracker
{
    private readonly HashSet<string> _activeKeys = new(StringComparer.OrdinalIgnoreCase);
    private bool _seeded;

    public IReadOnlyList<WeatherAlert> Update(IEnumerable<WeatherAlert>? alerts, bool notifyExistingOnFirstUpdate)
    {
        var currentAlerts = (alerts ?? [])
            .Where(alert => alert is not null)
            .ToList();

        var currentKeys = currentAlerts
            .Select(GetKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var newAlerts = new List<WeatherAlert>();
        if (!_seeded)
        {
            _seeded = true;
            if (notifyExistingOnFirstUpdate)
            {
                newAlerts.AddRange(currentAlerts);
            }
        }
        else
        {
            var reportedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var alert in currentAlerts)
            {
                var key = GetKey(alert);
                if (!_activeKeys.Contains(key) && reportedKeys.Add(key))
                {
                    newAlerts.Add(alert);
                }
            }
        }

        _activeKeys.Clear();
        _activeKeys.UnionWith(currentKeys);
        return newAlerts;
    }

    public void Reset()
    {
        _activeKeys.Clear();
        _seeded = false;
    }

    public static string GetKey(WeatherAlert alert)
    {
        if (!string.IsNullOrWhiteSpace(alert.AlertId))
        {
            return alert.AlertId.Trim();
        }

        return string.Join("|",
            alert.Type,
            alert.Title,
            alert.PubTime.ToString("O", CultureInfo.InvariantCulture),
            alert.Detail);
    }
}

/// <summary>
/// 天气相关的图标字形。
/// </summary>
public static class WeatherGlyphs
{
    public const string Sunny = "\uF465";
    public const string PartlyCloudyDay = "\uF44F";
    public const string Cloudy = "\uF43D";
    public const string RainShowers = "\uF455";
    public const string Thunderstorm = "\uF46B";
    public const string Hail = "\uF445";
    public const string RainSnow = "\uF459";
    public const string Rain = "\uF453";
    public const string Snow = "\uF45B";
    public const string Fog = "\uF443";
    public const string Duststorm = "\uF441";
    public const string Squalls = "\uF463";
    public const string Haze = "\uF449";
    public const string BlowingSnow = "\uF43B";
    public const string Warning = "\uF430";
    public const string Checkmark = "\uE424";
    public const string Temperature = "\uF1B4";
    public const string Humidity = "\uF439";
    public const string Wind = "\uF463";
    public const string Gauge = "\uE8E1";
    public const string Eye = "\uE813";
    public const string Aqi = "\uEA7D";
    public const string Sunrise = "\uF469";
    public const string Sunset = "\uF467";
    public const string Uv = "\uF467";
    public const string ClothesHanger = "\uE4DA";
    public const string Drop = "\uE795";
    public const string Pill = "\uED9F";
    public const string Car = "\uF3AF";
    public const string Running = "\uED35";
    public const string Road = "\uEE9D";
    public const string Bug = "\uE2C8";
    public const string Fish = "\uE8B5";
    public const string Lightbulb = "\uEA84";
    public const string Location = "\uEAD0";

    public static string GetWeatherGlyph(string? code)
    {
        if (!int.TryParse(code, NumberStyles.Integer, CultureInfo.InvariantCulture, out var weatherCode))
        {
            return Cloudy;
        }

        return weatherCode switch
        {
            0 => Sunny,
            1 => PartlyCloudyDay,
            2 => Cloudy,
            3 => RainShowers,
            4 => Thunderstorm,
            5 => Hail,
            6 => RainSnow,
            7 or 8 or 9 or 10 or 11 or 12 or 19 or 21 or 22 or 23 or 24 or 25 or 301 => Rain,
            13 or 14 or 15 or 16 or 17 or 26 or 27 or 28 or 302 => Snow,
            18 or 35 => Fog,
            20 or 29 or 30 or 31 => Duststorm,
            32 or 33 => Squalls,
            34 => BlowingSnow,
            53 => Haze,
            _ => Cloudy
        };
    }

    public static string GetAlertGlyph(string? type, string? title)
    {
        var text = $"{type} {title}";
        if (text.Contains("冰雹", StringComparison.OrdinalIgnoreCase))
        {
            return Hail;
        }

        if (text.Contains("雷", StringComparison.OrdinalIgnoreCase)
            || text.Contains("强对流", StringComparison.OrdinalIgnoreCase))
        {
            return Thunderstorm;
        }

        if (text.Contains("雪", StringComparison.OrdinalIgnoreCase)
            || text.Contains("寒潮", StringComparison.OrdinalIgnoreCase)
            || text.Contains("霜冻", StringComparison.OrdinalIgnoreCase)
            || text.Contains("低温", StringComparison.OrdinalIgnoreCase)
            || text.Contains("冻雨", StringComparison.OrdinalIgnoreCase)
            || text.Contains("道路结冰", StringComparison.OrdinalIgnoreCase)
            || text.Contains("结冰", StringComparison.OrdinalIgnoreCase))
        {
            return Snow;
        }

        if (text.Contains("雾", StringComparison.OrdinalIgnoreCase))
        {
            return Fog;
        }

        if (text.Contains("霾", StringComparison.OrdinalIgnoreCase))
        {
            return Haze;
        }

        if (text.Contains("沙尘", StringComparison.OrdinalIgnoreCase)
            || text.Contains("浮尘", StringComparison.OrdinalIgnoreCase)
            || text.Contains("扬沙", StringComparison.OrdinalIgnoreCase))
        {
            return Duststorm;
        }

        if (text.Contains("雨", StringComparison.OrdinalIgnoreCase))
        {
            return Rain;
        }

        if (text.Contains("风", StringComparison.OrdinalIgnoreCase)
            || text.Contains("台风", StringComparison.OrdinalIgnoreCase)
            || text.Contains("飑", StringComparison.OrdinalIgnoreCase)
            || text.Contains("龙卷", StringComparison.OrdinalIgnoreCase))
        {
            return Squalls;
        }

        if (text.Contains("高温", StringComparison.OrdinalIgnoreCase)
            || text.Contains("干旱", StringComparison.OrdinalIgnoreCase)
            || text.Contains("火险", StringComparison.OrdinalIgnoreCase)
            || text.Contains("炎热", StringComparison.OrdinalIgnoreCase))
        {
            return Sunny;
        }

        return Warning;
    }
}

/// <summary>
/// 天气数据格式化辅助。
/// </summary>
public static class WeatherTextHelper
{
    private static readonly string[] WindDirectionNames =
    [
        "北风", "东北风", "东风", "东南风", "南风", "西南风", "西风", "西北风"
    ];

    public static DateTime GetUpdateTime(WeatherInfo info)
    {
        if (info.UpdateTimeUnix > 0)
        {
            try
            {
                return DateTimeOffset.FromUnixTimeMilliseconds(info.UpdateTimeUnix).LocalDateTime;
            }
            catch (ArgumentOutOfRangeException)
            {
                // 忽略无效时间戳，使用备用时间。
            }
        }

        if (info.Current.PublishTime.Year is > 2000 and < 2100)
        {
            return info.Current.PublishTime;
        }

        return DateTime.MinValue;
    }

    public static bool IsValidTime(DateTime time)
    {
        return time.Year is > 2000 and < 2100;
    }

    public static DateTime RoundUpToHour(DateTime time)
    {
        var floor = new DateTime(time.Year, time.Month, time.Day, time.Hour, 0, 0, time.Kind);
        return time > floor ? floor.AddHours(1) : floor;
    }

    public static string FormatValueUnit(ValueUnitPair? pair, string fallbackUnit = "")
    {
        if (pair is null || string.IsNullOrWhiteSpace(pair.Value))
        {
            return "";
        }

        var unit = string.IsNullOrWhiteSpace(pair.Unit) ? fallbackUnit : pair.Unit;
        return $"{pair.Value}{unit}";
    }

    public static string FormatWind(WindInfo? wind)
    {
        if (wind is null)
        {
            return "";
        }

        var direction = FormatWindDirection(wind.Direction?.Value);
        var speed = FormatValueUnit(wind.Speed);
        if (string.IsNullOrWhiteSpace(direction))
        {
            return speed;
        }

        if (string.IsNullOrWhiteSpace(speed))
        {
            return direction;
        }

        return $"{direction} {speed}";
    }

    public static string FormatWindDirection(string? directionValue)
    {
        if (string.IsNullOrWhiteSpace(directionValue))
        {
            return "";
        }

        if (double.TryParse(directionValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var degrees))
        {
            degrees = ((degrees % 360) + 360) % 360;
            var index = (int)Math.Round(degrees / 45, MidpointRounding.AwayFromZero) % 8;
            return WindDirectionNames[index];
        }

        return directionValue;
    }

    public static string FormatTemperature(ValueUnitPair? pair)
    {
        return FormatValueUnit(pair, "℃");
    }

    /// <summary>
    /// 格式化逐日温度范围。小米天气的 from 为当日最高温、to 为当日最低温，
    /// 这里统一按从低到高的顺序展示。
    /// </summary>
    public static string FormatTemperatureRange(string? from, string? to)
    {
        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to))
        {
            return "";
        }

        if (decimal.TryParse(from, NumberStyles.Float, CultureInfo.InvariantCulture, out var fromValue)
            && decimal.TryParse(to, NumberStyles.Float, CultureInfo.InvariantCulture, out var toValue))
        {
            if (fromValue == toValue)
            {
                return $"{from.Trim()}℃";
            }

            return fromValue < toValue
                ? $"{from.Trim()}~{to.Trim()}℃"
                : $"{to.Trim()}~{from.Trim()}℃";
        }

        return $"{from.Trim()}~{to.Trim()}℃";
    }

    public static string GetAqiLabel(int level)
    {
        return level switch
        {
            1 => "优",
            2 => "良",
            3 => "轻度污染",
            4 => "中度污染",
            5 => "重度污染",
            6 => "严重污染",
            _ => "未知"
        };
    }

    public static string GetUvLevelLabel(int? uvIndex)
    {
        if (uvIndex is null)
        {
            return "暂无数据";
        }

        return uvIndex switch
        {
            <= 2 => "很弱",
            <= 5 => "中等",
            <= 7 => "强",
            <= 10 => "很强",
            _ => "极强"
        };
    }

    public static int GetAqiLevel(string? aqiText)
    {
        if (!double.TryParse(aqiText, NumberStyles.Float, CultureInfo.InvariantCulture, out var aqi))
        {
            return 0;
        }

        return aqi switch
        {
            <= 50 => 1,
            <= 100 => 2,
            <= 150 => 3,
            <= 200 => 4,
            <= 300 => 5,
            _ => 6
        };
    }

    public static string? GetRainMessage(IReadOnlyList<double>? values)
    {
        if (values is null || values.Count == 0)
        {
            return null;
        }

        if (values[0] > 0)
        {
            for (var i = 1; i < values.Count; i++)
            {
                if (values[i] <= 0)
                {
                    return $"降水预计 {FormatDuration(i)}后停止";
                }
            }

            return "当前有降水，未来两小时将持续";
        }

        for (var i = 1; i < values.Count; i++)
        {
            if (values[i] > 0)
            {
                return $"预计 {FormatDuration(i)}后开始降水";
            }
        }

        return null;
    }

    private static string FormatDuration(int minutes)
    {
        if (minutes < 60)
        {
            return $"{minutes} 分钟";
        }

        var hours = minutes / 60;
        var rest = minutes % 60;
        return rest == 0 ? $"{hours} 小时" : $"{hours} 小时 {rest} 分钟";
    }

    public static string FormatSunTimes(WeatherInfo info)
    {
        var sun = info.ForecastDaily?.SunRiseSet?.Value;
        if (sun is null || sun.Count == 0)
        {
            return "";
        }

        var today = sun[0];
        if (!TryParseTime(today.From, out var sunrise) || !TryParseTime(today.To, out var sunset))
        {
            return "";
        }

        return $"日出 {sunrise:HH:mm} · 日落 {sunset:HH:mm}";
    }

    public static bool TryParseTime(string? text, out DateTime time)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var offset))
            {
                time = offset.LocalDateTime;
                return true;
            }

            if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                time = parsed;
                return true;
            }
        }

        time = default;
        return false;
    }

    public static string GetDayLabel(int index, DateTime date)
    {
        return index switch
        {
            0 => "今天",
            1 => "明天",
            2 => "后天",
            _ => date.ToString("MM/dd", CultureInfo.InvariantCulture)
        };
    }

    /// <summary>
    /// 计算今日日出日落时间与白昼进度。
    /// </summary>
    public static DaylightInfo? GetDaylightInfo(WeatherInfo info, DateTime now)
    {
        var sun = info.ForecastDaily?.SunRiseSet?.Value;
        if (sun is null || sun.Count == 0)
        {
            return null;
        }

        if (!TryParseTime(sun[0].From, out var sunrise) || !TryParseTime(sun[0].To, out var sunset))
        {
            return null;
        }

        var total = sunset - sunrise;
        if (total <= TimeSpan.Zero)
        {
            return null;
        }

        var elapsed = now - sunrise;
        var progress = Math.Clamp(elapsed.TotalMinutes / total.TotalMinutes, 0, 1);
        var statusText = now < sunrise
            ? $"距离日出还有 {FormatTimeDistance(sunrise - now)}"
            : now >= sunset
                ? "今日日落已过"
                : $"距日落还有 {FormatTimeDistance(sunset - now)}";
        return new DaylightInfo(sunrise, sunset, progress, statusText);
    }

    private static string FormatTimeDistance(TimeSpan distance)
    {
        var minutes = (int)Math.Ceiling(distance.TotalMinutes);
        return minutes < 1 ? "不到 1 分钟" : FormatDuration(minutes);
    }

    public static string GetWeatherRangeText(RangedValue? range, Func<string?, string> getWeatherText)
    {
        if (range is null)
        {
            return "";
        }

        var from = getWeatherText(range.From);
        var to = getWeatherText(range.To);
        if (string.Equals(range.From, range.To, StringComparison.OrdinalIgnoreCase))
        {
            return from;
        }

        if (string.IsNullOrWhiteSpace(to))
        {
            return from;
        }

        return $"{from}转{to}";
    }
}

public sealed record DaylightInfo(DateTime Sunrise, DateTime Sunset, double Progress, string StatusText);

/// <summary>
/// 与界面主题适配的预警颜色。
/// </summary>
public static class WeatherAlertColors
{
    private static readonly IBrush SafeBackground = CreateBrush("#2E7D32");
    private static readonly IBrush UnknownBackground = CreateBrush("#546E7A");
    private static readonly IBrush BlueBackground = CreateBrush("#1565C0");
    private static readonly IBrush YellowBackground = CreateBrush("#F2B705");
    private static readonly IBrush OrangeBackground = CreateBrush("#E65100");
    private static readonly IBrush RedBackground = CreateBrush("#C62828");
    private static readonly IBrush LightForeground = CreateBrush("#FFFFFF");
    private static readonly IBrush DarkForeground = CreateBrush("#1F1F1F");
    private static readonly IBrush LightBadgeBackground = CreateBrush("#33FFFFFF");
    private static readonly IBrush DarkBadgeBackground = CreateBrush("#26000000");

    private static readonly IBrush AqiExcellent = CreateBrush("#43A047");
    private static readonly IBrush AqiGood = CreateBrush("#F9A825");
    private static readonly IBrush AqiLightPollution = CreateBrush("#F57C00");
    private static readonly IBrush AqiModeratePollution = CreateBrush("#E53935");
    private static readonly IBrush AqiHeavyPollution = CreateBrush("#8E24AA");
    private static readonly IBrush AqiSeverePollution = CreateBrush("#6D1B1B");

    public static IBrush GetAlertBackground(int level)
    {
        return level switch
        {
            WeatherAlertLevels.Blue => BlueBackground,
            WeatherAlertLevels.Yellow => YellowBackground,
            WeatherAlertLevels.Orange => OrangeBackground,
            WeatherAlertLevels.Red => RedBackground,
            _ => UnknownBackground
        };
    }

    public static IBrush GetAlertForeground(int level)
    {
        return level == WeatherAlertLevels.Yellow ? DarkForeground : LightForeground;
    }

    public static IBrush GetBadgeBackground(int level)
    {
        return level == WeatherAlertLevels.Yellow ? DarkBadgeBackground : LightBadgeBackground;
    }

    public static IBrush GetSafeBackground()
    {
        return SafeBackground;
    }

    public static IBrush GetSafeForeground()
    {
        return LightForeground;
    }

    public static IBrush GetSafeBadgeBackground()
    {
        return LightBadgeBackground;
    }

    public static IBrush GetAqiBrush(int level)
    {
        return level switch
        {
            1 => AqiExcellent,
            2 => AqiGood,
            3 => AqiLightPollution,
            4 => AqiModeratePollution,
            5 => AqiHeavyPollution,
            6 => AqiSeverePollution,
            _ => UnknownBackground
        };
    }

    private static IBrush CreateBrush(string hex)
    {
        return new SolidColorBrush(Color.Parse(hex));
    }
}

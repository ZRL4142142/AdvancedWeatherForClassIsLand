using System.Globalization;
using AdvancedWeather.Models;
using ClassIsland.Core.Models.Weather;

namespace AdvancedWeather.Services;

/// <summary>
/// 根据当前天气数据估算生活建议。这些建议是通用规则，不代替专业气象或医疗意见。
/// </summary>
public static class WeatherLifeAdvice
{
    public static IReadOnlyList<LifeAdviceItem> Build(WeatherInfo info, int? uvIndex, DateTime now)
    {
        var current = info.Current ?? new CurrentWeather();
        var feelsLike = TryParseDouble(current.FeelsLike?.Value) ?? TryParseDouble(current.Temperature?.Value);
        var humidity = TryParseDouble(current.Humidity?.Value);
        var windSpeed = GetWindSpeedMetersPerSecond(current.Wind);
        var pressure = TryParseDouble(current.Pressure?.Value);
        var visibility = GetVisibilityKilometers(current.Visibility);
        var currentWeather = TryParseInt(current.Weather);
        var todayWeather = GetTodayWeatherCodes(info);
        var todayRange = GetTodayTemperatureRange(info);
        var precipitationChance = GetTodayPrecipitationChance(info);
        var aqi = TryParseDouble(info.Aqi?.Aqi);
        var alertText = string.Join(" ",
            (info.Alerts ?? [])
            .Where(alert => alert is not null)
            .Select(alert => $"{alert.Type} {alert.Title}"));

        var hasPrecipitationNow = IsRain(currentWeather) || IsSnow(currentWeather);
        var hasPrecipitationToday = hasPrecipitationNow
            || todayWeather.Any(code => IsRain(code) || IsSnow(code));
        var hasSnowToday = currentWeather is 13 or 14 or 15 or 16 or 17 or 26 or 27 or 28 or 34 or 302
            || todayWeather.Any(code => code is 13 or 14 or 15 or 16 or 17 or 26 or 27 or 28 or 34 or 302);
        var hasDustOrHazeToday = currentWeather is 20 or 29 or 30 or 31 or 53
            || todayWeather.Any(code => code is 20 or 29 or 30 or 31 or 53);
        var thunderNow = currentWeather is 4 or 5;
        var daylight = WeatherTextHelper.GetDaylightInfo(info, now);
        var isNight = daylight is not null
            ? now < daylight.Sunrise || now >= daylight.Sunset
            : now.Hour < 6 || now.Hour >= 18;

        var items = new List<LifeAdviceItem>
        {
            new()
            {
                Label = "穿衣",
                IconGlyph = WeatherGlyphs.ClothesHanger,
                Advice = feelsLike is null
                    ? "暂无数据"
                    : feelsLike switch
                    {
                        <= 0 => "宜穿羽绒服",
                        <= 8 => "宜穿厚外套",
                        <= 15 => "宜穿毛衣",
                        <= 22 => "宜穿薄外套",
                        <= 28 => "宜穿长袖衬衫",
                        _ => "宜穿短袖"
                    }
            },
            new()
            {
                Label = "防晒",
                IconGlyph = WeatherGlyphs.Uv,
                Advice = isNight
                    ? "无需防晒"
                    : uvIndex switch
                    {
                        null => "适度防晒",
                        <= 2 => "轻度防晒",
                        <= 5 => "注意防晒",
                        <= 7 => "加强防晒",
                        <= 10 => "避免暴晒",
                        _ => "尽量少外出"
                    }
            },
            new()
            {
                Label = "保湿",
                IconGlyph = WeatherGlyphs.Drop,
                Advice = humidity is null
                    ? "暂无数据"
                    : humidity switch
                    {
                        <= 30 => "加强保湿",
                        <= 50 => "脸部保湿",
                        <= 70 => "适度保湿",
                        _ => "注意防潮"
                    }
            },
            new()
            {
                Label = "感冒",
                IconGlyph = WeatherGlyphs.Pill,
                Advice = feelsLike is null
                    ? "暂无数据"
                    : feelsLike <= 0 || (todayRange is not null && todayRange >= 12)
                        ? "感冒极易发"
                        : feelsLike <= 8 || (todayRange is not null && todayRange >= 8)
                            ? "感冒易发"
                            : feelsLike <= 18 ? "感冒较易发" : "感冒少发"
            },
            new()
            {
                Label = "洗车",
                IconGlyph = WeatherGlyphs.Car,
                Advice = IsCarWashUnsuitable(
                    feelsLike, hasPrecipitationNow, hasPrecipitationToday, precipitationChance,
                    hasDustOrHazeToday, alertText)
                    ? "不宜洗车"
                    : "适宜洗车"
            },
            new()
            {
                Label = "运动",
                IconGlyph = WeatherGlyphs.Running,
                Advice = BuildSportAdvice(
                    feelsLike, windSpeed, aqi, hasPrecipitationNow, precipitationChance,
                    hasSnowToday, thunderNow, alertText)
            },
            new()
            {
                Label = "行驶",
                IconGlyph = WeatherGlyphs.Road,
                Advice = IsDrivingRisky(currentWeather, visibility, todayWeather, alertText)
                    ? "低速行驶"
                    : "适宜行驶"
            },
            new()
            {
                Label = "过敏",
                IconGlyph = WeatherGlyphs.Bug,
                Advice = aqi is null
                    ? hasDustOrHazeToday ? "注意防过敏" : "暂无数据"
                    : aqi > 150 || hasDustOrHazeToday
                        ? "较易过敏"
                        : aqi > 100 ? "注意防过敏" : "不易过敏"
            },
            new()
            {
                Label = "钓鱼",
                IconGlyph = WeatherGlyphs.Fish,
                Advice = (windSpeed is not null && windSpeed >= 8)
                    || thunderNow
                    || ContainsAny(alertText, "台风", "雷电", "暴雨", "雷雨大风", "大风")
                    ? "不宜钓鱼"
                    : pressure is not null && pressure < 990 ? "较不适宜" : "较适宜钓鱼"
            }
        };

        return items;
    }

    private static string BuildSportAdvice(
        double? feelsLike,
        double? windSpeed,
        double? aqi,
        bool hasPrecipitationNow,
        double? precipitationChance,
        bool hasSnowToday,
        bool thunderNow,
        string alertText)
    {
        var severeWeather = thunderNow
            || (windSpeed is not null && windSpeed >= 10.8)
            || (aqi is not null && aqi > 200)
            || ContainsAny(alertText, "台风", "暴雨", "雷电", "雷雨大风", "强对流", "冰雹", "龙卷风", "高温");
        if (severeWeather)
        {
            return "不宜运动";
        }

        var indoor = (feelsLike is not null && (feelsLike <= -5 || feelsLike >= 33))
            || (aqi is not null && aqi > 100)
            || hasPrecipitationNow
            || (precipitationChance is not null && precipitationChance >= 60)
            || hasSnowToday;
        return indoor ? "适宜室内运动" : "适宜户外运动";
    }

    private static bool IsCarWashUnsuitable(
        double? feelsLike,
        bool hasPrecipitationNow,
        bool hasPrecipitationToday,
        double? precipitationChance,
        bool hasDustOrHazeToday,
        string alertText)
    {
        return (feelsLike is not null && feelsLike <= 0)
            || hasPrecipitationNow
            || hasPrecipitationToday
            || (precipitationChance is not null && precipitationChance >= 40)
            || hasDustOrHazeToday
            || ContainsAny(alertText, "暴雨", "暴雪", "台风", "沙尘暴", "霾", "道路结冰");
    }

    private static bool IsDrivingRisky(
        int? currentWeather,
        double? visibility,
        IReadOnlyList<int> todayWeather,
        string alertText)
    {
        if (visibility is not null && visibility < 2)
        {
            return true;
        }

        if (currentWeather is 4 or 5 or 18 or 35 or 53 or 20 or 29 or 30 or 31
            || currentWeather is 9 or 10 or 11 or 12 or 15 or 16 or 17 or 26 or 27 or 28)
        {
            return true;
        }

        if (todayWeather.Any(code => code is 4 or 5 or 18 or 35 or 53 or 20 or 29 or 30 or 31
                or 9 or 10 or 11 or 12 or 15 or 16 or 17 or 26 or 27 or 28 or 34 or 302))
        {
            return true;
        }

        return ContainsAny(alertText, "大雾", "道路结冰", "暴雨", "暴雪", "沙尘", "霾");
    }

    private static IReadOnlyList<int> GetTodayWeatherCodes(WeatherInfo info)
    {
        var result = new List<int>();
        var ranges = info.ForecastDaily?.Weather?.Value;
        if (ranges is not { Count: > 0 })
        {
            return result;
        }

        AddIfParsed(result, ranges[0].From);
        AddIfParsed(result, ranges[0].To);
        return result;

        static void AddIfParsed(List<int> target, string? code)
        {
            if (int.TryParse(code, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            {
                target.Add(value);
            }
        }
    }

    private static double? GetTodayTemperatureRange(WeatherInfo info)
    {
        var temperatures = info.ForecastDaily?.Temperature?.Value;
        if (temperatures is not { Count: > 0 })
        {
            return null;
        }

        var from = TryParseDouble(temperatures[0].From);
        var to = TryParseDouble(temperatures[0].To);
        if (from is null || to is null)
        {
            return null;
        }

        return Math.Abs(from.Value - to.Value);
    }

    private static double? GetTodayPrecipitationChance(WeatherInfo info)
    {
        var chances = info.ForecastDaily?.PrecipitationProbability?.Value;
        if (chances is null || chances.Count == 0)
        {
            return null;
        }

        return TryParseDouble(chances[0]);
    }

    private static double? GetWindSpeedMetersPerSecond(WindInfo? wind)
    {
        var value = TryParseDouble(wind?.Speed?.Value);
        if (value is null)
        {
            return null;
        }

        var unit = wind?.Speed?.Unit ?? "";
        if (unit.Contains("km", StringComparison.OrdinalIgnoreCase))
        {
            return value / 3.6;
        }

        if (unit.Contains("mph", StringComparison.OrdinalIgnoreCase))
        {
            return value * 0.44704;
        }

        return value;
    }

    private static double? GetVisibilityKilometers(ValueUnitPair? visibility)
    {
        var value = TryParseDouble(visibility?.Value);
        if (value is null)
        {
            return null;
        }

        var unit = visibility?.Unit ?? "";
        if (unit.Contains("km", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        if (unit.Equals("m", StringComparison.OrdinalIgnoreCase))
        {
            return value / 1000;
        }

        return value;
    }

    private static bool IsRain(int? code)
    {
        return code is 3 or 4 or 5 or 6 or 7 or 8 or 9 or 10 or 11 or 12 or 19
            or 21 or 22 or 23 or 24 or 25 or 301;
    }

    private static bool IsSnow(int? code)
    {
        return code is 6 or 13 or 14 or 15 or 16 or 17 or 26 or 27 or 28 or 34 or 302;
    }

    private static bool ContainsAny(string text, params string[] keywords)
    {
        return keywords.Any(keyword => text.Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }

    private static double? TryParseDouble(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return double.TryParse(
            text.Trim(),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var value)
            ? value
            : null;
    }

    private static int? TryParseInt(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }
}

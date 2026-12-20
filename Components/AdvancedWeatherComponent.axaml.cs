using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using AdvancedWeather.Models;
using AdvancedWeather.Services;
using Avalonia;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Models.Weather;

namespace AdvancedWeather.Components;

/// <summary>
/// 主界面高级天气卡片。
/// </summary>
[ComponentInfo(
    "A0F3F7B6-5B2C-45D1-9E0F-3B7A9D4C1E88",
    "高级天气",
    "\uF465",
    "显示当前天气、详细指标、逐小时与逐日预报，并轮播当前天气预警。")]
public partial class AdvancedWeatherComponent : ComponentBase<AdvancedWeatherComponentSettings>
{
    private readonly WeatherDataService _weatherDataService;
    private readonly WeatherSupplementService _weatherSupplementService;
    private readonly IWeatherService _weatherService;
    private readonly AdvancedWeatherViewModel _viewModel = new();
    private readonly DispatcherTimer _alertRotationTimer = new() { Interval = TimeSpan.FromSeconds(8) };
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromSeconds(30) };

    private IReadOnlyList<WeatherAlert> _alerts = [];
    private WeatherInfo? _lastInfo;
    private int _alertIndex;
    private bool _subscribed;

    public AdvancedWeatherComponent(
        WeatherDataService weatherDataService,
        WeatherSupplementService weatherSupplementService,
        IWeatherService weatherService)
    {
        _weatherDataService = weatherDataService;
        _weatherSupplementService = weatherSupplementService;
        _weatherService = weatherService;
        InitializeComponent();
        DataContext = _viewModel;

        _alertRotationTimer.Tick += AlertRotationTimer_OnTick;
        _refreshTimer.Tick += RefreshTimer_OnTick;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_subscribed)
        {
            return;
        }

        _subscribed = true;
        _weatherDataService.WeatherChanged += WeatherDataService_OnWeatherChanged;
        _weatherDataService.StatusChanged += WeatherDataService_OnStatusChanged;
        _weatherSupplementService.DataChanged += WeatherSupplementService_OnDataChanged;
        Settings.PropertyChanged += Settings_OnPropertyChanged;

        UpdateCard();
        _refreshTimer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_subscribed)
        {
            _subscribed = false;
            _weatherDataService.WeatherChanged -= WeatherDataService_OnWeatherChanged;
            _weatherDataService.StatusChanged -= WeatherDataService_OnStatusChanged;
            _weatherSupplementService.DataChanged -= WeatherSupplementService_OnDataChanged;
            Settings.PropertyChanged -= Settings_OnPropertyChanged;
            _alertRotationTimer.Stop();
            _refreshTimer.Stop();
        }

        base.OnDetachedFromVisualTree(e);
    }

    private void WeatherDataService_OnWeatherChanged(object? sender, WeatherInfo? info)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_subscribed)
            {
                UpdateCard();
            }
        });
    }

    private void WeatherDataService_OnStatusChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_subscribed)
            {
                UpdateCard();
            }
        });
    }

    private void WeatherSupplementService_OnDataChanged(object? sender, WeatherSupplementData? data)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_subscribed)
            {
                UpdateCard();
            }
        });
    }

    private void Settings_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_subscribed)
        {
            UpdateCard();
        }
    }

    private void RefreshTimer_OnTick(object? sender, EventArgs e)
    {
        if (!_subscribed || _lastInfo is null)
        {
            return;
        }

        UpdateHeader(_lastInfo, DateTime.Now);
        UpdateDaylight(_lastInfo, DateTime.Now);
        UpdateLifeAdvice(_lastInfo, DateTime.Now);
    }

    private void AlertRotationTimer_OnTick(object? sender, EventArgs e)
    {
        if (!_subscribed || _alerts.Count <= 1 || !Settings.ShowAlerts)
        {
            return;
        }

        _alertIndex = (_alertIndex + 1) % _alerts.Count;
        UpdateAlertView();
    }

    private void UpdateCard()
    {
        try
        {
            var settings = Settings;
            _viewModel.CardWidth = Math.Clamp(settings.CardWidth, 300, 800);

            var info = _weatherDataService.Current;
            if (info is null)
            {
                _lastInfo = null;
                _alerts = [];
                _alertIndex = 0;
                _alertRotationTimer.Stop();
                _viewModel.SetUnavailable(_weatherDataService.LastError ?? "正在等待 ClassIsland 的天气数据…");
                return;
            }

            if (!ReferenceEquals(_lastInfo, info))
            {
                _lastInfo = info;
                _alertIndex = 0;
            }

            var now = DateTime.Now;
            var updateTime = WeatherTextHelper.GetUpdateTime(info);
            var current = info.Current ?? new CurrentWeather();

            _viewModel.HasData = true;
            _viewModel.IsLoading = false;
            _viewModel.StatusText = "";
            _viewModel.WeatherIconGlyph = WeatherGlyphs.GetWeatherGlyph(current.Weather);
            _viewModel.WeatherText = GetWeatherText(current.Weather);
            var temperatureText = WeatherTextHelper.FormatTemperature(current.Temperature);
            _viewModel.TemperatureText = string.IsNullOrWhiteSpace(temperatureText) ? "--" : temperatureText;

            var rangeText = GetTodayRangeText(info);
            _viewModel.SummaryText = rangeText;
            _viewModel.ShowSummary = rangeText.Length > 0;

            var cityLabel = (settings.CityLabel ?? "").Trim();
            _viewModel.CityLabel = cityLabel;
            _viewModel.ShowCity = cityLabel.Length > 0;
            UpdateHeader(info, now);

            var uvIndex = _weatherSupplementService.Data?.UvIndex;
            var metrics = BuildMetrics(current, uvIndex);
            _viewModel.Metrics = metrics;
            _viewModel.ShowMetrics = settings.ShowMetrics && metrics.Count > 0;

            var aqiText = (info.Aqi?.Aqi ?? "").Trim();
            var hasAqi = aqiText.Length > 0;
            _viewModel.ShowAqi = settings.ShowMetrics && hasAqi;
            if (hasAqi)
            {
                var aqiLevel = WeatherTextHelper.GetAqiLevel(aqiText);
                _viewModel.AqiText = $"AQI {aqiText} {WeatherTextHelper.GetAqiLabel(aqiLevel)}";
                _viewModel.AqiBrush = WeatherAlertColors.GetAqiBrush(aqiLevel);
            }
            else
            {
                _viewModel.AqiText = "";
            }

            var hourly = BuildHourly(info, settings, updateTime, now);
            _viewModel.Hourly = hourly;
            _viewModel.ShowHourly = settings.ShowHourly && hourly.Count > 0;

            var daily = BuildDaily(info, settings, updateTime, now);
            _viewModel.Daily = daily;
            _viewModel.ShowDaily = settings.ShowDaily && daily.Count > 0;

            _alerts = WeatherAlertFilter.SortBySeverity(info.Alerts);
            if (_alerts.Count == 0)
            {
                _alertIndex = 0;
            }
            else
            {
                _alertIndex %= _alerts.Count;
            }

            var rainMessage = settings.ShowRain
                ? WeatherTextHelper.GetRainMessage(info.Minutely?.Precipitation?.Value)
                : null;
            _viewModel.RainText = rainMessage ?? "";
            _viewModel.ShowRain = !string.IsNullOrWhiteSpace(rainMessage);

            UpdateDaylight(info, now);
            UpdateLifeAdvice(info, now);

            var rotateSeconds = Math.Clamp(settings.AlertRotateSeconds, 2, 60);
            var interval = TimeSpan.FromSeconds(rotateSeconds);
            if (Math.Abs((_alertRotationTimer.Interval - interval).TotalMilliseconds) > 1)
            {
                _alertRotationTimer.Interval = interval;
            }

            UpdateAlertView();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"更新高级天气组件失败：{ex}");
            _viewModel.SetUnavailable("更新天气卡片失败，请查看日志。");
        }
    }

    private void UpdateHeader(WeatherInfo info, DateTime now)
    {
        var updateTime = WeatherTextHelper.GetUpdateTime(info);
        var showUpdate = Settings.ShowUpdateTime && WeatherTextHelper.IsValidTime(updateTime);
        _viewModel.ShowUpdateText = showUpdate;
        if (showUpdate)
        {
            var stale = now - updateTime > TimeSpan.FromMinutes(30);
            _viewModel.UpdateText = $"更新于 {updateTime:HH:mm}" + (stale ? " · 可能已过期" : "");
        }
        else
        {
            _viewModel.UpdateText = "";
        }

        _viewModel.ShowHeader = _viewModel.ShowCity || _viewModel.ShowUpdateText;
    }

    private static string GetTodayRangeText(WeatherInfo info)
    {
        var temperatures = info.ForecastDaily?.Temperature?.Value;
        if (temperatures is not { Count: > 0 })
        {
            return "";
        }

        var today = temperatures[0];
        var rangeText = WeatherTextHelper.FormatTemperatureRange(today.From, today.To);
        if (string.IsNullOrWhiteSpace(rangeText))
        {
            return "";
        }

        return $"今日 {rangeText}";
    }

    private static IReadOnlyList<WeatherMetricItem> BuildMetrics(CurrentWeather current, int? uvIndex)
    {
        var metrics = new List<WeatherMetricItem>
        {
            new()
            {
                IconGlyph = WeatherGlyphs.Uv,
                Label = "紫外线",
                Value = uvIndex?.ToString(CultureInfo.InvariantCulture) ?? "--",
                Unit = uvIndex is null ? "" : WeatherTextHelper.GetUvLevelLabel(uvIndex)
            },
            CreatePairMetric(WeatherGlyphs.Temperature, "体感温度", current.FeelsLike),
            CreatePairMetric(WeatherGlyphs.Humidity, "湿度", current.Humidity),
            CreateWindMetric(current.Wind),
            CreatePairMetric(WeatherGlyphs.Gauge, "气压", current.Pressure),
            CreatePairMetric(WeatherGlyphs.Eye, "能见度", current.Visibility)
        };
        return metrics;
    }

    private static WeatherMetricItem CreatePairMetric(string iconGlyph, string label, ValueUnitPair? pair)
    {
        var hasValue = !string.IsNullOrWhiteSpace(pair?.Value);
        return new WeatherMetricItem
        {
            IconGlyph = iconGlyph,
            Label = label,
            Value = hasValue ? pair!.Value : "--",
            Unit = hasValue ? pair!.Unit : ""
        };
    }

    private static WeatherMetricItem CreateWindMetric(WindInfo? wind)
    {
        var direction = WeatherTextHelper.FormatWindDirection(wind?.Direction?.Value);
        var speed = wind?.Speed;
        var hasSpeed = !string.IsNullOrWhiteSpace(speed?.Value);
        return new WeatherMetricItem
        {
            IconGlyph = WeatherGlyphs.Wind,
            Label = string.IsNullOrWhiteSpace(direction) ? "风" : direction,
            Value = hasSpeed ? speed!.Value : "--",
            Unit = hasSpeed ? speed!.Unit : ""
        };
    }

    private static IReadOnlyList<HourlyForecastItem> BuildHourly(
        WeatherInfo info,
        AdvancedWeatherComponentSettings settings,
        DateTime updateTime,
        DateTime now)
    {
        var temperatures = info.ForecastHourly?.Temperature?.Value;
        var weatherCodes = info.ForecastHourly?.Weather?.Value;
        if (temperatures is null || weatherCodes is null)
        {
            return [];
        }

        var count = Math.Clamp((int)Math.Round(settings.HourlyCount), 1, 12);
        var baseTime = WeatherTextHelper.IsValidTime(updateTime)
            ? WeatherTextHelper.RoundUpToHour(updateTime)
            : WeatherTextHelper.RoundUpToHour(now);
        var available = Math.Min(count, Math.Min(temperatures.Count, weatherCodes.Count));
        var result = new List<HourlyForecastItem>(available);
        for (var i = 0; i < available; i++)
        {
            var time = baseTime.AddHours(i);
            var timeText = i == 0 && time.Date == now.Date && time.Hour == now.Hour
                ? "现在"
                : time.ToString("HH时");
            result.Add(new HourlyForecastItem
            {
                TimeText = timeText,
                IconGlyph = WeatherGlyphs.GetWeatherGlyph(weatherCodes[i].ToString()),
                TemperatureText = $"{temperatures[i]}℃"
            });
        }

        return result;
    }

    private IReadOnlyList<DailyForecastItem> BuildDaily(
        WeatherInfo info,
        AdvancedWeatherComponentSettings settings,
        DateTime updateTime,
        DateTime now)
    {
        var temperatures = info.ForecastDaily?.Temperature?.Value;
        var weatherRanges = info.ForecastDaily?.Weather?.Value;
        if (temperatures is null || weatherRanges is null)
        {
            return [];
        }

        var count = Math.Clamp((int)Math.Round(settings.DailyCount), 1, 7);
        var baseDate = (WeatherTextHelper.IsValidTime(updateTime) ? updateTime : now).Date;
        var available = Math.Min(count, Math.Min(temperatures.Count, weatherRanges.Count));
        var result = new List<DailyForecastItem>(available);
        for (var i = 0; i < available; i++)
        {
            var temperature = temperatures[i];
            var weather = weatherRanges[i];
            var temperatureText = WeatherTextHelper.FormatTemperatureRange(temperature.From, temperature.To);
            if (string.IsNullOrWhiteSpace(temperatureText))
            {
                temperatureText = "--";
            }
            result.Add(new DailyForecastItem
            {
                DayLabel = WeatherTextHelper.GetDayLabel(i, baseDate.AddDays(i)),
                IconGlyph = WeatherGlyphs.GetWeatherGlyph(weather.From),
                WeatherText = WeatherTextHelper.GetWeatherRangeText(weather, GetWeatherText),
                TemperatureText = temperatureText
            });
        }

        return result;
    }

    private void UpdateAlertView()
    {
        if (!Settings.ShowAlerts)
        {
            _viewModel.ShowAlertBar = false;
            _alertRotationTimer.Stop();
            return;
        }

        if (_alerts.Count == 0)
        {
            _alertRotationTimer.Stop();
            if (!Settings.ShowNoAlertStatus)
            {
                _viewModel.ShowAlertBar = false;
                return;
            }

            if (_alertIndex >= _alerts.Count)
            {
                _alertIndex = 0;
            }

            _viewModel.ShowAlertBar = true;
            _viewModel.AlertGlyph = WeatherGlyphs.Checkmark;
            _viewModel.AlertBadge = "安全";
            _viewModel.AlertTitle = "当前无生效中的天气预警";
            _viewModel.AlertDetail = "当前没有生效中的天气预警信号。";
            _viewModel.AlertIndexText = "";
            _viewModel.AlertBackground = WeatherAlertColors.GetSafeBackground();
            _viewModel.AlertForeground = WeatherAlertColors.GetSafeForeground();
            _viewModel.AlertBadgeBackground = WeatherAlertColors.GetSafeBadgeBackground();
            return;
        }

        if (_alertIndex >= _alerts.Count)
        {
            _alertIndex = 0;
        }

        var alert = _alerts[_alertIndex];
        var level = WeatherAlertLevels.Parse(alert);
        var title = string.IsNullOrWhiteSpace(alert.Title)
            ? string.IsNullOrWhiteSpace(alert.Type) ? "天气预警" : $"{alert.Type}预警"
            : alert.Title.Trim();

        _viewModel.ShowAlertBar = true;
        _viewModel.AlertGlyph = WeatherGlyphs.GetAlertGlyph(alert.Type, alert.Title);
        _viewModel.AlertBadge = WeatherAlertLevels.GetLabel(level);
        _viewModel.AlertTitle = title;
        _viewModel.AlertDetail = string.IsNullOrWhiteSpace(alert.Detail) ? title : alert.Detail.Trim();
        _viewModel.AlertIndexText = _alerts.Count > 1 ? $"{_alertIndex + 1} / {_alerts.Count}" : "";
        _viewModel.AlertBackground = WeatherAlertColors.GetAlertBackground(level);
        _viewModel.AlertForeground = WeatherAlertColors.GetAlertForeground(level);
        _viewModel.AlertBadgeBackground = WeatherAlertColors.GetBadgeBackground(level);

        if (_alerts.Count > 1)
        {
            if (!_alertRotationTimer.IsEnabled)
            {
                _alertRotationTimer.Start();
            }
        }
        else
        {
            _alertRotationTimer.Stop();
        }
    }

    private void UpdateDaylight(WeatherInfo info, DateTime now)
    {
        if (!Settings.ShowDaylight)
        {
            _viewModel.ShowDaylight = false;
            return;
        }

        var daylight = WeatherTextHelper.GetDaylightInfo(info, now);
        if (daylight is null)
        {
            _viewModel.ShowDaylight = false;
            return;
        }

        _viewModel.ShowDaylight = true;
        _viewModel.SunriseText = daylight.Sunrise.ToString("HH:mm", CultureInfo.InvariantCulture);
        _viewModel.SunsetText = daylight.Sunset.ToString("HH:mm", CultureInfo.InvariantCulture);
        _viewModel.DaylightProgress = daylight.Progress;
        _viewModel.DaylightStatusText = daylight.StatusText;
    }

    private void UpdateLifeAdvice(WeatherInfo info, DateTime now)
    {
        var advice = WeatherLifeAdvice.Build(info, _weatherSupplementService.Data?.UvIndex, now);
        var current = _viewModel.LifeAdvice;
        var changed = current.Count != advice.Count
            || !current.Zip(advice).All(pair =>
                pair.First.Label == pair.Second.Label
                && pair.First.Advice == pair.Second.Advice
                && pair.First.IconGlyph == pair.Second.IconGlyph);
        if (changed)
        {
            _viewModel.LifeAdvice = advice;
        }

        _viewModel.ShowLifeAdvice = Settings.ShowLifeAdvice && advice.Count > 0;
    }

    private string GetWeatherText(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return "未知";
        }

        try
        {
            var text = _weatherService.GetWeatherTextByCode(code);
            return string.IsNullOrWhiteSpace(text) ? "未知" : text;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"获取天气名称失败：{ex}");
            return "未知";
        }
    }
}

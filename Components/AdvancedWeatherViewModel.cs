using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using AdvancedWeather.Models;
using AdvancedWeather.Services;

namespace AdvancedWeather.Components;

/// <summary>
/// 高级天气卡片的绑定模型。
/// </summary>
public partial class AdvancedWeatherViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isLoading = true;

    [ObservableProperty]
    private bool _hasData;

    [ObservableProperty]
    private string _statusText = "正在等待 ClassIsland 的天气数据…";

    [ObservableProperty]
    private double _cardWidth = 360;

    [ObservableProperty]
    private bool _showHeader;

    [ObservableProperty]
    private bool _showCity;

    [ObservableProperty]
    private string _cityLabel = "";

    [ObservableProperty]
    private bool _showUpdateText;

    [ObservableProperty]
    private string _updateText = "";

    [ObservableProperty]
    private string _weatherIconGlyph = WeatherGlyphs.Cloudy;

    [ObservableProperty]
    private string _temperatureText = "--";

    [ObservableProperty]
    private string _weatherText = "";

    [ObservableProperty]
    private string _summaryText = "";

    [ObservableProperty]
    private bool _showSummary;

    [ObservableProperty]
    private bool _showAqi;

    [ObservableProperty]
    private string _aqiText = "";

    [ObservableProperty]
    private IBrush _aqiBrush = Brushes.Transparent;

    [ObservableProperty]
    private bool _showMetrics;

    [ObservableProperty]
    private IReadOnlyList<WeatherMetricItem> _metrics = [];

    [ObservableProperty]
    private bool _showHourly;

    [ObservableProperty]
    private IReadOnlyList<HourlyForecastItem> _hourly = [];

    [ObservableProperty]
    private bool _showDaily;

    [ObservableProperty]
    private IReadOnlyList<DailyForecastItem> _daily = [];

    [ObservableProperty]
    private bool _showAlertBar;

    [ObservableProperty]
    private string _alertGlyph = WeatherGlyphs.Checkmark;

    [ObservableProperty]
    private string _alertBadge = "";

    [ObservableProperty]
    private string _alertTitle = "";

    [ObservableProperty]
    private string _alertDetail = "";

    [ObservableProperty]
    private string _alertIndexText = "";

    [ObservableProperty]
    private IBrush _alertBackground = Brushes.Transparent;

    [ObservableProperty]
    private IBrush _alertForeground = Brushes.White;

    [ObservableProperty]
    private IBrush _alertBadgeBackground = Brushes.Transparent;

    [ObservableProperty]
    private bool _showRain;

    [ObservableProperty]
    private string _rainText = "";

    [ObservableProperty]
    private bool _showDaylight;

    [ObservableProperty]
    private string _sunriseText = "";

    [ObservableProperty]
    private string _sunsetText = "";

    [ObservableProperty]
    private double _daylightProgress;

    [ObservableProperty]
    private string _daylightStatusText = "";

    [ObservableProperty]
    private bool _showLifeAdvice;

    [ObservableProperty]
    private IReadOnlyList<LifeAdviceItem> _lifeAdvice = [];

    public void SetUnavailable(string message)
    {
        IsLoading = true;
        HasData = false;
        StatusText = message;
        ShowHeader = false;
        ShowCity = false;
        ShowUpdateText = false;
        ShowSummary = false;
        ShowAqi = false;
        ShowMetrics = false;
        ShowHourly = false;
        ShowDaily = false;
        ShowAlertBar = false;
        ShowRain = false;
        ShowDaylight = false;
        ShowLifeAdvice = false;
        Metrics = [];
        Hourly = [];
        Daily = [];
        LifeAdvice = [];
    }
}

public sealed class WeatherMetricItem
{
    public string IconGlyph { get; init; } = "";
    public string Label { get; init; } = "";
    public string Value { get; init; } = "";
    public string Unit { get; init; } = "";
}

public sealed class HourlyForecastItem
{
    public string TimeText { get; init; } = "";
    public string IconGlyph { get; init; } = WeatherGlyphs.Cloudy;
    public string TemperatureText { get; init; } = "";
}

public sealed class DailyForecastItem
{
    public string DayLabel { get; init; } = "";
    public string IconGlyph { get; init; } = WeatherGlyphs.Cloudy;
    public string WeatherText { get; init; } = "";
    public string TemperatureText { get; init; } = "";
}

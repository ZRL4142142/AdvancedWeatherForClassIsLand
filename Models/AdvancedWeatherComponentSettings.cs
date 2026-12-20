using CommunityToolkit.Mvvm.ComponentModel;

namespace AdvancedWeather.Models;

/// <summary>
/// 高级天气主界面组件的设置。
/// </summary>
public partial class AdvancedWeatherComponentSettings : ObservableRecipient
{
    [ObservableProperty]
    private double _cardWidth = 360;

    [ObservableProperty]
    private string _cityLabel = "";

    [ObservableProperty]
    private bool _showMetrics = true;

    [ObservableProperty]
    private bool _showHourly = true;

    [ObservableProperty]
    private double _hourlyCount = 6;

    [ObservableProperty]
    private bool _showDaily = true;

    [ObservableProperty]
    private double _dailyCount = 3;

    [ObservableProperty]
    private bool _showAlerts = true;

    [ObservableProperty]
    private bool _showNoAlertStatus = false;

    [ObservableProperty]
    private double _alertRotateSeconds = 8;

    [ObservableProperty]
    private bool _showRain = true;

    [ObservableProperty]
    private bool _showDaylight = true;

    [ObservableProperty]
    private bool _showLifeAdvice = true;

    [ObservableProperty]
    private bool _showUpdateTime = true;
}

using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdvancedWeather.Models;

/// <summary>
/// 天气预警即时提醒的设置。
/// </summary>
public partial class WeatherAlertNotificationSettings : ObservableRecipient
{
    [ObservableProperty]
    private bool _notifyExistingOnStartup = false;

    /// <summary>
    /// 最低提醒等级：0 全部，1 蓝色，2 黄色，3 橙色，4 红色。
    /// </summary>
    [ObservableProperty]
    private int _minimumLevel = 0;

    [ObservableProperty]
    private string _includeTypes = "";

    [ObservableProperty]
    private string _excludeTypes = "";

    [ObservableProperty]
    private bool _enableSpeech = true;

    [ObservableProperty]
    private double _displayDurationSeconds = 20;

    [ObservableProperty]
    private double _maxAlertsPerBatch = 3;

    [ObservableProperty]
    [property: JsonIgnore]
    private string _statusText = "正在等待天气数据…";

    [ObservableProperty]
    [property: JsonIgnore]
    private string _currentAlertsText = "尚未收到天气数据";

    [ObservableProperty]
    [property: JsonIgnore]
    private string _lastNotifiedText = "尚未提醒";

    [ObservableProperty]
    [property: JsonIgnore]
    private bool _isDataAvailable = false;
}

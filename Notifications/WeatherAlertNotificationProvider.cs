using System.Diagnostics;
using AdvancedWeather.Controls;
using AdvancedWeather.Models;
using AdvancedWeather.Services;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services.NotificationProviders;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Models.Notification;
using ClassIsland.Core.Models.Weather;
using Microsoft.Extensions.Hosting;

namespace AdvancedWeather.Notifications;

/// <summary>
/// 在新天气预警出现时立即发出提醒。
/// </summary>
[NotificationProviderInfo(
    "C5D2A6E4-2F6B-4B0E-AB6D-8B4C2B7E1F93",
    "高级天气预警",
    "\uF430",
    "当出现新的天气预警时立即提醒，可按预警等级与类型筛选。")]
public class WeatherAlertNotificationProvider : NotificationProviderBase<WeatherAlertNotificationSettings>, IHostedService
{
    private readonly WeatherDataService _weatherDataService;
    private readonly WeatherAlertTracker _tracker = new();
    private readonly object _processGate = new();
    private bool _running;

    public WeatherAlertNotificationProvider(WeatherDataService weatherDataService)
    {
        _weatherDataService = weatherDataService;
    }

    Task IHostedService.StartAsync(CancellationToken cancellationToken)
    {
        if (!_running)
        {
            _running = true;
            _weatherDataService.WeatherChanged += OnWeatherChanged;
            _weatherDataService.StatusChanged += OnStatusChanged;

            var current = _weatherDataService.Current;
            if (current is not null)
            {
                ProcessWeatherInfo(current);
            }
            else
            {
                UpdateUnavailableStatus();
            }
        }

        return base.StartAsync(cancellationToken);
    }

    async Task IHostedService.StopAsync(CancellationToken cancellationToken)
    {
        if (_running)
        {
            _running = false;
            _weatherDataService.WeatherChanged -= OnWeatherChanged;
            _weatherDataService.StatusChanged -= OnStatusChanged;
        }

        await base.StopAsync(cancellationToken);
    }

    private void OnWeatherChanged(object? sender, WeatherInfo? info)
    {
        if (info is not null)
        {
            ProcessWeatherInfo(info);
        }
        else
        {
            UpdateUnavailableStatus();
        }
    }

    private void OnStatusChanged(object? sender, EventArgs e)
    {
        if (_weatherDataService.Current is null)
        {
            UpdateUnavailableStatus();
        }
    }

    private void ProcessWeatherInfo(WeatherInfo info)
    {
        var alerts = (info.Alerts ?? [])
            .Where(alert => alert is not null)
            .ToList();

        IReadOnlyList<WeatherAlert> newAlerts;
        bool notifyExistingOnStartup;
        int minimumLevel;
        string includeTypes;
        string excludeTypes;
        int maxPerBatch;

        lock (_processGate)
        {
            notifyExistingOnStartup = Settings.NotifyExistingOnStartup;
            minimumLevel = Settings.MinimumLevel;
            includeTypes = Settings.IncludeTypes;
            excludeTypes = Settings.ExcludeTypes;
            maxPerBatch = Math.Clamp((int)Math.Round(Settings.MaxAlertsPerBatch), 1, 10);
            newAlerts = _tracker.Update(alerts, notifyExistingOnStartup);
        }

        UpdateAvailableStatus(info);

        if (newAlerts.Count == 0)
        {
            return;
        }

        var matchingAlerts = WeatherAlertFilter.Apply(newAlerts, minimumLevel, includeTypes, excludeTypes);
        if (matchingAlerts.Count == 0)
        {
            return;
        }

        var toShow = matchingAlerts.Take(maxPerBatch).ToList();
        var remaining = matchingAlerts.Count - toShow.Count;

        Dispatcher.UIThread.Post(() =>
        {
            _ = ShowAlertsSafelyAsync(toShow, remaining, isTest: false);
        });
    }

    /// <summary>
    /// 发送一条测试预警，用于检查提醒、语音与显示效果。
    /// </summary>
    public void SendTestAlert()
    {
        var alert = new WeatherAlert
        {
            AlertId = $"advanced-weather-test-{Guid.NewGuid():N}",
            Title = "台风黄色预警信号（测试）",
            Type = "台风",
            Level = "黄色",
            PubTime = DateTime.Now,
            Detail = "这是一条由「高级天气」插件发送的测试预警。若您看到本提醒，说明天气预警提醒功能可以正常工作。"
        };

        Dispatcher.UIThread.Post(() =>
        {
            _ = ShowAlertsSafelyAsync([alert], 0, isTest: true);
        });
    }

    private async Task ShowAlertsSafelyAsync(
        IReadOnlyList<WeatherAlert> alerts,
        int remaining,
        bool isTest)
    {
        try
        {
            var requests = alerts.Select(BuildNotificationRequest).ToList();
            if (remaining > 0)
            {
                requests.Add(BuildSummaryRequest(remaining));
            }

            if (!isTest && alerts.Count > 0)
            {
                var first = alerts[0];
                var summary = $"{WeatherAlertLevels.GetLabel(WeatherAlertLevels.Parse(first))} · {GetAlertType(first)}";
                Settings.LastNotifiedText = $"最近提醒：{DateTime.Now:HH:mm} {summary}";
            }

            if (requests.Count == 0)
            {
                return;
            }

            if (requests.Count == 1)
            {
                await ShowNotificationAsync(requests[0]);
            }
            else
            {
                await ShowChainedNotificationsAsync(requests.ToArray());
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"显示天气预警提醒失败：{ex}");
        }
    }

    private NotificationRequest BuildNotificationRequest(WeatherAlert alert)
    {
        var level = WeatherAlertLevels.Parse(alert);
        var type = GetAlertType(alert);
        var levelLabel = WeatherAlertLevels.GetLabel(level);
        var durationSeconds = Math.Clamp(Settings.DisplayDurationSeconds, 5, 120);
        var duration = TimeSpan.FromSeconds(durationSeconds);

        var mask = NotificationContent.CreateTwoIconsMask(
            $"{levelLabel} · {type}",
            WeatherGlyphs.Warning,
            WeatherGlyphs.GetAlertGlyph(alert.Type, alert.Title),
            hasRightIcon: true);
        mask.Duration = TimeSpan.FromSeconds(5);
        mask.IsSpeechEnabled = false;
        mask.SpeechContent = "";
        mask.Color = WeatherAlertColors.GetAlertBackground(level);

        var title = string.IsNullOrWhiteSpace(alert.Title) ? $"{type}预警" : alert.Title.Trim();
        var detail = string.IsNullOrWhiteSpace(alert.Detail) ? title : alert.Detail.Trim();
        var overlay = NotificationContent.CreateRollingTextContent($"{title}：{detail}", duration, repeatCount: 2);
        overlay.Color = WeatherAlertColors.GetAlertBackground(level);
        overlay.IsSpeechEnabled = Settings.EnableSpeech;
        overlay.SpeechContent = Settings.EnableSpeech ? title : "";

        return new NotificationRequest
        {
            MaskContent = mask,
            OverlayContent = overlay
        };
    }

    private static NotificationRequest BuildSummaryRequest(int remaining)
    {
        var mask = NotificationContent.CreateTwoIconsMask(
            "更多天气预警",
            WeatherGlyphs.Warning,
            WeatherGlyphs.Warning,
            hasRightIcon: true);
        mask.Duration = TimeSpan.FromSeconds(5);
        mask.IsSpeechEnabled = false;
        mask.SpeechContent = "";

        var overlay = NotificationContent.CreateSimpleTextContent($"另有 {remaining} 条天气预警，请查看主界面天气组件。");
        overlay.Duration = TimeSpan.FromSeconds(8);
        overlay.IsSpeechEnabled = false;
        overlay.SpeechContent = "";

        return new NotificationRequest
        {
            MaskContent = mask,
            OverlayContent = overlay
        };
    }

    private static string GetAlertType(WeatherAlert alert)
    {
        return string.IsNullOrWhiteSpace(alert.Type) ? "天气" : alert.Type.Trim();
    }

    private void UpdateAvailableStatus(WeatherInfo info)
    {
        var alerts = info.Alerts ?? [];
        var updateTime = WeatherTextHelper.GetUpdateTime(info);
        var updateText = WeatherTextHelper.IsValidTime(updateTime) ? updateTime.ToString("HH:mm") : "--";
        var statusText = $"天气数据正常 · 数据更新于 {updateText}";
        var currentText = alerts.Count == 0
            ? "当前无天气预警"
            : $"当前 {alerts.Count} 条预警：" + string.Join("、", alerts.Take(3).Select(alert => alert.Title))
              + (alerts.Count > 3 ? "…" : "");

        Dispatcher.UIThread.Post(() =>
        {
            Settings.IsDataAvailable = true;
            Settings.StatusText = statusText;
            Settings.CurrentAlertsText = currentText;
        });
    }

    private void UpdateUnavailableStatus()
    {
        var message = _weatherDataService.LastError ?? "正在等待天气数据…";
        Dispatcher.UIThread.Post(() =>
        {
            Settings.IsDataAvailable = false;
            Settings.StatusText = message;
            Settings.CurrentAlertsText = "尚未收到天气数据";
        });
    }
}

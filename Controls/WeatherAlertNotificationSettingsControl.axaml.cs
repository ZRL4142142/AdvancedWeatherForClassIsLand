using AdvancedWeather.Models;
using AdvancedWeather.Notifications;
using AdvancedWeather.Services;
using Avalonia.Interactivity;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AdvancedWeather.Controls;

public partial class WeatherAlertNotificationSettingsControl : NotificationProviderControlBase<WeatherAlertNotificationSettings>
{
    public WeatherAlertNotificationSettingsControl()
    {
        InitializeComponent();
    }

    private async void RefreshButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var service = IAppHost.TryGetService<WeatherDataService>();
        if (service is null)
        {
            Settings.StatusText = "未能获取天气数据服务，请重新加载插件。";
            return;
        }

        RefreshButton.IsEnabled = false;
        try
        {
            Settings.StatusText = "正在请求 ClassIsland 刷新天气…";
            await service.RefreshWeatherAsync();
            if (service.Current is null)
            {
                Settings.StatusText = service.LastError ?? "刷新完成，但尚未获取到天气数据。请检查 ClassIsland 天气设置。";
            }
        }
        catch (Exception ex)
        {
            Settings.StatusText = $"刷新天气失败：{ex.Message}";
        }
        finally
        {
            RefreshButton.IsEnabled = true;
        }
    }

    private void TestButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var provider = IAppHost.Host?.Services
            .GetServices<IHostedService>()
            .OfType<WeatherAlertNotificationProvider>()
            .FirstOrDefault();
        if (provider is null)
        {
            Settings.StatusText = "未能找到天气预警提醒服务，请重新加载插件。";
            return;
        }

        provider.SendTestAlert();
    }
}

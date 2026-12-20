using AdvancedWeather.Components;
using AdvancedWeather.Controls;
using AdvancedWeather.Notifications;
using AdvancedWeather.Services;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AdvancedWeather;

[PluginEntrance]
public class Plugin : PluginBase
{
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        services.AddSingleton<HostSettingsAccessor>();
        services.AddSingleton<WeatherDataService>();
        services.AddSingleton<IHostedService>(provider => provider.GetRequiredService<WeatherDataService>());
        services.AddSingleton<WeatherSupplementService>();
        services.AddSingleton<IHostedService>(provider => provider.GetRequiredService<WeatherSupplementService>());

        services.AddNotificationProvider<WeatherAlertNotificationProvider, WeatherAlertNotificationSettingsControl>();
        services.AddComponent<AdvancedWeatherComponent, AdvancedWeatherComponentSettingsControl>();
    }
}

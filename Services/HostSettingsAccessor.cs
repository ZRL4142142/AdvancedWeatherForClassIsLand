using System.Diagnostics;
using System.Reflection;
using ClassIsland.Core.Models.Weather;
using ClassIsland.Shared;

namespace AdvancedWeather.Services;

/// <summary>
/// 通过反射读取 ClassIsland 的设置服务，用于兼容旧版天气接口以及获取当前天气城市。
/// 宿主类型不在插件 SDK 的公开 API 中，读取失败时会安全退化。
/// </summary>
public sealed class HostSettingsAccessor
{
    private readonly object _gate = new();
    private readonly Dictionary<string, PropertyInfo?> _propertyCache = new(StringComparer.Ordinal);
    private object? _settings;
    private bool _lookedUp;

    public bool IsAvailable
    {
        get
        {
            EnsureSettings();
            return _settings is not null;
        }
    }

    public WeatherInfo? GetLastWeatherInfo()
    {
        return GetValue("LastWeatherInfo") as WeatherInfo;
    }

    public string? GetCityId()
    {
        return GetValue("CityId") as string;
    }

    public string? GetCityName()
    {
        return GetValue("CityName") as string;
    }

    public bool GetNoTlsWeatherRequests()
    {
        return GetValue("NoTLSWeatherRequests") is true;
    }

    public double GetWeatherLatitude()
    {
        return GetValue("WeatherLatitude") is double value ? value : 0;
    }

    public double GetWeatherLongitude()
    {
        return GetValue("WeatherLongitude") is double value ? value : 0;
    }

    private object? GetValue(string propertyName)
    {
        var settings = EnsureSettings();
        if (settings is null)
        {
            return null;
        }

        PropertyInfo? property;
        lock (_gate)
        {
            if (!_propertyCache.TryGetValue(propertyName, out property))
            {
                property = settings.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
                _propertyCache[propertyName] = property;
            }
        }

        if (property is null)
        {
            return null;
        }

        try
        {
            return property.GetValue(settings);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"读取宿主天气设置 {propertyName} 失败：{ex.Message}");
            return null;
        }
    }

    private object? EnsureSettings()
    {
        if (_settings is not null)
        {
            return _settings;
        }

        lock (_gate)
        {
            if (_settings is not null || _lookedUp)
            {
                return _settings;
            }

            try
            {
                var settingsServiceType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(assembly => assembly.GetType("ClassIsland.Services.SettingsService", throwOnError: false))
                    .FirstOrDefault(type => type is not null)
                    ?? Type.GetType("ClassIsland.Services.SettingsService, ClassIsland", throwOnError: false);
                if (settingsServiceType is null)
                {
                    return null;
                }

                var settingsService = IAppHost.Host?.Services.GetService(settingsServiceType);
                if (settingsService is null)
                {
                    return null;
                }

                _settings = settingsServiceType
                    .GetProperty("Settings", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(settingsService);
                _lookedUp = true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"读取宿主设置服务失败：{ex.Message}");
            }

            return _settings;
        }
    }
}

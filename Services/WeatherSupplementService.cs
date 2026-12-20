using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using ClassIsland.Core.Models.Weather;
using Microsoft.Extensions.Hosting;

namespace AdvancedWeather.Services;

/// <summary>
/// 从 ClassIsland 使用的同一个天气服务补充获取 ClassIsland 模型中没有暴露的数据
/// （目前为当前紫外线指数）。只有宿主天气数据刷新时才请求，不单独做定时轮询。
/// </summary>
public sealed class WeatherSupplementService : IHostedService, IDisposable
{
    private const string WeatherAppKey = "weather20151024";
    private const string WeatherSign = "zUFJoAR2ZVrDy1vF3D07";
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan CityCacheDuration = TimeSpan.FromHours(6);
    private static readonly HttpClient HttpClient = new(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.All
    })
    {
        Timeout = RequestTimeout
    };

    private readonly WeatherDataService _weatherDataService;
    private readonly HostSettingsAccessor _settingsAccessor;
    private readonly CancellationTokenSource _disposeCts = new();
    private readonly object _stateGate = new();

    private CancellationTokenSource? _runCts;
    private Task? _fetchTask;
    private string? _cachedLocationKey;
    private double _cachedLatitude;
    private double _cachedLongitude;
    private DateTime _cityCacheTimeUtc;
    private volatile WeatherSupplementData? _data;
    private int _fetching;
    private int _started;

    public WeatherSupplementService(WeatherDataService weatherDataService, HostSettingsAccessor settingsAccessor)
    {
        _weatherDataService = weatherDataService;
        _settingsAccessor = settingsAccessor;
    }

    /// <summary>
    /// 最近一次成功获取到的补充天气数据。
    /// </summary>
    public WeatherSupplementData? Data => _data;

    /// <summary>
    /// 补充天气数据发生变化时触发。事件在后台线程触发。
    /// </summary>
    public event EventHandler<WeatherSupplementData?>? DataChanged;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _started, 1) == 1)
        {
            return Task.CompletedTask;
        }

        _runCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposeCts.Token);
        _weatherDataService.WeatherChanged += WeatherDataService_OnWeatherChanged;
        if (_weatherDataService.Current is not null)
        {
            TriggerFetch();
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _started, 0) == 0)
        {
            return;
        }

        _weatherDataService.WeatherChanged -= WeatherDataService_OnWeatherChanged;
        var cts = Interlocked.Exchange(ref _runCts, null);
        cts?.Cancel();

        Task? task;
        lock (_stateGate)
        {
            task = _fetchTask;
            _fetchTask = null;
        }

        if (task is not null)
        {
            try
            {
                await task.WaitAsync(TimeSpan.FromSeconds(3), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // 正常退出。
            }
            catch (TimeoutException)
            {
                // 网络请求超时，不再等待。
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"等待补充天气请求退出失败：{ex.Message}");
            }
        }

        cts?.Dispose();
    }

    private void WeatherDataService_OnWeatherChanged(object? sender, WeatherInfo? info)
    {
        if (info is not null)
        {
            TriggerFetch();
        }
    }

    private void TriggerFetch()
    {
        if (Volatile.Read(ref _started) == 0)
        {
            return;
        }

        if (Interlocked.Exchange(ref _fetching, 1) == 1)
        {
            return;
        }

        var runToken = _runCts?.Token ?? _disposeCts.Token;
        var task = Task.Run(async () =>
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(runToken);
                cts.CancelAfter(RequestTimeout + TimeSpan.FromSeconds(10));
                await FetchAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // 插件停用或请求超时。
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"获取补充天气数据失败：{ex.Message}");
            }
            finally
            {
                Interlocked.Exchange(ref _fetching, 0);
            }
        });

        lock (_stateGate)
        {
            _fetchTask = task;
        }
    }

    private async Task FetchAsync(CancellationToken cancellationToken)
    {
        var cityId = _settingsAccessor.GetCityId();
        if (string.IsNullOrWhiteSpace(cityId))
        {
            return;
        }

        var scheme = _settingsAccessor.GetNoTlsWeatherRequests() ? "http" : "https";
        var location = await ResolveLocationAsync(scheme, cityId, cancellationToken).ConfigureAwait(false);
        if (location is null)
        {
            return;
        }

        var (latitude, longitude) = location.Value;
        var url =
            $"{scheme}://weatherapi.market.xiaomi.com/wtr-v3/weather/all" +
            $"?latitude={latitude.ToString("0.####", CultureInfo.InvariantCulture)}" +
            $"&longitude={longitude.ToString("0.####", CultureInfo.InvariantCulture)}" +
            $"&locationKey={Uri.EscapeDataString(cityId)}&days=15" +
            $"&appKey={WeatherAppKey}&sign={WeatherSign}&isGlobal=false&locale=zh_cn";

        var json = await HttpClient.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        var uvIndex = ParseUvIndex(json);
        var data = new WeatherSupplementData
        {
            UvIndex = uvIndex,
            FetchedAt = DateTime.Now
        };

        if (_data?.UvIndex == data.UvIndex && _data is not null)
        {
            _data = data;
            return;
        }

        _data = data;
        DataChanged?.Invoke(this, data);
    }

    private async Task<(double Latitude, double Longitude)?> ResolveLocationAsync(
        string scheme,
        string cityId,
        CancellationToken cancellationToken)
    {
        var settingsLatitude = _settingsAccessor.GetWeatherLatitude();
        var settingsLongitude = _settingsAccessor.GetWeatherLongitude();
        if (Math.Abs(settingsLatitude) > 0.0001 || Math.Abs(settingsLongitude) > 0.0001)
        {
            return (settingsLatitude, settingsLongitude);
        }

        var cacheTime = DateTime.UtcNow;
        if (cityId == _cachedLocationKey
            && cacheTime - _cityCacheTimeUtc < CityCacheDuration)
        {
            return (_cachedLatitude, _cachedLongitude);
        }

        try
        {
            var infoUrl =
                $"{scheme}://weatherapi.market.xiaomi.com/wtr-v3/location/city/info" +
                $"?locationKey={Uri.EscapeDataString(cityId)}&locale=zh_cn";
            var infoJson = await HttpClient.GetStringAsync(infoUrl, cancellationToken).ConfigureAwait(false);
            if (TryParseCityLocation(infoJson, out var latitude, out var longitude))
            {
                _cachedLocationKey = cityId;
                _cachedLatitude = latitude;
                _cachedLongitude = longitude;
                _cityCacheTimeUtc = cacheTime;
                return (latitude, longitude);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"获取天气城市位置失败：{ex.Message}");
        }

        return null;
    }

    private static bool TryParseCityLocation(string json, out double latitude, out double longitude)
    {
        latitude = 0;
        longitude = 0;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object
                    && TryGetDouble(item, "latitude", out var lat)
                    && TryGetDouble(item, "longitude", out var lon))
                {
                    latitude = lat;
                    longitude = lon;
                    return true;
                }
            }
        }
        catch (JsonException)
        {
            // 数据格式异常，视为获取失败。
        }

        return false;
    }

    /// <summary>
    /// 从小米天气接口返回的 JSON 中解析当前紫外线指数。
    /// </summary>
    public static int? ParseUvIndex(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (root.TryGetProperty("current", out var current)
                && TryGetDouble(current, "uvIndex", out var currentUv))
            {
                return (int)Math.Round(currentUv, MidpointRounding.AwayFromZero);
            }

            if (root.TryGetProperty("indices", out var indices)
                && indices.TryGetProperty("indices", out var list)
                && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object
                        && item.TryGetProperty("type", out var type)
                        && type.ValueKind == JsonValueKind.String
                        && string.Equals(type.GetString(), "uvIndex", StringComparison.OrdinalIgnoreCase)
                        && TryGetDouble(item, "value", out var indexUv))
                    {
                        return (int)Math.Round(indexUv, MidpointRounding.AwayFromZero);
                    }
                }
            }
        }
        catch (JsonException)
        {
            // 数据格式异常，视为获取失败。
        }

        return null;
    }

    private static bool TryGetDouble(JsonElement element, string propertyName, out double value)
    {
        value = 0;
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(propertyName, out var property))
        {
            return false;
        }

        switch (property.ValueKind)
        {
            case JsonValueKind.Number:
                return property.TryGetDouble(out value);
            case JsonValueKind.String:
                return double.TryParse(
                    property.GetString(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out value);
            default:
                return false;
        }
    }

    public void Dispose()
    {
        try
        {
            _disposeCts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 已释放。
        }

        _runCts?.Dispose();
        _disposeCts.Dispose();
    }
}

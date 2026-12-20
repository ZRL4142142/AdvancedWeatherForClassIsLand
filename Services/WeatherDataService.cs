using System.Diagnostics;
using System.Reflection;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Models.Weather;
using Microsoft.Extensions.Hosting;

namespace AdvancedWeather.Services;

/// <summary>
/// 轮询 ClassIsland 天气服务，把最新天气数据共享给提醒提供方和主界面组件。
/// </summary>
public sealed class WeatherDataService : IHostedService, IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private static readonly PropertyInfo? InterfaceWeatherInfoProperty =
        typeof(IWeatherService).GetProperty("LastWeatherInfo", BindingFlags.Public | BindingFlags.Instance);

    private readonly IWeatherService _weatherService;
    private readonly HostSettingsAccessor _settingsAccessor;
    private readonly object _pollGate = new();
    private readonly CancellationTokenSource _disposeCts = new();

    private CancellationTokenSource? _pollCts;
    private Task? _pollTask;
    private int _started;
    private volatile WeatherInfo? _current;
    private volatile string? _lastError;
    private long _lastUpdateTicks;

    public WeatherDataService(IWeatherService weatherService, HostSettingsAccessor settingsAccessor)
    {
        _weatherService = weatherService;
        _settingsAccessor = settingsAccessor;
    }

    /// <summary>
    /// 最近一次获取到的天气数据。尚未获取到数据时为 null。
    /// </summary>
    public WeatherInfo? Current => _current;

    /// <summary>
    /// 最近一次天气数据发生变化的本地时间。
    /// </summary>
    public DateTime LastUpdateTime
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastUpdateTicks);
            return ticks == 0 ? DateTime.MinValue : new DateTime(ticks, DateTimeKind.Local);
        }
    }

    /// <summary>
    /// 最近一次读取天气数据失败的原因。
    /// </summary>
    public string? LastError => _lastError;

    /// <summary>
    /// 是否能够从当前 ClassIsland 获取天气数据。
    /// </summary>
    public bool HasWeatherSource => InterfaceWeatherInfoProperty is not null || _settingsAccessor.IsAvailable;

    /// <summary>
    /// 当拿到新的天气数据对象时触发。事件可能在后台线程触发。
    /// </summary>
    public event EventHandler<WeatherInfo?>? WeatherChanged;

    /// <summary>
    /// 当天气数据可用状态或错误状态发生变化时触发。事件可能在后台线程触发。
    /// </summary>
    public event EventHandler? StatusChanged;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _started, 1) == 1)
        {
            return Task.CompletedTask;
        }

        _pollCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposeCts.Token);
        var token = _pollCts.Token;
        _pollTask = Task.Run(() => PollLoopAsync(token), token);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _started, 0) == 0)
        {
            return;
        }

        var cts = Interlocked.Exchange(ref _pollCts, null);
        if (cts is not null)
        {
            try
            {
                await cts.CancelAsync();
            }
            catch (ObjectDisposedException)
            {
                // 已释放，忽略。
            }
        }

        var task = Interlocked.Exchange(ref _pollTask, null);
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
                // 后台读取超时，不再等待。
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"等待天气轮询任务退出失败：{ex}");
            }
        }

        cts?.Dispose();
    }

    private async Task PollLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                Poll();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"天气数据轮询失败：{ex}");
            }

            try
            {
                await Task.Delay(PollInterval, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>
    /// 重新读取一次天气数据并触发相应事件。
    /// </summary>
    public void Poll()
    {
        WeatherInfo? changedInfo = null;
        var hasNewInfo = false;
        var statusChanged = false;

        lock (_pollGate)
        {
            var info = ReadWeatherInfo(out var error);
            var newError = info is null ? error ?? "尚未获取到天气数据" : null;
            if (!string.Equals(_lastError, newError, StringComparison.Ordinal))
            {
                _lastError = newError;
                statusChanged = true;
            }

            if (info is not null && !ReferenceEquals(info, _current))
            {
                _current = info;
                changedInfo = info;
                hasNewInfo = true;
                Interlocked.Exchange(ref _lastUpdateTicks, DateTime.Now.Ticks);
            }
        }

        if (hasNewInfo)
        {
            WeatherChanged?.Invoke(this, changedInfo);
        }

        if (statusChanged)
        {
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// 请求 ClassIsland 立即刷新天气，并读取刷新后的结果。
    /// </summary>
    public async Task<bool> RefreshWeatherAsync()
    {
        try
        {
            await _weatherService.QueryWeatherAsync();
            Poll();
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"刷新天气失败：{ex}");
            _lastError = $"刷新天气失败：{ex.Message}";
            StatusChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }
    }

    private WeatherInfo? ReadWeatherInfo(out string? error)
    {
        if (InterfaceWeatherInfoProperty is not null)
        {
            try
            {
                if (!_weatherService.IsWeatherRefreshed)
                {
                    error = "正在等待 ClassIsland 获取天气数据…";
                    return null;
                }

                var info = InterfaceWeatherInfoProperty.GetValue(_weatherService) as WeatherInfo;
                if (info is null)
                {
                    error = "ClassIsland 尚未返回天气数据…";
                    return null;
                }

                error = null;
                return info;
            }
            catch (Exception ex)
            {
                error = $"读取天气数据失败：{ex.Message}";
                return null;
            }
        }

        if (!_settingsAccessor.IsAvailable)
        {
            error = "当前 ClassIsland 版本未提供天气数据接口，请更新到包含 IWeatherService.LastWeatherInfo 的版本。";
            return null;
        }

        try
        {
            if (!_weatherService.IsWeatherRefreshed)
            {
                error = "正在等待 ClassIsland 获取天气数据…";
                return null;
            }

            var fallbackInfo = _settingsAccessor.GetLastWeatherInfo();
            if (fallbackInfo is null)
            {
                error = "ClassIsland 尚未返回天气数据…";
                return null;
            }

            error = null;
            return fallbackInfo;
        }
        catch (Exception ex)
        {
            error = $"读取天气数据失败：{ex.Message}";
            return null;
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
            // 忽略。
        }

        _pollCts?.Dispose();
        _disposeCts.Dispose();
    }
}

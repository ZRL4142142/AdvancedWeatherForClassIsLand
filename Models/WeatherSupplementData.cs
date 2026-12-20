namespace AdvancedWeather.Services;

/// <summary>
/// 补充天气数据。ClassIsland 的天气模型没有暴露紫外线指数。
/// </summary>
public sealed class WeatherSupplementData
{
    public int? UvIndex { get; init; }

    public DateTime FetchedAt { get; init; } = DateTime.Now;
}

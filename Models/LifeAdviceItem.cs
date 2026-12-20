namespace AdvancedWeather.Models;

/// <summary>
/// 一条生活建议。
/// </summary>
public sealed class LifeAdviceItem
{
    public string Label { get; init; } = "";

    public string Advice { get; init; } = "";

    public string IconGlyph { get; init; } = "";
}

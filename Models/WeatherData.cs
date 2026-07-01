namespace BLAZOR.Models;

public class WeatherData
{
    public string? City { get; set; } = string.Empty;
    public double? Temperature { get; set; }
    public double? FeelsLike { get; set; }
    public double? Windspeed { get; set; }
    public int? Humidity { get; set; }
    public int? Pressure { get; set; }
    public string? WeatherDescription { get; set; } = string.Empty;
    public string? WeatherIcon { get; set; } = string.Empty;
    public DateTime? LastUpdated { get; set; } = DateTime.UtcNow;
    public DateTime? Sunrise { get; set; }
    public DateTime? Sunset { get; set; }
}

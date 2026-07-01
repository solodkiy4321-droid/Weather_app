using BLAZOR.Models;

namespace BLAZOR.Services.Interfaces;

public interface IWeatherService
{
    Task<WeatherData> GetCurrentWeatherAsync(string? city = null, double? Latitude = null, double? Longitude = null);
}
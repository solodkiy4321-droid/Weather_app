using BLAZOR.Models;
using BLAZOR.Services.Interfaces;
using System.Text.Json;
using System.Globalization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace BLAZOR.Services.Implementations;

public class MeteoserviceWeatherService : IWeatherService
{
    private readonly HttpClient _httpClient;
    private readonly IMemoryCache _cache;
    private readonly ILogger<MeteoserviceWeatherService> _logger;

    public MeteoserviceWeatherService(HttpClient httpClient, IMemoryCache cache, ILogger<MeteoserviceWeatherService> logger)
    {
        _httpClient = httpClient;
        _cache = cache;
        _logger = logger;
    }

    public async Task<WeatherData> GetCurrentWeatherAsync(string? city = null, double? lat = null, double? lon = null)
    {
        var correlationId = Guid.NewGuid().ToString()[..8];
        var location = city ?? $"{lat}_{lon}";

        _logger.LogInformation("[{CorrelationId}] Handling weather request for {Location}", correlationId, location);

        try
        {
            var cacheKey = $"weather_{city ?? $"{lat}_{lon}"}";
            _logger.LogDebug("[{CorrelationId}] Checking cache for key {CacheKey}", correlationId, cacheKey);

            if (_cache.TryGetValue(cacheKey, out WeatherData? cachedData))
            {
                _logger.LogInformation("[{CorrelationId}] Cache hit for {Location}", correlationId, location);
                return cachedData!;
            }

            _logger.LogDebug("[{CorrelationId}] Cache miss for {Location}, proceeding to API call", correlationId, location);

            if (!string.IsNullOrWhiteSpace(city))
            {
                _logger.LogDebug("[{CorrelationId}] Performing geocoding for city {City}", correlationId, city);

                var geoUrl = $"https://geocoding-api.open-meteo.com/v1/search?name={city}&count=1&language=ru&format=json";
                var geoResponse = await _httpClient.GetAsync(geoUrl);
                geoResponse.EnsureSuccessStatusCode();

                var geoJson = await geoResponse.Content.ReadAsStringAsync();

                using var geoDoc = JsonDocument.Parse(geoJson);
                var root = geoDoc.RootElement;

                if (!root.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
                {
                    _logger.LogWarning("[{CorrelationId}] City {City} not found in geocoding", correlationId, city);
                    return new WeatherData
                    {
                        City = city,
                        Temperature = null,
                        WeatherDescription = "Город не найден"
                    };
                }

                var firstResult = results[0];
                lat = firstResult.GetProperty("latitude").GetDouble();
                lon = firstResult.GetProperty("longitude").GetDouble();
                var cityName = firstResult.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : city;
                var country = firstResult.TryGetProperty("country", out var countryProp) ? countryProp.GetString() : "";

                _logger.LogInformation("[{CorrelationId}] Geocoding succeeded: {City}, ({Latitude}, {Longitude})",
                    correlationId, cityName, country, lat, lon);
            }

            if (!lat.HasValue || !lon.HasValue)
            {
                _logger.LogWarning("[{CorrelationId}] Missing coordinates for {Location}", correlationId, location);
                return new WeatherData
                {
                    City = city ?? "Unknown",
                    Temperature = null,
                    WeatherDescription = "Координаты не определены"
                };
            }

            var latStr = lat.Value.ToString(CultureInfo.InvariantCulture);
            var lonStr = lon.Value.ToString(CultureInfo.InvariantCulture);

            var weatherUrl = $"https://api.open-meteo.com/v1/forecast?" +
                             $"latitude={latStr}&longitude={lonStr}" +
                             $"&current_weather=true" +
                             $"&hourly=temperature_2m,relativehumidity_2m,pressure_msl" +
                             $"&daily=sunrise,sunset" +
                             $"&timezone=auto";

            _logger.LogDebug("[{CorrelationId}] Calling Open-Meteo API for coordinates ({Lat}, {Lon})", correlationId, latStr, lonStr);

            var startTime = DateTime.UtcNow;
            var weatherResponse = await _httpClient.GetAsync(weatherUrl);
            weatherResponse.EnsureSuccessStatusCode();

            var elapsed = (DateTime.UtcNow - startTime).TotalMilliseconds;
            _logger.LogInformation("[{CorrelationId}] Open-Meteo API responded in {Elapsed:F0} ms", correlationId, elapsed);

            var weatherJson = await weatherResponse.Content.ReadAsStringAsync();

            using var weatherDoc = JsonDocument.Parse(weatherJson);
            var weatherRoot = weatherDoc.RootElement;

            if (weatherRoot.TryGetProperty("error", out var errorProp) && errorProp.GetBoolean())
            {
                var reason = weatherRoot.TryGetProperty("reason", out var reasonProp) ? reasonProp.GetString() : "Unknown error";
                _logger.LogWarning("[{CorrelationId}] Open-Meteo API returned error: {Reason}", correlationId, reason);
                return new WeatherData
                {
                    City = city,
                    Temperature = null,
                    WeatherDescription = $"Ошибка API: {reason}"
                };
            }

            _logger.LogDebug("[{CorrelationId}] Parsing Open-Meteo API response", correlationId);

            var current = weatherRoot.GetProperty("current_weather");
            var temperature = current.GetProperty("temperature").GetDouble();
            var windspeed = current.TryGetProperty("windspeed", out var windProp) ? windProp.GetDouble() : (double?)null;
            var weatherCode = current.TryGetProperty("weathercode", out var codeProp) ? codeProp.GetInt32() : 0;
            var currentTime = current.TryGetProperty("time", out var timeProp) ? timeProp.GetString() : null;

            int? humidity = null;
            int? pressure = null;

            if (weatherRoot.TryGetProperty("hourly", out var hourly))
            {
                if (hourly.TryGetProperty("relativehumidity_2m", out var humidities) && humidities.GetArrayLength() > 0)
                {
                    humidity = (int?)Math.Round(humidities[0].GetDouble());
                }

                if (hourly.TryGetProperty("pressure_msl", out var pressures) && pressures.GetArrayLength() > 0)
                {
                    pressure = (int?)Math.Round(pressures[0].GetDouble());
                }
            }

            DateTime? sunrise = null;
            DateTime? sunset = null;

            if (weatherRoot.TryGetProperty("daily", out var daily))
            {
                if (daily.TryGetProperty("sunrise", out var sunriseProp) && sunriseProp.GetArrayLength() > 0)
                {
                    var sunriseStr = sunriseProp[0].GetString();
                    if (!string.IsNullOrEmpty(sunriseStr))
                    {
                        sunrise = DateTime.Parse(sunriseStr, CultureInfo.InvariantCulture);
                    }
                }

                if (daily.TryGetProperty("sunset", out var sunsetProp) && sunsetProp.GetArrayLength() > 0)
                {
                    var sunsetStr = sunsetProp[0].GetString();
                    if (!string.IsNullOrEmpty(sunsetStr))
                    {
                        sunset = DateTime.Parse(sunsetStr, CultureInfo.InvariantCulture);
                    }
                }
            }

            var result = new WeatherData
            {
                City = city,
                Temperature = temperature,
                Windspeed = windspeed,
                Humidity = humidity,
                Pressure = pressure,
                LastUpdated = string.IsNullOrEmpty(currentTime) ? DateTime.UtcNow : DateTime.Parse(currentTime, CultureInfo.InvariantCulture).ToUniversalTime(),
                Sunrise = sunrise,
                Sunset = sunset
            };

            _cache.Set(cacheKey, result, TimeSpan.FromMinutes(10));
            _logger.LogInformation("[{CorrelationId}] Weather data for {Location} cached successfully (Temperature: {Temperature}°C)",
                correlationId, location, temperature);

            return result;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "[{CorrelationId}] HTTP error while fetching weather for {Location}", correlationId, location);
            return new WeatherData
            {
                City = city,
                Temperature = null,
                WeatherDescription = $"Сетевая ошибка: {ex.Message}"
            };
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "[{CorrelationId}] JSON parsing error for {Location}", correlationId, location);
            return new WeatherData
            {
                City = city,
                Temperature = null,
                WeatherDescription = "Ошибка обработки данных"
            };
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "[{CorrelationId}] Unhandled exception while fetching weather for {Location}", correlationId, location);
            return new WeatherData
            {
                City = city,
                Temperature = null,
                WeatherDescription = $"Внутренняя ошибка: {ex.Message}"
            };
        }
    }
}
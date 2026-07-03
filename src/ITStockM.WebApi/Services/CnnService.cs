using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ITStockM.WebApi.Services;

public class CnnService : ICnnService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<CnnService> _logger;
    private readonly string _baseUrl;
    private readonly string _predictEndpoint;
    private readonly string _healthEndpoint;
    private readonly int _timeoutSeconds;

    public CnnService(HttpClient httpClient, IConfiguration configuration, ILogger<CnnService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        _baseUrl = (configuration["CnnApi:BaseUrl"] ?? "http://localhost:3000").TrimEnd('/');
        _predictEndpoint = configuration["CnnApi:PredictEndpoint"] ?? "/predict";
        _healthEndpoint = configuration["CnnApi:HealthEndpoint"] ?? "/health";
        _timeoutSeconds = configuration.GetValue("CnnApi:TimeoutSeconds", 30);
        _httpClient.Timeout = TimeSpan.FromSeconds(_timeoutSeconds);
    }

    public async Task<CnnClassificationResponse> ClassifyImageAsync(Stream imageStream, string fileName)
    {
        try
        {
            using var content = new MultipartFormDataContent();
            var streamContent = new StreamContent(imageStream);
            streamContent.Headers.ContentType = new MediaTypeHeaderValue(GetMimeType(fileName));
            content.Add(streamContent, "file", fileName);

            var url = $"{_baseUrl}{_predictEndpoint}";
            _logger.LogInformation("Sending image {FileName} to CNN API at {Url}", fileName, url);

            var response = await _httpClient.PostAsync(url, content);
            var responseBody = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("CNN API failed. Status: {Status}, Body: {Body}", (int)response.StatusCode, responseBody);
                return new CnnClassificationResponse
                {
                    Success = false,
                    Error = $"CNN API error {(int)response.StatusCode}: {responseBody}"
                };
            }

            var result = JsonSerializer.Deserialize<CnnClassificationResponse>(responseBody, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (result == null)
            {
                return new CnnClassificationResponse
                {
                    Success = false,
                    Error = "Invalid response from CNN API"
                };
            }

            result.Success = true;
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error calling CNN API");
            return new CnnClassificationResponse
            {
                Success = false,
                Error = $"Connection error: {ex.Message}"
            };
        }
    }

    public async Task<bool> HealthCheckAsync()
    {
        try
        {
            var url = $"{_baseUrl}{_healthEndpoint}";
            var response = await _httpClient.GetAsync(url);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private static string GetMimeType(string fileName)
    {
        var ext = Path.GetExtension(fileName)?.ToLowerInvariant();
        return ext switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };
    }
}

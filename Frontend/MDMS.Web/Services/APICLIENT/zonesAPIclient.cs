using System.Net.Http.Json;
using MDMS.Web.DTOs;

namespace MDMS.Web.Services.ApiClient;

public sealed class ZonesApiClient(HttpClient http)
{
    private readonly HttpClient _http = http;

    public Task<List<ZoneDto>?> GetZonesAsync(CancellationToken cancellationToken = default)
    {
        return _http.GetFromJsonAsync<List<ZoneDto>>("api/zones", cancellationToken);
    }
}

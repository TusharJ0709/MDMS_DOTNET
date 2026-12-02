using System.Net.Http.Json;
using MDMS.Web.DTOs;

namespace MDMS.Web.Services.ApiClient;

public sealed class ZonesApiClient
{
    private readonly HttpClient _http;

    public ZonesApiClient(IHttpClientFactory factory)
    {
        _http = factory.CreateClient("MDMS.API");
    }

    public Task<List<ZoneDto>?> GetZonesAsync(CancellationToken cancellationToken = default)
    {
        return _http.GetFromJsonAsync<List<ZoneDto>>("api/zones", cancellationToken);
    }
}
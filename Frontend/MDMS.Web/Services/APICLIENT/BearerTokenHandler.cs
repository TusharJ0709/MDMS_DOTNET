using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace MDMS.Web.Services.ApiClient;

public sealed class SessionExpiredException() : Exception("Your session has expired. Please sign in again.");

public sealed class BearerTokenHandler(
    IHttpContextAccessor httpContextAccessor,
    IHttpClientFactory httpClientFactory) : DelegatingHandler
{
    private const string RefreshCookieName = "mdms_refresh_token";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var context = httpContextAccessor.HttpContext;
        if (context?.User.Identity?.IsAuthenticated != true)
            return await base.SendAsync(request, cancellationToken);

        var accessToken = await context.GetTokenAsync("access_token");
        var expiresAtStr = await context.GetTokenAsync("expires_at");
        var isProactivelyExpired = DateTime.TryParse(expiresAtStr, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var exp)
            && exp <= DateTime.UtcNow.AddSeconds(15);

        if (isProactivelyExpired)
        {
            var refreshed = await TrySilentRefreshAsync(context, cancellationToken);
            if (!refreshed.Succeeded)
                throw new SessionExpiredException();

            accessToken = refreshed.AccessToken;
        }

        if (!string.IsNullOrWhiteSpace(accessToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        // Buffer content before initial send so we can safely replay once on 401
        byte[]? bufferedBody = null;
        string? contentType = null;
        if (request.Content is not null)
        {
            bufferedBody = await request.Content.ReadAsByteArrayAsync(cancellationToken);
            contentType = request.Content.Headers.ContentType?.ToString();
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
            return response;

        response.Dispose();
        var retryRefresh = await TrySilentRefreshAsync(context, cancellationToken);
        if (!retryRefresh.Succeeded || string.IsNullOrWhiteSpace(retryRefresh.AccessToken))
            throw new SessionExpiredException();

        using var retryRequest = CloneRequest(request, bufferedBody, contentType, retryRefresh.AccessToken);
        return await base.SendAsync(retryRequest, cancellationToken);
    }

    private async Task<(bool Succeeded, string? AccessToken)> TrySilentRefreshAsync(HttpContext context, CancellationToken ct)
    {
        var rawRefresh = context.Request.Cookies[RefreshCookieName];
        if (string.IsNullOrWhiteSpace(rawRefresh))
            rawRefresh = await context.GetTokenAsync("refresh_token");

        if (string.IsNullOrWhiteSpace(rawRefresh))
            return (false, null);

        var authClient = httpClientFactory.CreateClient("MDMS.API.Auth");
        using var refreshReq = new HttpRequestMessage(HttpMethod.Post, "api/auth/refresh")
        {
            Content = JsonContent.Create(new { RefreshToken = rawRefresh })
        };
        refreshReq.Headers.Add("Cookie", $"{RefreshCookieName}={Uri.EscapeDataString(rawRefresh)}");

        using var refreshResp = await authClient.SendAsync(refreshReq, ct);
        if (!refreshResp.IsSuccessStatusCode)
            return (false, null);

        if (refreshResp.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            foreach (var c in setCookies)
                context.Response.Headers.Append("Set-Cookie", c);
        }

        var auth = await refreshResp.Content.ReadFromJsonAsync<MdmsApiClient.LoginResponseDto>(cancellationToken: ct);
        if (auth is null || string.IsNullOrWhiteSpace(auth.AccessToken))
            return (false, null);

        var authResult = await context.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        if (authResult.Succeeded && authResult.Principal is not null && authResult.Properties is not null)
        {
            authResult.Properties.UpdateTokenValue("access_token", auth.AccessToken);
            authResult.Properties.UpdateTokenValue("expires_at", auth.ExpiresAtUtc.ToString("O"));
            if (!string.IsNullOrWhiteSpace(auth.RefreshToken))
                authResult.Properties.UpdateTokenValue("refresh_token", auth.RefreshToken);

            await context.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                authResult.Principal,
                authResult.Properties);
        }

        return (true, auth.AccessToken);
    }

    private static HttpRequestMessage CloneRequest(
        HttpRequestMessage original, byte[]? body, string? contentType, string newBearerToken)
    {
        var clone = new HttpRequestMessage(original.Method, original.RequestUri);
        foreach (var header in original.Headers)
        {
            if (!header.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase))
                clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
        clone.Headers.Authorization = new AuthenticationHeaderValue("Bearer", newBearerToken);

        if (body is not null)
        {
            clone.Content = new ByteArrayContent(body);
            if (!string.IsNullOrWhiteSpace(contentType))
                clone.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        }

        return clone;
    }
}

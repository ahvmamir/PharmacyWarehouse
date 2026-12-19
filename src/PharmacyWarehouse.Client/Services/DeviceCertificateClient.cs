using PharmacyWarehouse.Domain.Contracts;

namespace PharmacyWarehouse.Client.Services;

public sealed class DeviceCertificateClient
{
    private readonly HttpClient _http;

    public DeviceCertificateClient(HttpClient http)
    {
        _http = http;
    }

    public Task<ApiResult<CaInfoResponse>> GetAsync() =>
        ApiSender.SendAsync<CaInfoResponse>(ct => _http.GetAsync(ApiRoutes.CaInfo, ct));
}

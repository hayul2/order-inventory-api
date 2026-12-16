namespace OrderInventoryApi.Security;

/// <summary>appsettings.json의 Jwt 섹션 설정값</summary>
public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "OrderInventoryApi";

    public string Audience { get; set; } = "OrderInventoryApiClients";

    /// <summary>HMAC-SHA256 서명 키(최소 32자 이상)</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>액세스 토큰 만료 시간(분)</summary>
    public int ExpiryMinutes { get; set; } = 60;
}

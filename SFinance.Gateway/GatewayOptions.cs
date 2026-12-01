namespace SFinance.Gateway;

public sealed class GatewayOptions
{
    public bool Enabled { get; set; }
    public bool PartnerApprovalConfirmed { get; set; }
    public bool EgressWhitelistConfirmed { get; set; }
    public bool CompatibilityConfirmed { get; set; }
    public bool AllowLocalCompatibilityTest { get; set; }
    public bool LocalFacadeEnabled { get; set; }
    public bool LocalSharedOriginApproved { get; set; }
    public string LocalFacadeOrigin { get; set; } = "";
    public string LocalCrmBackendOrigin { get; set; } = "";
    public string PartnerLoginPathAndQuery { get; set; } = "";
    public bool NetworkBoundaryConfirmed { get; set; }
    public bool CookiePolicyReviewed { get; set; }
    public string UpstreamOrigin { get; set; } = "";
    public string PublicOrigin { get; set; } = "";
    public string[] CrmHosts { get; set; } = [];
    public string[] AllowedClientNetworks { get; set; } = [];
    public string[] PartnerCookieNames { get; set; } = [];
    public string[] PartnerCookieDomains { get; set; } = [];
    public string[] AdditionalRequestHeaders { get; set; } = [];
    public bool ForwardPartnerBearerToken { get; set; }
    public int ActivityTimeoutSeconds { get; set; } = 120;
    public long MaxRequestBodyBytes { get; set; } = 52428800;
}

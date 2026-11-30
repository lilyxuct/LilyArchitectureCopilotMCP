using System.Security.Claims;

public sealed record EntraUser(Guid TenantId, Guid ObjectId)
{
    public static EntraUser? FromPrincipal(ClaimsPrincipal principal)
    {
        // JWT claims may be mapped to their long claim-type names.
        var tenant = principal.FindFirst("tid")?.Value
            ?? principal.FindFirst(
                "http://schemas.microsoft.com/identity/claims/tenantid")?.Value;

        var objectId = principal.FindFirst("oid")?.Value
            ?? principal.FindFirst(
                "http://schemas.microsoft.com/identity/claims/objectidentifier")?.Value;

        if (!Guid.TryParse(tenant, out var tenantId) ||
            !Guid.TryParse(objectId, out var userId))
        {
            return null;
        }

        return new EntraUser(tenantId, userId);
    }
}

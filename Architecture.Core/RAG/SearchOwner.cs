using System;

namespace Architecture.Core.Rag;

// Identity comes from a validated Entra access token.
public sealed record SearchOwner(Guid TenantId, Guid ObjectId);
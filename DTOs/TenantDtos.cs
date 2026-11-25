namespace ClearwaterERP.Api.DTOs;

public record TenantDto(Guid Id, string Name, string Plan, bool IsActive, DateTime CreatedAt);

public record UpdateTenantRequest(string Name);

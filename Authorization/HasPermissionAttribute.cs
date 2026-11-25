using Microsoft.AspNetCore.Authorization;

namespace ClearwaterERP.Api.Authorization;

/// <summary>Usage: <c>[HasPermission(Permissions.UsersManage)]</c> on a controller or action.</summary>
public sealed class HasPermissionAttribute(string permission)
    : AuthorizeAttribute(PermissionPolicyProvider.PolicyPrefix + permission);

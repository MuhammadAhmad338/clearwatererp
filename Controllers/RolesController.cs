using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

[ApiController]
[Route("api/roles")]
public class RolesController(RoleService roles) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.RolesView)]
    public async Task<ActionResult<List<RoleDto>>> List(CancellationToken ct) =>
        Ok(await roles.ListAsync(ct));

    /// <summary>Every permission key that can be put on a role.</summary>
    [HttpGet("permissions")]
    [HasPermission(Permissions.RolesView)]
    public ActionResult<IReadOnlyList<string>> AllPermissions() => Ok(Permissions.All);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.RolesView)]
    public async Task<ActionResult<RoleDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await roles.GetAsync(id, ct));

    [HttpPost]
    [HasPermission(Permissions.RolesManage)]
    public async Task<ActionResult<RoleDto>> Create(SaveRoleRequest request, CancellationToken ct)
    {
        var role = await roles.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = role.Id }, role);
    }

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.RolesManage)]
    public async Task<ActionResult<RoleDto>> Update(Guid id, SaveRoleRequest request, CancellationToken ct) =>
        Ok(await roles.UpdateAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.RolesManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await roles.DeleteAsync(id, ct);
        return NoContent();
    }
}

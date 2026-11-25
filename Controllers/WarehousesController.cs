using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Services.Inventory;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

[ApiController]
[Route("api/warehouses")]
[Tags("Inventory")]
public class WarehousesController(WarehouseService warehouses) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.InventoryView)]
    public async Task<ActionResult<List<WarehouseDto>>> List([FromQuery] bool includeInactive, CancellationToken ct) =>
        Ok(await warehouses.ListAsync(includeInactive, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.InventoryView)]
    public async Task<ActionResult<WarehouseDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await warehouses.GetAsync(id, ct));

    [HttpPost]
    [HasPermission(Permissions.InventoryManage)]
    public async Task<ActionResult<WarehouseDto>> Create(SaveWarehouseRequest request, CancellationToken ct)
    {
        var warehouse = await warehouses.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = warehouse.Id }, warehouse);
    }

    /// <summary>Setting isDefault to true moves the default here from the old default warehouse.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.InventoryManage)]
    public async Task<ActionResult<WarehouseDto>> Update(Guid id, SaveWarehouseRequest request, CancellationToken ct) =>
        Ok(await warehouses.UpdateAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.InventoryManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await warehouses.DeleteAsync(id, ct);
        return NoContent();
    }
}

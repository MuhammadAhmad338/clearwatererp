using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Services.Inventory;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

[ApiController]
[Route("api/categories")]
[Tags("Inventory")]
public class CategoriesController(CatalogService catalog) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.InventoryView)]
    public async Task<ActionResult<List<CategoryDto>>> List(CancellationToken ct) =>
        Ok(await catalog.ListCategoriesAsync(ct));

    [HttpPost]
    [HasPermission(Permissions.InventoryManage)]
    public async Task<ActionResult<CategoryDto>> Create(SaveCategoryRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await catalog.CreateCategoryAsync(request, ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.InventoryManage)]
    public async Task<ActionResult<CategoryDto>> Update(Guid id, SaveCategoryRequest request, CancellationToken ct) =>
        Ok(await catalog.UpdateCategoryAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.InventoryManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await catalog.DeleteCategoryAsync(id, ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/units")]
[Tags("Inventory")]
public class UnitsController(CatalogService catalog) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.InventoryView)]
    public async Task<ActionResult<List<UnitDto>>> List(CancellationToken ct) =>
        Ok(await catalog.ListUnitsAsync(ct));

    [HttpPost]
    [HasPermission(Permissions.InventoryManage)]
    public async Task<ActionResult<UnitDto>> Create(SaveUnitRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await catalog.CreateUnitAsync(request, ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.InventoryManage)]
    public async Task<ActionResult<UnitDto>> Update(Guid id, SaveUnitRequest request, CancellationToken ct) =>
        Ok(await catalog.UpdateUnitAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.InventoryManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await catalog.DeleteUnitAsync(id, ct);
        return NoContent();
    }
}

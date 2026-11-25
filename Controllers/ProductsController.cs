using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Services.Inventory;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

[ApiController]
[Route("api/products")]
[Tags("Inventory")]
public class ProductsController(ProductService products) : ControllerBase
{
    /// <summary>Search and page through products. Each result includes its total stock on hand.</summary>
    [HttpGet]
    [HasPermission(Permissions.InventoryView)]
    public async Task<ActionResult<PagedResult<ProductDto>>> List([FromQuery] ProductQuery query, CancellationToken ct) =>
        Ok(await products.ListAsync(query, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.InventoryView)]
    public async Task<ActionResult<ProductDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await products.GetAsync(id, ct));

    /// <summary>Look up a product by scanned barcode, falling back to SKU.</summary>
    [HttpGet("by-code/{code}")]
    [HasPermission(Permissions.InventoryView)]
    public async Task<ActionResult<ProductDto>> GetByCode(string code, CancellationToken ct) =>
        Ok(await products.GetByCodeAsync(code, ct));

    [HttpPost]
    [HasPermission(Permissions.InventoryManage)]
    public async Task<ActionResult<ProductDto>> Create(SaveProductRequest request, CancellationToken ct)
    {
        var product = await products.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = product.Id }, product);
    }

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.InventoryManage)]
    public async Task<ActionResult<ProductDto>> Update(Guid id, SaveProductRequest request, CancellationToken ct) =>
        Ok(await products.UpdateAsync(id, request, ct));

    /// <summary>Only works for products with no stock history. Otherwise set isActive to false.</summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.InventoryManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await products.DeleteAsync(id, ct);
        return NoContent();
    }
}

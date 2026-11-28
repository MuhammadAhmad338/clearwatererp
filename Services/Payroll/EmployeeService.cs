using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Inventory;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Payroll;

/// <summary>Employees on the payroll. Someone who leaves gets a LeftOn date; delete is only for mistakes.</summary>
public sealed class EmployeeService(AppDbContext db, NumberingService numbering)
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    public async Task<PagedResult<EmployeeDto>> ListAsync(EmployeeQuery query, CancellationToken ct)
    {
        var today = Today;
        var employees = db.Employees.AsNoTracking();

        if (!query.IncludeLeft) employees = employees.Where(e => e.LeftOn == null || e.LeftOn >= today);
        if (query.PayFrequency is { } frequency) employees = employees.Where(e => e.PayFrequency == frequency);
        if (!string.IsNullOrWhiteSpace(query.Department)) employees = employees.Where(e => e.Department == query.Department.Trim());
        if (Search.Pattern(query.Search) is { } pattern)
        {
            employees = employees.Where(e =>
                EF.Functions.ILike(e.Name, pattern, Search.Escape) ||
                EF.Functions.ILike(e.Code, pattern, Search.Escape) ||
                EF.Functions.ILike(e.Phone!, pattern, Search.Escape) ||
                EF.Functions.ILike(e.NationalId!, pattern, Search.Escape) ||
                EF.Functions.ILike(e.Designation!, pattern, Search.Escape));
        }

        var total = await employees.CountAsync(ct);
        var items = await Project(employees.OrderBy(e => e.Name).Skip(query.Skip).Take(query.PageSize), today).ToListAsync(ct);
        return new PagedResult<EmployeeDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<EmployeeDto> GetAsync(Guid id, CancellationToken ct) =>
        await Project(db.Employees.AsNoTracking().Where(e => e.Id == id), Today).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Employee not found.");

    public async Task<EmployeeDto> CreateAsync(SaveEmployeeRequest request, CancellationToken ct)
    {
        var employee = await db.InTransactionAsync(async () =>
        {
            var code = string.IsNullOrWhiteSpace(request.Code)
                ? await numbering.NextAsync(DocumentSeries.EmployeeCode, ct)
                : request.Code.Trim().ToUpperInvariant();
            await EnsureCodeFreeAsync(code, null, ct);

            var employee = new Employee { Code = code, Name = "" };
            Apply(employee, request);
            db.Employees.Add(employee);
            await SaveAsync(ct);
            return employee;
        }, ct);

        return await GetAsync(employee.Id, ct);
    }

    public async Task<EmployeeDto> UpdateAsync(Guid id, SaveEmployeeRequest request, CancellationToken ct)
    {
        var employee = await FindAsync(id, ct);
        if (!string.IsNullOrWhiteSpace(request.Code))
        {
            var code = request.Code.Trim().ToUpperInvariant();
            await EnsureCodeFreeAsync(code, id, ct);
            employee.Code = code;
        }

        Apply(employee, request);
        await SaveAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Only employees with no payslips or loans. Set a leaving date for everyone else.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var employee = await FindAsync(id, ct);
        if (await db.Payslips.AnyAsync(p => p.EmployeeId == id, ct) || await db.EmployeeLoans.AnyAsync(l => l.EmployeeId == id, ct))
            throw new BusinessRuleException("This employee has payslips or loans. Set a leaving date instead.");

        db.Employees.Remove(employee);
        await db.SaveChangesAsync(ct);
    }

    internal async Task<Employee> FindAsync(Guid id, CancellationToken ct) =>
        await db.Employees.FirstOrDefaultAsync(e => e.Id == id, ct)
        ?? throw new NotFoundException("Employee not found.");

    private IQueryable<EmployeeDto> Project(IQueryable<Employee> employees, DateOnly today) =>
        employees.Select(e => new EmployeeDto(
            e.Id, e.Code, e.Name, e.NationalId, e.Phone, e.Address, e.Designation, e.Department,
            e.JoinDate, e.LeftOn, e.LeftOn == null || e.LeftOn >= today,
            e.PayFrequency, e.Salary, e.OvertimeRatePerHour, e.BankAccount, e.Notes,
            db.EmployeeLoans.Where(l => l.EmployeeId == e.Id && l.Status == EmployeeLoanStatus.Active)
                .Sum(l => l.Amount - l.Recovered),
            e.CreatedAt));

    private static void Apply(Employee e, SaveEmployeeRequest r)
    {
        e.Name = r.Name.Trim();
        e.NationalId = Clean(r.NationalId);
        e.Phone = Clean(r.Phone);
        e.Address = Clean(r.Address);
        e.Designation = Clean(r.Designation);
        e.Department = Clean(r.Department);
        e.JoinDate = r.JoinDate;
        e.LeftOn = r.LeftOn;
        e.PayFrequency = r.PayFrequency;
        e.Salary = r.Salary;
        e.OvertimeRatePerHour = r.OvertimeRatePerHour;
        e.BankAccount = Clean(r.BankAccount);
        e.Notes = Clean(r.Notes);
    }

    private async Task EnsureCodeFreeAsync(string code, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Employees.AnyAsync(e => e.Code == code && e.Id != exceptId, ct))
            throw new ConflictException($"Employee code '{code}' is already in use.");
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            throw new ConflictException("That employee code is already in use.");
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

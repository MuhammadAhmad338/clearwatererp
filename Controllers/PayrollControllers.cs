using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Payroll;
using ClearwaterERP.Api.Services.Subscriptions;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

/// <summary>Employees on the payroll, paid monthly or weekly. Pro plan.</summary>
[ApiController]
[Route("api/payroll/employees")]
[Tags("Payroll")]
[RequiresFeature(PlanFeature.Payroll)]
public class EmployeesController(EmployeeService employees) : ControllerBase
{
    /// <summary>Current employees by name; includeLeft=true to include those who left.</summary>
    [HttpGet]
    [HasPermission(Permissions.PayrollView)]
    public async Task<ActionResult<PagedResult<EmployeeDto>>> List([FromQuery] EmployeeQuery query, CancellationToken ct) =>
        Ok(await employees.ListAsync(query, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.PayrollView)]
    public async Task<ActionResult<EmployeeDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await employees.GetAsync(id, ct));

    /// <summary>Leave code empty to auto-number (E-00001). Salary is per month or per week, by payFrequency.</summary>
    [HttpPost]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<ActionResult<EmployeeDto>> Create(SaveEmployeeRequest request, CancellationToken ct)
    {
        var employee = await employees.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = employee.Id }, employee);
    }

    /// <summary>Set leftOn when someone leaves. Changes apply to pay runs created or refreshed afterwards.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<ActionResult<EmployeeDto>> Update(Guid id, SaveEmployeeRequest request, CancellationToken ct) =>
        Ok(await employees.UpdateAsync(id, request, ct));

    /// <summary>Only employees with no payslips or loans.</summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await employees.DeleteAsync(id, ct);
        return NoContent();
    }
}

/// <summary>Salary advances and loans, recovered from payslips. Pro plan.</summary>
[ApiController]
[Route("api/payroll/loans")]
[Tags("Payroll")]
[RequiresFeature(PlanFeature.Payroll)]
public class EmployeeLoansController(EmployeeLoanService loans) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.PayrollView)]
    public async Task<ActionResult<PagedResult<EmployeeLoanDto>>> List([FromQuery] EmployeeLoanQuery query, CancellationToken ct) =>
        Ok(await loans.ListAsync(query, ct));

    /// <summary>Includes every pay run that recovers from it.</summary>
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.PayrollView)]
    public async Task<ActionResult<EmployeeLoanDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await loans.GetAsync(id, ct));

    /// <summary>Gets the next LOAN- number. instalmentAmount defaults to the full amount (typical for an advance).</summary>
    [HttpPost]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<ActionResult<EmployeeLoanDto>> Create(CreateEmployeeLoanRequest request, CancellationToken ct)
    {
        var loan = await loans.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = loan.Id }, loan);
    }

    /// <summary>Changes the default deduction for pay runs created from now on.</summary>
    [HttpPut("{id:guid}/instalment")]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<ActionResult<EmployeeLoanDto>> UpdateInstalment(Guid id, UpdateLoanInstalmentRequest request, CancellationToken ct) =>
        Ok(await loans.UpdateInstalmentAsync(id, request, ct));

    /// <summary>Only before anything was recovered.</summary>
    [HttpPost("{id:guid}/cancel")]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<ActionResult<EmployeeLoanDto>> Cancel(Guid id, CancelEmployeeLoanRequest request, CancellationToken ct) =>
        Ok(await loans.CancelAsync(id, request, ct));
}

/// <summary>
/// Pay runs (salary sheets): create → edit payslips → finalise → mark paid. Pro plan.
/// </summary>
[ApiController]
[Route("api/payroll")]
[Tags("Payroll")]
[RequiresFeature(PlanFeature.Payroll)]
public class PayRunsController(PayRunService runs) : ControllerBase
{
    [HttpGet("runs")]
    [HasPermission(Permissions.PayrollView)]
    public async Task<ActionResult<PagedResult<PayRunSummaryDto>>> List([FromQuery] PayRunQuery query, CancellationToken ct) =>
        Ok(await runs.ListAsync(query, ct));

    /// <summary>The salary sheet: totals plus every payslip.</summary>
    [HttpGet("runs/{id:guid}")]
    [HasPermission(Permissions.PayrollView)]
    public async Task<ActionResult<PayRunDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await runs.GetAsync(id, ct));

    /// <summary>
    /// Monthly: periodStart is any date in the month. Weekly: the first day of the 7-day week.
    /// Creates a draft with a payslip per eligible employee, loan instalments pre-filled.
    /// </summary>
    [HttpPost("runs")]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<ActionResult<PayRunDto>> Create(CreatePayRunRequest request, CancellationToken ct)
    {
        var run = await runs.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = run.Summary.Id }, run);
    }

    /// <summary>Drafts: adds new employees, drops ones no longer eligible, re-copies salaries. Entered figures are kept.</summary>
    [HttpPost("runs/{id:guid}/refresh")]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<ActionResult<PayRunDto>> Refresh(Guid id, CancellationToken ct) =>
        Ok(await runs.RefreshAsync(id, ct));

    /// <summary>Drafts only.</summary>
    [HttpDelete("runs/{id:guid}")]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await runs.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Locks the run and counts loan recoveries.</summary>
    [HttpPost("runs/{id:guid}/finalise")]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<ActionResult<PayRunDto>> Finalise(Guid id, CancellationToken ct) =>
        Ok(await runs.FinaliseAsync(id, ct));

    /// <summary>Back to draft while nothing is paid; loan recoveries are taken back.</summary>
    [HttpPost("runs/{id:guid}/reopen")]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<ActionResult<PayRunDto>> Reopen(Guid id, CancellationToken ct) =>
        Ok(await runs.ReopenAsync(id, ct));

    /// <summary>Marks every unpaid payslip in a finalised run as paid.</summary>
    [HttpPost("runs/{id:guid}/pay")]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<ActionResult<PayRunDto>> PayAll(Guid id, MarkPayslipPaidRequest request, CancellationToken ct) =>
        Ok(await runs.MarkAllPaidAsync(id, request, ct));

    /// <summary>Draft runs: absent days, overtime hours, bonus, other deductions and loan recoveries.</summary>
    [HttpPut("runs/{id:guid}/payslips/{payslipId:guid}")]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<ActionResult<PayslipDto>> UpdatePayslip(Guid id, Guid payslipId, UpdatePayslipRequest request, CancellationToken ct) =>
        Ok(await runs.UpdatePayslipAsync(id, payslipId, request, ct));

    [HttpPost("runs/{id:guid}/payslips/{payslipId:guid}/pay")]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<ActionResult<PayslipDto>> PayPayslip(Guid id, Guid payslipId, MarkPayslipPaidRequest request, CancellationToken ct) =>
        Ok(await runs.MarkPayslipPaidAsync(id, payslipId, request, ct));

    [HttpPost("runs/{id:guid}/payslips/{payslipId:guid}/unpay")]
    [HasPermission(Permissions.PayrollManage)]
    public async Task<ActionResult<PayslipDto>> UnpayPayslip(Guid id, Guid payslipId, CancellationToken ct) =>
        Ok(await runs.MarkPayslipUnpaidAsync(id, payslipId, ct));

    /// <summary>Payslips across runs, newest first. Filter by employee for salary history.</summary>
    [HttpGet("payslips")]
    [HasPermission(Permissions.PayrollView)]
    public async Task<ActionResult<PagedResult<PayslipDto>>> Payslips([FromQuery] PayslipQuery query, CancellationToken ct) =>
        Ok(await runs.ListPayslipsAsync(query, ct));

    [HttpGet("payslips/{id:guid}")]
    [HasPermission(Permissions.PayrollView)]
    public async Task<ActionResult<PayslipDto>> Payslip(Guid id, CancellationToken ct) =>
        Ok(await runs.GetPayslipAsync(id, ct));
}

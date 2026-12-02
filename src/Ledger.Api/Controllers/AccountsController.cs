using Ledger.Api.DTOs;
using Ledger.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AccountsController : ControllerBase
{
    private readonly ILedgerService _ledgerService;

    public AccountsController(ILedgerService ledgerService)
    {
        _ledgerService = ledgerService;
    }

    [HttpPost]
    [ProducesResponseType(typeof(AccountResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AccountResponse>> Create(
        [FromBody] CreateAccountRequest request,
        CancellationToken ct)
    {
        var created = await _ledgerService.CreateAccountAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(AccountResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AccountResponse>> GetById(Guid id, CancellationToken ct) =>
        Ok(await _ledgerService.GetAccountAsync(id, ct));

    [HttpGet("{id:guid}/balance")]
    [ProducesResponseType(typeof(BalanceResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<BalanceResponse>> GetBalance(Guid id, CancellationToken ct) =>
        Ok(await _ledgerService.GetBalanceAsync(id, ct));

    [HttpGet("{id:guid}/transactions")]
    [ProducesResponseType(typeof(IReadOnlyList<LedgerEntryResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LedgerEntryResponse>>> GetHistory(Guid id, CancellationToken ct) =>
        Ok(await _ledgerService.GetHistoryAsync(id, ct));

    [HttpGet("{id:guid}/statement")]
    [ProducesResponseType(typeof(PeriodStatementResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<PeriodStatementResponse>> GetStatement(
        Guid id,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        CancellationToken ct)
    {
        var from = fromUtc ?? DateTime.UtcNow.AddDays(-30);
        var to = toUtc ?? DateTime.UtcNow.AddMinutes(1);
        return Ok(await _ledgerService.GetStatementAsync(id, from, to, ct));
    }
}

using Ledger.Api.DTOs;
using Ledger.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Ledger.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TransactionsController : ControllerBase
{
    private readonly ILedgerService _ledgerService;

    public TransactionsController(ILedgerService ledgerService)
    {
        _ledgerService = ledgerService;
    }

    [HttpPost("deposit")]
    [ProducesResponseType(typeof(TransactionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(TransactionResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<TransactionResponse>> Deposit(
        [FromBody] DepositOrWithdrawRequest request,
        CancellationToken ct)
    {
        var result = await _ledgerService.DepositAsync(request, ct);
        return result.IsIdempotentReplay ? Ok(result) : StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPost("withdraw")]
    [ProducesResponseType(typeof(TransactionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(TransactionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TransactionResponse>> Withdraw(
        [FromBody] DepositOrWithdrawRequest request,
        CancellationToken ct)
    {
        var result = await _ledgerService.WithdrawAsync(request, ct);
        return result.IsIdempotentReplay ? Ok(result) : StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPost("transfer")]
    [ProducesResponseType(typeof(TransactionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(TransactionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TransactionResponse>> Transfer(
        [FromBody] TransferRequest request,
        CancellationToken ct)
    {
        var result = await _ledgerService.TransferAsync(request, ct);
        return result.IsIdempotentReplay ? Ok(result) : StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPost("{id:guid}/reverse")]
    [ProducesResponseType(typeof(TransactionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(TransactionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TransactionResponse>> Reverse(
        Guid id,
        [FromBody] ReverseTransactionRequest request,
        CancellationToken ct)
    {
        var result = await _ledgerService.ReverseAsync(id, request, ct);
        return result.IsIdempotentReplay ? Ok(result) : StatusCode(StatusCodes.Status201Created, result);
    }
}

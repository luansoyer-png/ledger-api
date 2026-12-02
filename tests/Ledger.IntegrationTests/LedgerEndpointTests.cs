using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ledger.Api.Domain.Enums;
using Ledger.Api.DTOs;

namespace Ledger.IntegrationTests;

public class LedgerEndpointTests : IClassFixture<LedgerWebApplicationFactory>
{
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public LedgerEndpointTests(LedgerWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    private async Task<AccountResponse> CreateAccountAsync(string owner, string number)
    {
        var resp = await _client.PostAsJsonAsync("/api/accounts", new CreateAccountRequest
        {
            OwnerName = owner,
            AccountNumber = number,
            Currency = "BRL"
        });
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<AccountResponse>(JsonOptions))!;
    }

    [Fact]
    public async Task Deposit_Withdraw_And_InsufficientBalance_EnforceLedgerRules()
    {
        var acc = await CreateAccountAsync("Alice", $"ACC-{Guid.NewGuid():N}"[..14]);

        var depResp = await _client.PostAsJsonAsync("/api/transactions/deposit", new DepositOrWithdrawRequest
        {
            AccountId = acc.Id,
            Amount = 500.00m,
            Description = "Initial funding",
            IdempotencyKey = $"dep-{Guid.NewGuid():N}"
        });
        Assert.Equal(HttpStatusCode.Created, depResp.StatusCode);

        var wdResp = await _client.PostAsJsonAsync("/api/transactions/withdraw", new DepositOrWithdrawRequest
        {
            AccountId = acc.Id,
            Amount = 150.00m,
            Description = "ATM withdrawal",
            IdempotencyKey = $"wd-{Guid.NewGuid():N}"
        });
        Assert.Equal(HttpStatusCode.Created, wdResp.StatusCode);

        var overdraw = await _client.PostAsJsonAsync("/api/transactions/withdraw", new DepositOrWithdrawRequest
        {
            AccountId = acc.Id,
            Amount = 400.00m,
            Description = "Overdraft attempt",
            IdempotencyKey = $"od-{Guid.NewGuid():N}"
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, overdraw.StatusCode);

        var balance = await _client.GetFromJsonAsync<BalanceResponse>($"/api/accounts/{acc.Id}/balance", JsonOptions);
        Assert.NotNull(balance);
        Assert.Equal(350.00m, balance!.Balance);
    }

    [Fact]
    public async Task Deposit_WithSameIdempotencyKey_DoesNotDoubleApply()
    {
        var acc = await CreateAccountAsync("Bruno", $"ACC-{Guid.NewGuid():N}"[..14]);
        var key = $"idem-{Guid.NewGuid():N}";

        var first = await _client.PostAsJsonAsync("/api/transactions/deposit", new DepositOrWithdrawRequest
        {
            AccountId = acc.Id,
            Amount = 200m,
            IdempotencyKey = key
        });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var firstTx = (await first.Content.ReadFromJsonAsync<TransactionResponse>(JsonOptions))!;
        Assert.False(firstTx.IsIdempotentReplay);

        var second = await _client.PostAsJsonAsync("/api/transactions/deposit", new DepositOrWithdrawRequest
        {
            AccountId = acc.Id,
            Amount = 200m,
            IdempotencyKey = key
        });
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var secondTx = (await second.Content.ReadFromJsonAsync<TransactionResponse>(JsonOptions))!;
        Assert.True(secondTx.IsIdempotentReplay);
        Assert.Equal(firstTx.Id, secondTx.Id);

        var balance = await _client.GetFromJsonAsync<BalanceResponse>($"/api/accounts/{acc.Id}/balance", JsonOptions);
        Assert.Equal(200m, balance!.Balance);
    }

    [Fact]
    public async Task Transfer_And_Reversal_AreAtomic_AndCannotBeReversedTwice()
    {
        var accA = await CreateAccountAsync("Origem", $"ACC-{Guid.NewGuid():N}"[..14]);
        var accB = await CreateAccountAsync("Destino", $"ACC-{Guid.NewGuid():N}"[..14]);

        await _client.PostAsJsonAsync("/api/transactions/deposit", new DepositOrWithdrawRequest
        {
            AccountId = accA.Id,
            Amount = 1000m,
            IdempotencyKey = $"seed-{Guid.NewGuid():N}"
        });

        var transferResp = await _client.PostAsJsonAsync("/api/transactions/transfer", new TransferRequest
        {
            SourceAccountId = accA.Id,
            DestinationAccountId = accB.Id,
            Amount = 300m,
            Description = "Pagamento serviço",
            IdempotencyKey = $"trf-{Guid.NewGuid():N}"
        });
        Assert.Equal(HttpStatusCode.Created, transferResp.StatusCode);
        var transferTx = (await transferResp.Content.ReadFromJsonAsync<TransactionResponse>(JsonOptions))!;

        var balA1 = await _client.GetFromJsonAsync<BalanceResponse>($"/api/accounts/{accA.Id}/balance", JsonOptions);
        var balB1 = await _client.GetFromJsonAsync<BalanceResponse>($"/api/accounts/{accB.Id}/balance", JsonOptions);
        Assert.Equal(700m, balA1!.Balance);
        Assert.Equal(300m, balB1!.Balance);

        // Reverse the transfer
        var revResp = await _client.PostAsJsonAsync($"/api/transactions/{transferTx.Id}/reverse", new ReverseTransactionRequest
        {
            Reason = "Duplicate charge",
            IdempotencyKey = $"rev-{Guid.NewGuid():N}"
        });
        Assert.Equal(HttpStatusCode.Created, revResp.StatusCode);

        var balA2 = await _client.GetFromJsonAsync<BalanceResponse>($"/api/accounts/{accA.Id}/balance", JsonOptions);
        var balB2 = await _client.GetFromJsonAsync<BalanceResponse>($"/api/accounts/{accB.Id}/balance", JsonOptions);
        Assert.Equal(1000m, balA2!.Balance);
        Assert.Equal(0m, balB2!.Balance);

        // Attempt a second reversal with a new key -> 409 Conflict
        var secondRev = await _client.PostAsJsonAsync($"/api/transactions/{transferTx.Id}/reverse", new ReverseTransactionRequest
        {
            Reason = "Second reversal attempt",
            IdempotencyKey = $"rev2-{Guid.NewGuid():N}"
        });
        Assert.Equal(HttpStatusCode.Conflict, secondRev.StatusCode);
    }

    [Fact]
    public async Task PeriodStatement_ReturnsAccurateCreditsDebitsAndNetChange()
    {
        var acc = await CreateAccountAsync("Carla", $"ACC-{Guid.NewGuid():N}"[..14]);
        var fromUtc = DateTime.UtcNow.AddMinutes(-5);

        await _client.PostAsJsonAsync("/api/transactions/deposit", new DepositOrWithdrawRequest
        {
            AccountId = acc.Id,
            Amount = 400m,
            Description = "Deposit 1",
            IdempotencyKey = $"st-d1-{Guid.NewGuid():N}"
        });

        await _client.PostAsJsonAsync("/api/transactions/withdraw", new DepositOrWithdrawRequest
        {
            AccountId = acc.Id,
            Amount = 120m,
            Description = "Withdraw 1",
            IdempotencyKey = $"st-w1-{Guid.NewGuid():N}"
        });

        var toUtc = DateTime.UtcNow.AddMinutes(5);
        var statement = await _client.GetFromJsonAsync<PeriodStatementResponse>(
            $"/api/accounts/{acc.Id}/statement?fromUtc={Uri.EscapeDataString(fromUtc.ToString("O"))}&toUtc={Uri.EscapeDataString(toUtc.ToString("O"))}",
            JsonOptions);

        Assert.NotNull(statement);
        Assert.Equal(400m, statement!.TotalCredits);
        Assert.Equal(120m, statement.TotalDebits);
        Assert.Equal(280m, statement.NetChange);
        Assert.Equal(280m, statement.CurrentBalance);
        Assert.Equal(2, statement.EntryCount);
    }

    [Fact]
    public async Task CreateAccount_ReturnsConflict_WhenAccountNumberExists()
    {
        var number = $"DUP-{Guid.NewGuid():N}"[..12];
        await CreateAccountAsync("Owner 1", number);

        var second = await _client.PostAsJsonAsync("/api/accounts", new CreateAccountRequest
        {
            OwnerName = "Owner 2",
            AccountNumber = number,
            Currency = "BRL"
        });
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }
}

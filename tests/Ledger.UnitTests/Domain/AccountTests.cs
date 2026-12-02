using Ledger.Api.Domain.Entities;

namespace Ledger.UnitTests.Domain;

public class AccountTests
{
    [Fact]
    public void Credit_IncreasesBalanceAndIncrementsVersion()
    {
        var account = new Account { OwnerName = "Luan", AccountNumber = "ACC-001", Balance = 100m, Version = 1 };

        account.Credit(50.25m);

        Assert.Equal(150.25m, account.Balance);
        Assert.Equal(2, account.Version);
    }

    [Fact]
    public void Debit_DecreasesBalanceAndIncrementsVersion()
    {
        var account = new Account { OwnerName = "Luan", AccountNumber = "ACC-001", Balance = 100m, Version = 1 };

        account.Debit(40m);

        Assert.Equal(60m, account.Balance);
        Assert.Equal(2, account.Version);
    }

    [Fact]
    public void Debit_ThrowsInvalidOperationException_WhenBalanceIsInsufficient()
    {
        var account = new Account { OwnerName = "Luan", AccountNumber = "ACC-001", Balance = 25m };

        Assert.Throws<InvalidOperationException>(() => account.Debit(30m));
        Assert.Equal(25m, account.Balance);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void CreditAndDebit_ThrowArgumentOutOfRangeException_WhenAmountIsNonPositive(decimal invalidAmount)
    {
        var account = new Account { OwnerName = "Luan", AccountNumber = "ACC-001", Balance = 100m };

        Assert.Throws<ArgumentOutOfRangeException>(() => account.Credit(invalidAmount));
        Assert.Throws<ArgumentOutOfRangeException>(() => account.Debit(invalidAmount));
    }
}

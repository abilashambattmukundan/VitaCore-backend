using VitaCore.Domain.Accounting;
using Xunit;

namespace VitaCore.Tests;

public sealed class AccountingTests
{
    [Fact]
    public void Organization_base_currency_requires_explicit_three_letter_code_and_actor()
    {
        Assert.Throws<ArgumentException>(() => new AccountingBaseCurrency(Guid.NewGuid(), "IN", Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => new AccountingBaseCurrency(Guid.Empty, "INR", Guid.NewGuid()));
        var setting = new AccountingBaseCurrency(Guid.NewGuid(), "INR", Guid.NewGuid());
        Assert.Equal("INR", setting.BaseCurrencyCode);
        Assert.Equal(1, setting.Version);
    }

    [Fact]
    public void Ledger_account_enforces_normal_balance_by_account_type()
    {
        Assert.Throws<ArgumentException>(() => new LedgerAccount(Guid.NewGuid(), Guid.NewGuid(),
            "1000", "Cash", "ASSET", "CREDIT", Guid.NewGuid()));
        var cash = new LedgerAccount(Guid.NewGuid(), Guid.NewGuid(),
            "1000", "Cash", "ASSET", "DEBIT", Guid.NewGuid());
        Assert.Equal("ASSET", cash.AccountTypeCode);
        Assert.Equal("DEBIT", cash.NormalBalanceCode);
    }

    [Fact]
    public void Fiscal_period_requires_valid_dates_and_closes_once_with_reason()
    {
        var org = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var actor = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => new FiscalPeriod(org, branch,
            "FY27", new DateOnly(2027, 4, 1), new DateOnly(2027, 3, 31), actor));
        var period = new FiscalPeriod(org, branch, "FY27",
            new DateOnly(2027, 4, 1), new DateOnly(2028, 3, 31), actor);
        Assert.Throws<ArgumentException>(() => period.Close(actor, " "));
        period.Close(actor, "All journals reconciled.");
        Assert.Equal(AccountingStatuses.Closed, period.StatusCode);
        Assert.Throws<InvalidOperationException>(() => period.Close(actor, "Close again."));
    }

    [Fact]
    public void Journal_lines_require_exactly_one_positive_side_and_two_decimal_precision()
    {
        var org = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var journal = Guid.NewGuid();
        var account = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => new JournalLine(org, branch, journal, account, 1, 0, 0, null));
        Assert.Throws<ArgumentException>(() => new JournalLine(org, branch, journal, account, 1, 10, 5, null));
        Assert.Throws<ArgumentException>(() => new JournalLine(org, branch, journal, account, 1, 10.123m, 0, null));
        var line = new JournalLine(org, branch, journal, account, 1, 10.25m, 0, "Cash received");
        Assert.Equal(10.25m, line.DebitAmount);
    }

    [Fact]
    public void Journal_must_be_balanced_before_posting_and_posting_is_single_use()
    {
        var journal = new JournalEntry(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "JRN-001", new DateOnly(2026, 12, 15), "Opening balance",
            Guid.NewGuid(), "journal-idempotency-001");
        Assert.Throws<ArgumentException>(() => journal.Post(100, 90, Guid.NewGuid()));
        journal.Post(100, 100, Guid.NewGuid());
        Assert.Equal(AccountingStatuses.Posted, journal.StatusCode);
        Assert.Equal(100m, journal.DebitTotal);
        Assert.Equal(100m, journal.CreditTotal);
        Assert.Throws<InvalidOperationException>(() => journal.Post(100, 100, Guid.NewGuid()));
    }

    [Fact]
    public void Posted_journal_can_link_only_one_reversal()
    {
        var journal = new JournalEntry(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "JRN-002", new DateOnly(2026, 12, 15), "Accrual",
            Guid.NewGuid(), "journal-idempotency-002");
        journal.Post(250, 250, Guid.NewGuid());
        journal.LinkReversal(Guid.NewGuid());
        Assert.Throws<InvalidOperationException>(() => journal.LinkReversal(Guid.NewGuid()));
    }
}

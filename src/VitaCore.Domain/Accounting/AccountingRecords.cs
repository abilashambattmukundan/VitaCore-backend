using VitaCore.Domain.Common;

namespace VitaCore.Domain.Accounting;

public static class AccountingStatuses
{
    public const string Open = "OPEN";
    public const string Closed = "CLOSED";
    public const string Draft = "DRAFT";
    public const string Posted = "POSTED";
    public const string Asset = "ASSET";
    public const string Liability = "LIABILITY";
    public const string Equity = "EQUITY";
    public const string Income = "INCOME";
    public const string Expense = "EXPENSE";
    public const string Debit = "DEBIT";
    public const string Credit = "CREDIT";
}


/// <summary>Immutable organization base-currency setting. FX conversion is not inferred.</summary>
public sealed class AccountingBaseCurrency : Entity
{
    private AccountingBaseCurrency() { }
    public AccountingBaseCurrency(Guid organizationId, string baseCurrencyCode, Guid configuredByIdentityId)
    {
        if (organizationId == Guid.Empty || configuredByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization and configuring identity are required.");
        if (string.IsNullOrWhiteSpace(baseCurrencyCode) || baseCurrencyCode.Trim().Length != 3 ||
            baseCurrencyCode.Trim().Any(c => c is < 'A' or > 'Z'))
            throw new ArgumentException("Base currency must be a three-letter uppercase ISO code.", nameof(baseCurrencyCode));
        OrganizationId = organizationId;
        BaseCurrencyCode = baseCurrencyCode.Trim();
        ConfiguredByIdentityId = configuredByIdentityId;
        ConfiguredAtUtc = DateTimeOffset.UtcNow;
        Version = 1;
    }
    public Guid OrganizationId { get; private set; }
    public string BaseCurrencyCode { get; private set; } = string.Empty;
    public Guid ConfiguredByIdentityId { get; private set; }
    public DateTimeOffset ConfiguredAtUtc { get; private set; }
    public int Version { get; private set; }
}

public sealed class LedgerAccount : Entity
{
    private LedgerAccount() { }

    public LedgerAccount(Guid organizationId, Guid branchId, string code, string name,
        string accountTypeCode, string normalBalanceCode, Guid createdByIdentityId)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || createdByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch and actor are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        Code = Required(code, 32, nameof(code)).ToUpperInvariant();
        Name = Required(name, 160, nameof(name));
        AccountTypeCode = Required(accountTypeCode, 24, nameof(accountTypeCode)).ToUpperInvariant();
        if (AccountTypeCode is not (AccountingStatuses.Asset or AccountingStatuses.Liability or AccountingStatuses.Equity or AccountingStatuses.Income or AccountingStatuses.Expense))
            throw new ArgumentException("Unsupported account type.", nameof(accountTypeCode));
        NormalBalanceCode = Required(normalBalanceCode, 8, nameof(normalBalanceCode)).ToUpperInvariant();
        if (NormalBalanceCode is not (AccountingStatuses.Debit or AccountingStatuses.Credit))
            throw new ArgumentException("Normal balance must be DEBIT or CREDIT.", nameof(normalBalanceCode));
        var expectedNormalBalance = AccountTypeCode is AccountingStatuses.Asset or AccountingStatuses.Expense
            ? AccountingStatuses.Debit : AccountingStatuses.Credit;
        if (NormalBalanceCode != expectedNormalBalance)
            throw new ArgumentException($"Account type {AccountTypeCode} requires {expectedNormalBalance} normal balance.", nameof(normalBalanceCode));
        CreatedByIdentityId = createdByIdentityId;
        IsActive = true;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string AccountTypeCode { get; private set; } = string.Empty;
    public string NormalBalanceCode { get; private set; } = string.Empty;
    public Guid CreatedByIdentityId { get; private set; }
    public bool IsActive { get; private set; }

    public void Deactivate()
    {
        IsActive = false;
        MarkUpdated();
    }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
}

public sealed class FiscalPeriod : Entity
{
    private FiscalPeriod() { }

    public FiscalPeriod(Guid organizationId, Guid branchId, string periodCode,
        DateOnly startsOn, DateOnly endsOn, Guid createdByIdentityId)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || createdByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch and actor are required.");
        if (endsOn < startsOn) throw new ArgumentException("Fiscal period end must not precede start.");
        OrganizationId = organizationId;
        BranchId = branchId;
        PeriodCode = Required(periodCode, 32, nameof(periodCode)).ToUpperInvariant();
        StartsOn = startsOn;
        EndsOn = endsOn;
        CreatedByIdentityId = createdByIdentityId;
        StatusCode = AccountingStatuses.Open;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public string PeriodCode { get; private set; } = string.Empty;
    public DateOnly StartsOn { get; private set; }
    public DateOnly EndsOn { get; private set; }
    public string StatusCode { get; private set; } = AccountingStatuses.Open;
    public Guid CreatedByIdentityId { get; private set; }
    public Guid? ClosedByIdentityId { get; private set; }
    public DateTimeOffset? ClosedAtUtc { get; private set; }
    public string? CloseReason { get; private set; }

    public void Close(Guid actorId, string reason, DateTimeOffset? now = null)
    {
        if (StatusCode != AccountingStatuses.Open) throw new InvalidOperationException("Only open periods can be closed.");
        if (actorId == Guid.Empty) throw new ArgumentException("Closing actor is required.", nameof(actorId));
        CloseReason = Required(reason, 1000, nameof(reason));
        ClosedByIdentityId = actorId;
        ClosedAtUtc = now ?? DateTimeOffset.UtcNow;
        StatusCode = AccountingStatuses.Closed;
        MarkUpdated(ClosedAtUtc);
    }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
}

public sealed class JournalEntry : Entity
{
    private JournalEntry() { }

    public JournalEntry(Guid organizationId, Guid branchId, Guid fiscalPeriodId,
        string journalNumber, DateOnly journalDate, string description,
        Guid createdByIdentityId, string idempotencyKey, Guid? reversalOfJournalId = null)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || fiscalPeriodId == Guid.Empty || createdByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, fiscal period and actor are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        FiscalPeriodId = fiscalPeriodId;
        JournalNumber = Required(journalNumber, 48, nameof(journalNumber)).ToUpperInvariant();
        JournalDate = journalDate;
        Description = Required(description, 1000, nameof(description));
        CreatedByIdentityId = createdByIdentityId;
        IdempotencyKey = Required(idempotencyKey, 120, nameof(idempotencyKey));
        ReversalOfJournalId = reversalOfJournalId;
        StatusCode = AccountingStatuses.Draft;
        Version = 1;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid FiscalPeriodId { get; private set; }
    public string JournalNumber { get; private set; } = string.Empty;
    public DateOnly JournalDate { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public Guid CreatedByIdentityId { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public string StatusCode { get; private set; } = AccountingStatuses.Draft;
    public decimal DebitTotal { get; private set; }
    public decimal CreditTotal { get; private set; }
    public Guid? PostedByIdentityId { get; private set; }
    public DateTimeOffset? PostedAtUtc { get; private set; }
    public Guid? ReversalOfJournalId { get; private set; }
    public Guid? ReversedByJournalId { get; private set; }
    public int Version { get; private set; }

    public void Post(decimal debitTotal, decimal creditTotal, Guid actorId, DateTimeOffset? now = null)
    {
        if (StatusCode != AccountingStatuses.Draft) throw new InvalidOperationException("Only draft journals can be posted.");
        if (debitTotal <= 0 || creditTotal <= 0 || debitTotal != creditTotal)
            throw new ArgumentException("Journal must contain positive, equal debit and credit totals.");
        if (actorId == Guid.Empty) throw new ArgumentException("Posting actor is required.", nameof(actorId));
        DebitTotal = decimal.Round(debitTotal, 2, MidpointRounding.ToEven);
        CreditTotal = decimal.Round(creditTotal, 2, MidpointRounding.ToEven);
        PostedByIdentityId = actorId;
        PostedAtUtc = now ?? DateTimeOffset.UtcNow;
        StatusCode = AccountingStatuses.Posted;
        Version++;
        MarkUpdated(PostedAtUtc);
    }

    public void LinkReversal(Guid reversalJournalId)
    {
        if (StatusCode != AccountingStatuses.Posted) throw new InvalidOperationException("Only posted journals can be reversed.");
        if (ReversedByJournalId.HasValue) throw new InvalidOperationException("Journal already has a reversal.");
        if (reversalJournalId == Guid.Empty || reversalJournalId == Id) throw new ArgumentException("A distinct reversal journal is required.");
        ReversedByJournalId = reversalJournalId;
        Version++;
        MarkUpdated();
    }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
}

public sealed class JournalLine : Entity
{
    private JournalLine() { }

    public JournalLine(Guid organizationId, Guid branchId, Guid journalEntryId,
        Guid ledgerAccountId, int lineNumber, decimal debitAmount, decimal creditAmount, string? memo)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || journalEntryId == Guid.Empty || ledgerAccountId == Guid.Empty)
            throw new ArgumentException("Organization, branch, journal and account are required.");
        if (lineNumber < 1) throw new ArgumentOutOfRangeException(nameof(lineNumber));
        if (debitAmount < 0 || creditAmount < 0 || (debitAmount == 0 && creditAmount == 0) ||
            (debitAmount > 0 && creditAmount > 0))
            throw new ArgumentException("Each journal line must have exactly one positive debit or credit amount.");
        if (decimal.Round(debitAmount, 2) != debitAmount || decimal.Round(creditAmount, 2) != creditAmount)
            throw new ArgumentException("Journal amounts support at most two decimal places.");
        OrganizationId = organizationId;
        BranchId = branchId;
        JournalEntryId = journalEntryId;
        LedgerAccountId = ledgerAccountId;
        LineNumber = lineNumber;
        DebitAmount = debitAmount;
        CreditAmount = creditAmount;
        Memo = string.IsNullOrWhiteSpace(memo) ? null : memo.Trim();
        if (Memo?.Length > 500) throw new ArgumentException("Line memo must not exceed 500 characters.", nameof(memo));
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid JournalEntryId { get; private set; }
    public Guid LedgerAccountId { get; private set; }
    public int LineNumber { get; private set; }
    public decimal DebitAmount { get; private set; }
    public decimal CreditAmount { get; private set; }
    public string? Memo { get; private set; }
}

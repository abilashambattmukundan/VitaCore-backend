using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Accounting;
using VitaCore.Domain.Auditing;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Api.Endpoints;

public sealed record CreateLedgerAccountRequest(string Code, string Name, string AccountTypeCode, string NormalBalanceCode);
public sealed record SetAccountingBaseCurrencyRequest(string BaseCurrencyCode);
public sealed record CreateFiscalPeriodRequest(string PeriodCode, DateOnly StartsOn, DateOnly EndsOn);
public sealed record CloseFiscalPeriodRequest(string Reason);
public sealed record CreateJournalLineRequest(Guid LedgerAccountId, decimal DebitAmount, decimal CreditAmount, string? Memo);
public sealed record CreateJournalRequest(Guid FiscalPeriodId, string JournalNumber, DateOnly JournalDate,
    string Description, IReadOnlyList<CreateJournalLineRequest> Lines);
public sealed record ReverseJournalRequest(Guid FiscalPeriodId, string JournalNumber, DateOnly JournalDate, string Reason);

public static class AccountingEndpoints
{
    public static IEndpointRouteBuilder MapAccountingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}/accounting")
            .WithTags("Accounting").RequireAuthorization();
        group.MapGet("/accounts", ListAccountsAsync).RequireAuthorization(AuthorizationPolicies.AccountRead);
        group.MapGet("/settings/base-currency", GetBaseCurrencyAsync).RequireAuthorization(AuthorizationPolicies.AccountRead);
        group.MapPost("/settings/base-currency", SetBaseCurrencyAsync).RequireAuthorization(AuthorizationPolicies.AccountManage);
        group.MapPost("/accounts", CreateAccountAsync).RequireAuthorization(AuthorizationPolicies.AccountManage);
        group.MapGet("/periods", ListPeriodsAsync).RequireAuthorization(AuthorizationPolicies.PeriodRead);
        group.MapPost("/periods", CreatePeriodAsync).RequireAuthorization(AuthorizationPolicies.PeriodManage);
        group.MapPost("/periods/{periodId:guid}/close", ClosePeriodAsync).RequireAuthorization(AuthorizationPolicies.PeriodManage);
        group.MapGet("/journals", ListJournalsAsync).RequireAuthorization(AuthorizationPolicies.JournalRead);
        group.MapPost("/journals", CreateJournalAsync).RequireAuthorization(AuthorizationPolicies.JournalCreate);
        group.MapGet("/journals/{journalId:guid}", GetJournalAsync).RequireAuthorization(AuthorizationPolicies.JournalRead);
        group.MapPost("/journals/{journalId:guid}/post", PostJournalAsync).RequireAuthorization(AuthorizationPolicies.JournalPost);
        group.MapPost("/journals/{journalId:guid}/reverse", ReverseJournalAsync).RequireAuthorization(AuthorizationPolicies.JournalReverse);
        group.MapGet("/reports/trial-balance", TrialBalanceAsync).RequireAuthorization(AuthorizationPolicies.TrialBalanceRead);
        return endpoints;
    }

    private static bool TryBranch(HttpContext http, out Guid branchId) =>
        Guid.TryParse(http.Request.Headers["X-Branch-Id"].FirstOrDefault(), out branchId);

    private static async Task<Guid?> CurrentIdentityAsync(HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        var tenant = http.User.FindFirstValue("tid");
        var subject = http.User.FindFirstValue("oid");
        if (string.IsNullOrWhiteSpace(tenant) || string.IsNullOrWhiteSpace(subject)) return null;
        return await db.ExternalIdentities.Where(x => x.IssuerTenantId == tenant &&
            x.SubjectObjectId == subject && x.IsActive).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
    }

    private static async Task<bool> HasBranchMembershipAsync(VitaCoreDbContext db,
        Guid organizationId, Guid branchId, Guid identityId, CancellationToken ct) =>
        await db.ExternalIdentities.AnyAsync(x => x.Id == identityId && x.IsActive, ct) &&
        await db.OrganizationMemberships.AnyAsync(x => x.OrganizationId == organizationId &&
            x.ExternalIdentityId == identityId && x.IsActive &&
            db.BranchMemberships.Any(b => b.OrganizationMembershipId == x.Id &&
                b.BranchId == branchId && b.IsActive), ct);

    private static async Task<Guid?> ResolveActorAsync(HttpContext http, VitaCoreDbContext db,
        Guid organizationId, Guid branchId, CancellationToken ct)
    {
        if (!TryBranch(http, out var selected) || selected != branchId) return null;
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (!actor.HasValue || !await HasBranchMembershipAsync(db, organizationId, branchId, actor.Value, ct)) return null;
        return actor;
    }

    private static async Task AddAuditAsync(HttpContext http, VitaCoreDbContext db,
        Guid organizationId, Guid actorId, string action, string resourceType, Guid resourceId)
    {
        db.AuditEvents.Add(new AuditEvent(actorId, organizationId, action, resourceType,
            resourceId.ToString(), "SUCCESS", http.TraceIdentifier));
        await Task.CompletedTask;
    }

    private static object Map(LedgerAccount x) => new
    {
        x.Id, x.Code, x.Name, x.AccountTypeCode, x.NormalBalanceCode, x.IsActive
    };
    private static object Map(FiscalPeriod x) => new
    {
        x.Id, x.PeriodCode, x.StartsOn, x.EndsOn, x.StatusCode,
        x.ClosedByIdentityId, x.ClosedAtUtc, x.CloseReason
    };

    private static async Task<object> MapJournalAsync(JournalEntry entry, VitaCoreDbContext db, CancellationToken ct)
    {
        var lines = await (from line in db.JournalLines.AsNoTracking()
            join account in db.LedgerAccounts.AsNoTracking() on line.LedgerAccountId equals account.Id
            where line.JournalEntryId == entry.Id && line.OrganizationId == entry.OrganizationId &&
                line.BranchId == entry.BranchId
            orderby line.LineNumber
            select new { line.Id, line.LineNumber, line.LedgerAccountId, account.Code, account.Name,
                line.DebitAmount, line.CreditAmount, line.Memo }).ToListAsync(ct);
        return new
        {
            entry.Id, entry.FiscalPeriodId, entry.JournalNumber, entry.JournalDate, entry.Description,
            entry.StatusCode, entry.DebitTotal, entry.CreditTotal, entry.CreatedByIdentityId,
            entry.PostedByIdentityId, entry.PostedAtUtc, entry.ReversalOfJournalId,
            entry.ReversedByJournalId, entry.Version, lines
        };
    }

    private static async Task<IResult> TrialBalanceAsync(Guid organizationId, Guid fiscalPeriodId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var period = await db.FiscalPeriods.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == fiscalPeriodId && x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (period is null) return Results.NotFound();
        var accounts = await db.LedgerAccounts.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive)
            .OrderBy(x => x.Code).ToListAsync(ct);
        var totals = await (from line in db.JournalLines.AsNoTracking()
            join journal in db.JournalEntries.AsNoTracking() on line.JournalEntryId equals journal.Id
            where line.OrganizationId == organizationId && line.BranchId == branch &&
                journal.OrganizationId == organizationId && journal.BranchId == branch &&
                journal.FiscalPeriodId == fiscalPeriodId && journal.StatusCode == AccountingStatuses.Posted
            group line by line.LedgerAccountId into lines
            select new
            {
                AccountId = lines.Key,
                Debit = lines.Sum(x => x.DebitAmount),
                Credit = lines.Sum(x => x.CreditAmount)
            }).ToDictionaryAsync(x => x.AccountId, ct);
        var rows = accounts.Select(account =>
        {
            var debit = totals.TryGetValue(account.Id, out var amount) ? amount.Debit : 0m;
            var credit = amount?.Credit ?? 0m;
            var balance = account.NormalBalanceCode == AccountingStatuses.Debit
                ? debit - credit : credit - debit;
            return new
            {
                account.Id, account.Code, account.Name, account.AccountTypeCode,
                account.NormalBalanceCode, DebitTotal = debit,
                CreditTotal = credit, Balance = balance
            };
        }).ToList();
        var debitTotal = rows.Sum(x => x.DebitTotal);
        var creditTotal = rows.Sum(x => x.CreditTotal);
        await AddAuditAsync(http, db, organizationId, actor.Value,
            "TRIAL_BALANCE_ACCESSED", "FiscalPeriod", fiscalPeriodId);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new
        {
            period.Id, period.PeriodCode, period.StartsOn, period.EndsOn, period.StatusCode,
            DebitTotal = debitTotal, CreditTotal = creditTotal,
            IsBalanced = debitTotal == creditTotal, Accounts = rows
        });
    }


    private static async Task<IResult> GetBaseCurrencyAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var setting = await db.AccountingBaseCurrencies.AsNoTracking().SingleOrDefaultAsync(x =>
            x.OrganizationId == organizationId, ct);
        return setting is null ? Results.NotFound(new { code = "ACCOUNTING_BASE_CURRENCY_NOT_CONFIGURED" }) :
            Results.Ok(new { setting.BaseCurrencyCode, setting.ConfiguredByIdentityId, setting.ConfiguredAtUtc, setting.Version });
    }

    private static async Task<IResult> SetBaseCurrencyAsync(Guid organizationId,
        SetAccountingBaseCurrencyRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var code = request.BaseCurrencyCode?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || code.Length != 3 || code.Any(c => c is < 'A' or > 'Z'))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["baseCurrencyCode"] = ["Enter a three-letter ISO currency code."] });
        var existing = await db.AccountingBaseCurrencies.AsNoTracking().SingleOrDefaultAsync(x =>
            x.OrganizationId == organizationId, ct);
        if (existing is not null)
            return existing.BaseCurrencyCode == code
                ? Results.Ok(new { existing.BaseCurrencyCode, existing.ConfiguredByIdentityId, existing.ConfiguredAtUtc, existing.Version })
                : Results.Conflict(new { code = "ACCOUNTING_BASE_CURRENCY_IMMUTABLE", message = "The organization base currency is immutable after configuration. A governed migration process is required to change it." });
        var setting = new AccountingBaseCurrency(organizationId, code, actor.Value);
        db.AccountingBaseCurrencies.Add(setting);
        await AddAuditAsync(http, db, organizationId, actor.Value, "ACCOUNTING_BASE_CURRENCY_CONFIGURED", "AccountingBaseCurrency", setting.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "ACCOUNTING_BASE_CURRENCY_ALREADY_CONFIGURED" }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/accounting/settings/base-currency",
            new { setting.BaseCurrencyCode, setting.ConfiguredByIdentityId, setting.ConfiguredAtUtc, setting.Version });
    }

    private static async Task<IResult> ListAccountsAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var rows = await db.LedgerAccounts.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch)
            .OrderBy(x => x.Code).Take(500).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "LEDGER_ACCOUNTS_ACCESSED", "LedgerAccountList", Guid.Empty);
        await db.SaveChangesAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> CreateAccountAsync(Guid organizationId, CreateLedgerAccountRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        LedgerAccount account;
        try { account = new LedgerAccount(organizationId, branch, request.Code, request.Name,
            request.AccountTypeCode, request.NormalBalanceCode, actor.Value); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["account"] = [ex.Message] }); }
        db.LedgerAccounts.Add(account);
        await AddAuditAsync(http, db, organizationId, actor.Value, "LEDGER_ACCOUNT_CREATED", "LedgerAccount", account.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "ACCOUNT_CODE_CONFLICT", message = "Account code already exists in this branch." }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/accounting/accounts/{account.Id}", Map(account));
    }

    private static async Task<IResult> ListPeriodsAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var rows = await db.FiscalPeriods.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch)
            .OrderBy(x => x.StartsOn).Take(200).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "FISCAL_PERIODS_ACCESSED", "FiscalPeriodList", Guid.Empty);
        await db.SaveChangesAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> CreatePeriodAsync(Guid organizationId, CreateFiscalPeriodRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        if (request.EndsOn < request.StartsOn)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["dates"] = ["Period end must not precede period start."] });
        var overlaps = await db.FiscalPeriods.AnyAsync(x => x.OrganizationId == organizationId &&
            x.BranchId == branch && x.StartsOn <= request.EndsOn && x.EndsOn >= request.StartsOn, ct);
        if (overlaps) return Results.Conflict(new { code = "FISCAL_PERIOD_OVERLAP", message = "Fiscal periods in a branch cannot overlap." });
        FiscalPeriod period;
        try { period = new FiscalPeriod(organizationId, branch, request.PeriodCode,
            request.StartsOn, request.EndsOn, actor.Value); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["period"] = [ex.Message] }); }
        db.FiscalPeriods.Add(period);
        await AddAuditAsync(http, db, organizationId, actor.Value, "FISCAL_PERIOD_CREATED", "FiscalPeriod", period.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "FISCAL_PERIOD_CONFLICT" }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/accounting/periods/{period.Id}", Map(period));
    }

    private static async Task<IResult> ClosePeriodAsync(Guid organizationId, Guid periodId,
        CloseFiscalPeriodRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var period = await db.FiscalPeriods.SingleOrDefaultAsync(x => x.Id == periodId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (period is null) return Results.NotFound();
        if (await db.JournalEntries.AnyAsync(x => x.FiscalPeriodId == periodId &&
            x.StatusCode == AccountingStatuses.Draft, ct))
            return Results.Conflict(new { code = "FISCAL_PERIOD_HAS_DRAFT_JOURNALS",
                message = "All draft journals must be posted or abandoned before closing the period." });
        try { period.Close(actor.Value, request.Reason); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "PERIOD_NOT_OPEN", message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = [ex.Message] }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "FISCAL_PERIOD_CLOSED", "FiscalPeriod", period.Id);
        await db.SaveChangesAsync(ct);
        return Results.Ok(Map(period));
    }

    private static async Task<IResult> ListJournalsAsync(Guid organizationId, Guid? fiscalPeriodId,
        string? status, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var query = db.JournalEntries.AsNoTracking().Where(x => x.OrganizationId == organizationId && x.BranchId == branch);
        if (fiscalPeriodId.HasValue) query = query.Where(x => x.FiscalPeriodId == fiscalPeriodId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.StatusCode == status.ToUpperInvariant());
        var rows = await query.OrderByDescending(x => x.JournalDate).ThenBy(x => x.JournalNumber).Take(500).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "JOURNALS_ACCESSED", "JournalList", Guid.Empty);
        await db.SaveChangesAsync(ct);
        return Results.Ok(rows.Select(x => new
        {
            x.Id, x.FiscalPeriodId, x.JournalNumber, x.JournalDate, x.Description,
            x.StatusCode, x.DebitTotal, x.CreditTotal, x.PostedAtUtc,
            x.ReversalOfJournalId, x.ReversedByJournalId
        }));
    }

    private static async Task<IResult> GetJournalAsync(Guid organizationId, Guid journalId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var entry = await db.JournalEntries.AsNoTracking().SingleOrDefaultAsync(x => x.Id == journalId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (entry is null) return Results.NotFound();
        await AddAuditAsync(http, db, organizationId, actor.Value, "JOURNAL_ACCESSED", "JournalEntry", entry.Id);
        await db.SaveChangesAsync(ct);
        return Results.Ok(await MapJournalAsync(entry, db, ct));
    }

    private static async Task<IResult> CreateJournalAsync(Guid organizationId, CreateJournalRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 120)
            return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED" });
        if (request.Lines is null || request.Lines.Count < 2 || request.Lines.Count > 200)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["A journal requires between 2 and 200 lines."] });
        var existing = await db.JournalEntries.AsNoTracking().SingleOrDefaultAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch &&
            x.CreatedByIdentityId == actor.Value && x.IdempotencyKey == key, ct);
        if (existing is not null)
        {
            var priorLines = await db.JournalLines.AsNoTracking().Where(x => x.JournalEntryId == existing.Id)
                .OrderBy(x => x.LineNumber).ToListAsync(ct);
            var same = existing.FiscalPeriodId == request.FiscalPeriodId &&
                existing.JournalNumber == request.JournalNumber.Trim().ToUpperInvariant() &&
                existing.JournalDate == request.JournalDate && existing.Description == request.Description.Trim() &&
                priorLines.Count == request.Lines.Count && priorLines.Zip(request.Lines).All(pair =>
                    pair.First.LedgerAccountId == pair.Second.LedgerAccountId &&
                    pair.First.DebitAmount == pair.Second.DebitAmount &&
                    pair.First.CreditAmount == pair.Second.CreditAmount &&
                    pair.First.Memo == (string.IsNullOrWhiteSpace(pair.Second.Memo) ? null : pair.Second.Memo.Trim()));
            return same ? Results.Ok(await MapJournalAsync(existing, db, ct)) :
                Results.Conflict(new { code = "IDEMPOTENCY_KEY_REUSED" });
        }
        var period = await db.FiscalPeriods.SingleOrDefaultAsync(x => x.Id == request.FiscalPeriodId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.StatusCode == AccountingStatuses.Open, ct);
        if (period is null || request.JournalDate < period.StartsOn || request.JournalDate > period.EndsOn)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["fiscalPeriodId"] = ["An open branch fiscal period containing the journal date is required."] });
        var accountIds = request.Lines.Select(x => x.LedgerAccountId).Distinct().ToArray();
        if (accountIds.Length != request.Lines.Count)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["A ledger account may appear only once per journal."] });
        var accounts = await db.LedgerAccounts.Where(x => accountIds.Contains(x.Id) &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive).Select(x => x.Id).ToListAsync(ct);
        if (accounts.Count != accountIds.Length)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["Every line must reference an active account in the selected branch."] });
        JournalEntry entry;
        try { entry = new JournalEntry(organizationId, branch, period.Id, request.JournalNumber,
            request.JournalDate, request.Description, actor.Value, key); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["journal"] = [ex.Message] }); }
        db.JournalEntries.Add(entry);
        try
        {
            for (var i = 0; i < request.Lines.Count; i++)
            {
                var line = request.Lines[i];
                db.JournalLines.Add(new JournalLine(organizationId, branch, entry.Id, line.LedgerAccountId,
                    i + 1, line.DebitAmount, line.CreditAmount, line.Memo));
            }
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = [ex.Message] }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "JOURNAL_DRAFT_CREATED", "JournalEntry", entry.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "JOURNAL_NUMBER_OR_IDEMPOTENCY_CONFLICT" }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/accounting/journals/{entry.Id}",
            await MapJournalAsync(entry, db, ct));
    }

    private static async Task<IResult> PostJournalAsync(Guid organizationId, Guid journalId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var entry = await db.JournalEntries.SingleOrDefaultAsync(x => x.Id == journalId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (entry is null) return Results.NotFound();
        if (entry.StatusCode == AccountingStatuses.Posted)
            return Results.Ok(await MapJournalAsync(entry, db, ct));
        var period = await db.FiscalPeriods.SingleOrDefaultAsync(x => x.Id == entry.FiscalPeriodId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (period is null || period.StatusCode != AccountingStatuses.Open ||
            entry.JournalDate < period.StartsOn || entry.JournalDate > period.EndsOn)
            return Results.Conflict(new { code = "FISCAL_PERIOD_CLOSED_OR_INVALID" });
        var lines = await db.JournalLines.Where(x => x.JournalEntryId == entry.Id &&
            x.OrganizationId == organizationId && x.BranchId == branch).ToListAsync(ct);
        if (lines.Count < 2) return Results.Conflict(new { code = "JOURNAL_REQUIRES_TWO_LINES" });
        var accountIds = lines.Select(x => x.LedgerAccountId).Distinct().ToArray();
        var activeCount = await db.LedgerAccounts.CountAsync(x => accountIds.Contains(x.Id) &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive, ct);
        if (activeCount != accountIds.Length) return Results.Conflict(new { code = "JOURNAL_ACCOUNT_INACTIVE" });
        var debit = lines.Sum(x => x.DebitAmount);
        var credit = lines.Sum(x => x.CreditAmount);
        try { entry.Post(debit, credit, actor.Value); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "JOURNAL_NOT_DRAFT", message = ex.Message }); }
        catch (ArgumentException ex) { return Results.Conflict(new { code = "JOURNAL_NOT_BALANCED", message = ex.Message }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "JOURNAL_POSTED", "JournalEntry", entry.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { code = "JOURNAL_CONCURRENT_UPDATE" }); }
        return Results.Ok(await MapJournalAsync(entry, db, ct));
    }

    private static async Task<IResult> ReverseJournalAsync(Guid organizationId, Guid journalId,
        ReverseJournalRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var source = await db.JournalEntries.SingleOrDefaultAsync(x => x.Id == journalId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (source is null) return Results.NotFound();
        var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 120)
            return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED" });
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["A reversal reason up to 1000 characters is required."] });
        var reversalDescription = $"Reversal of {source.JournalNumber}: {request.Reason.Trim()}";
        var replay = await db.JournalEntries.AsNoTracking().SingleOrDefaultAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch &&
            x.CreatedByIdentityId == actor.Value && x.IdempotencyKey == key, ct);
        if (replay is not null)
        {
            var same = replay.ReversalOfJournalId == source.Id &&
                replay.FiscalPeriodId == request.FiscalPeriodId &&
                replay.JournalNumber == request.JournalNumber.Trim().ToUpperInvariant() &&
                replay.JournalDate == request.JournalDate && replay.Description == reversalDescription;
            return same ? Results.Ok(await MapJournalAsync(replay, db, ct)) :
                Results.Conflict(new { code = "IDEMPOTENCY_KEY_REUSED" });
        }
        if (source.StatusCode != AccountingStatuses.Posted || source.ReversedByJournalId.HasValue)
            return Results.Conflict(new { code = "JOURNAL_NOT_REVERSIBLE" });
        var period = await db.FiscalPeriods.SingleOrDefaultAsync(x => x.Id == request.FiscalPeriodId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.StatusCode == AccountingStatuses.Open, ct);
        if (period is null || request.JournalDate < period.StartsOn || request.JournalDate > period.EndsOn)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["fiscalPeriodId"] = ["An open period containing the reversal date is required."] });
        var sourceLines = await db.JournalLines.AsNoTracking().Where(x => x.JournalEntryId == source.Id)
            .OrderBy(x => x.LineNumber).ToListAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        JournalEntry reversal;
        try
        {
            reversal = new JournalEntry(organizationId, branch, period.Id, request.JournalNumber,
                request.JournalDate, reversalDescription,
                actor.Value, key, source.Id);
            db.JournalEntries.Add(reversal);
            for (var i = 0; i < sourceLines.Count; i++)
            {
                var line = sourceLines[i];
                db.JournalLines.Add(new JournalLine(organizationId, branch, reversal.Id,
                    line.LedgerAccountId, i + 1, line.CreditAmount, line.DebitAmount,
                    $"Reversal: {line.Memo}"));
            }
            reversal.Post(source.CreditTotal, source.DebitTotal, actor.Value);
            source.LinkReversal(reversal.Id);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return Results.Conflict(new { code = "JOURNAL_REVERSAL_INVALID", message = ex.Message });
        }
        await AddAuditAsync(http, db, organizationId, actor.Value, "JOURNAL_REVERSED", "JournalEntry", source.Id);
        await AddAuditAsync(http, db, organizationId, actor.Value, "JOURNAL_REVERSAL_POSTED", "JournalEntry", reversal.Id);
        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct);
            return Results.Conflict(new { code = "JOURNAL_CONCURRENT_UPDATE" });
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct);
            return Results.Conflict(new { code = "JOURNAL_REVERSAL_CONFLICT" });
        }
        return Results.Created($"/api/v1/organizations/{organizationId}/accounting/journals/{reversal.Id}",
            await MapJournalAsync(reversal, db, ct));
    }
}

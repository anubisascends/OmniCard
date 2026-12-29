using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Accounting;
using OmniCard.Shared.Inventory;
using OmniCard.Web.Services.Reports;

namespace OmniCard.Web.Services.Accounting;

/// <summary>The store's chart of accounts as a journal needs it.</summary>
public sealed class AccountingChart(
    IReadOnlyDictionary<AccountingAccount, AccountingAccountMapping> accounts,
    IReadOnlyDictionary<int, AccountingAccount> rules,
    IReadOnlyDictionary<int, Department> departments)
{
    public string NameOf(AccountingAccount account) =>
        accounts.TryGetValue(account, out var row) ? row.Name : AccountingAccounts.Info(account).DefaultName;

    public string? CodeOf(AccountingAccount account) => accounts.GetValueOrDefault(account)?.Code;
    public string? NoteOf(AccountingAccount account) => accounts.GetValueOrDefault(account)?.Note;

    public string? DepartmentName(int? id) =>
        id is int d ? departments.GetValueOrDefault(d)?.Name ?? $"#{d}" : null;

    /// <summary>The account a department's sales post to.</summary>
    public AccountingAccount SalesAccount(int? departmentId) =>
        departmentId is not int id ? AccountingAccounts.DefaultFor(null)
        : rules.TryGetValue(id, out var account) ? account
        : departments.TryGetValue(id, out var department) ? AccountingAccounts.DefaultFor(department)
        : AccountingAccount.SealedRetailSales;

    /// <summary>Whether <paramref name="account"/> has what an import file of <paramref name="format"/> needs: a name, and
    /// for Xero a code.</summary>
    public bool IsMapped(AccountingAccount account, AccountingExportFormat format) =>
        NameOf(account).Length > 0 && (format != AccountingExportFormat.Xero || !string.IsNullOrEmpty(CodeOf(account)));
}

/// <summary>Administration ▸ Accounting: which of the store's own accounts each bucket posts to.</summary>
public sealed class AccountingChartService(IDbContextFactory<OmniCardDbContext> dbFactory)
{
    public static AccountingChart Load(OmniCardDbContext ctx) => new(
        ctx.AccountingAccountMappings.AsNoTracking().ToDictionary(m => m.Account),
        ctx.AccountingDepartmentRules.AsNoTracking().ToDictionary(r => r.DepartmentId, r => r.Account),
        ctx.Departments.AsNoTracking().ToDictionary(d => d.Id));

    public AccountingChartDto Get()
    {
        using var ctx = dbFactory.CreateDbContext();
        var chart = Load(ctx);
        return new AccountingChartDto(
            AccountingAccounts.All.Select(a => new AccountingAccountDto(a.Account.ToString(), a.Type.ToString(), a.DefaultName,
                a.Basis, chart.NameOf(a.Account), chart.CodeOf(a.Account), chart.NoteOf(a.Account))).ToList(),
            ctx.Departments.AsNoTracking().OrderBy(d => d.SortOrder).ThenBy(d => d.Name).ToList()
                .Select(d => new AccountingDepartmentDto(d.Id, d.Name, d.IsActive, chart.SalesAccount(d.Id).ToString(),
                    AccountingAccounts.DefaultFor(d).ToString())).ToList(),
            AccountingAccounts.DepartmentTargets.Select(a => a.ToString()).ToList());
    }

    /// <exception cref="ReportRequestException">An unknown account or department, or text that's too long.</exception>
    public AccountingChartDto Update(AccountingChartUpdateRequest request, string userName)
    {
        using (var ctx = dbFactory.CreateDbContext())
        {
            var rows = ctx.AccountingAccountMappings.ToDictionary(m => m.Account);
            foreach (var change in request.Accounts ?? [])
            {
                var account = Parse(change.Account);
                var name = Clean(change.Name, AccountingAccountMapping.MaxNameLength, "account name") ?? "";
                var code = Clean(change.Code, AccountingAccountMapping.MaxCodeLength, "account code");
                var note = Clean(change.Note, AccountingAccountMapping.MaxNoteLength, "note");
                var isDefault = name == AccountingAccounts.Info(account).DefaultName && code is null && note is null;
                if (!rows.TryGetValue(account, out var row))
                {
                    if (isDefault) continue;
                    ctx.AccountingAccountMappings.Add(rows[account] = row = new AccountingAccountMapping { Account = account });
                }
                else if (isDefault)
                {
                    ctx.AccountingAccountMappings.Remove(row);
                    rows.Remove(account);
                    continue;
                }
                if (row.Id != 0 && row.Name == name && row.Code == code && row.Note == note) continue;
                (row.Name, row.Code, row.Note, row.UpdatedAt, row.UpdatedByName) = (name, code, note, DateTime.UtcNow, userName);
            }

            var departments = ctx.Departments.AsNoTracking().ToDictionary(d => d.Id);
            var rules = ctx.AccountingDepartmentRules.ToDictionary(r => r.DepartmentId);
            foreach (var change in request.Departments ?? [])
            {
                if (!departments.TryGetValue(change.DepartmentId, out var department))
                    throw new ReportRequestException("That department no longer exists.");
                var account = Parse(change.Account);
                if (!AccountingAccounts.DepartmentTargets.Contains(account))
                    throw new ReportRequestException($"Sales can't post to '{change.Account}'.");
                var rule = rules.GetValueOrDefault(change.DepartmentId);
                if (account == AccountingAccounts.DefaultFor(department))
                {
                    if (rule is not null) ctx.AccountingDepartmentRules.Remove(rule);
                    rules.Remove(change.DepartmentId);
                }
                else if (rule is not null) rule.Account = account;
                else
                    ctx.AccountingDepartmentRules.Add(rules[change.DepartmentId] =
                        new AccountingDepartmentRule { DepartmentId = change.DepartmentId, Account = account });
            }
            ctx.SaveChanges();
        }
        return Get();
    }

    private static AccountingAccount Parse(string? account) =>
        Enum.TryParse<AccountingAccount>(account, out var a) && Enum.IsDefined(a)
            ? a : throw new ReportRequestException($"Unknown account '{account}'.");

    private static string? Clean(string? text, int max, string what)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        return text.Length <= max ? text : throw new ReportRequestException($"The {what} can be at most {max} characters.");
    }
}

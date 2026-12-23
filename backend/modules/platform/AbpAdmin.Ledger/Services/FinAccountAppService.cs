using Microsoft.AspNetCore.Mvc;
using AbpAdmin.Grids;
using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Ledger.Data;
using AbpAdmin.Ledger.Entities;
using AbpAdmin.Ledger.Integration.Contracts;
using AbpAdmin.Ledger.Permissions;
using AbpAdmin.Ledger.Services.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.EntityFrameworkCore;

namespace AbpAdmin.Ledger.Services;

public class FinAccountAppService : FinanceAppServiceBase
{
    private readonly IDbContextProvider<LedgerDbContext> _db;

    public FinAccountAppService(IDbContextProvider<LedgerDbContext> db) => _db = db;

    public virtual Task<PagedResultDto<FinAccountDto>> GetListAsync(FinAccountListInput input) =>
        ReadListPageAsync(null, input);

    [HttpPost("api/app/fin-account/query")]
    public virtual Task<PagedResultDto<FinAccountDto>> QueryListAsync([FromBody] GridQueryInput grid, [FromQuery] FinAccountListInput input) =>
        ReadListPageAsync(grid, input);

    private async Task<PagedResultDto<FinAccountDto>> ReadListPageAsync(GridQueryInput? grid, FinAccountListInput input)
    {
        await RequireAnyAsync(null, FinancePermissions.Ledger.View, FinancePermissions.Account.Manage);
        var db = await _db.GetDbContextAsync();
        var q = db.Accounts.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(input.Code)) { var c = input.Code.Trim(); q = q.Where(a => a.Code.Contains(c)); }
        if (!string.IsNullOrWhiteSpace(input.Name)) { var n = input.Name.Trim(); q = q.Where(a => a.Name.Contains(n)); }
        if (input.Type.HasValue) { q = q.Where(a => a.Type == input.Type.Value); }
        if (input.IsActive.HasValue) { q = q.Where(a => a.IsActive == input.IsActive.Value); }
        else { q = q.Where(a => a.IsActive); }

        var definition = new GridQueryDefinition<FinAccount>()
            .SearchableField("code", x => x.Code)
            .SearchableField("name", x => x.Name)
            .SearchableEnumField("type", x => x.Type)
            .SearchableEnumField("normalSide", x => x.NormalSide)
            .Field("isSystem", x => x.IsSystem)
            .Field("enabled", x => x.IsActive);
        if (grid != null) q = definition.Filter(q, grid);
        var total = await q.CountAsync();
        var skip = grid?.SkipCount ?? Math.Max(0, input.SkipCount);
        var take = grid?.MaxResultCount ?? (input.MaxResultCount <= 0 ? DefaultPageSize : Math.Min(MaxPageSize, input.MaxResultCount));
        var rows = await (grid == null
            ? q.OrderBy(a => a.Code)
            : definition.OrderBy(q, grid, "code", false, x => x.Id)).Skip(skip).Take(take)
            .Select(a => new
            {
                A = a,
                Has = db.Entries.Any(e => db.SubAccounts.Any(s => s.Id == e.SubAccountId && s.AccountId == a.Id)),
            })
            .ToListAsync();
        return new PagedResultDto<FinAccountDto>(total, rows.Select(r => Map(r.A, r.Has)).ToList());
    }

    public virtual async Task<FinAccountDto> GetAsync(Guid id)
    {
        await RequireAnyAsync(null, FinancePermissions.Ledger.View, FinancePermissions.Account.Manage);
        var a = await FindAsync(id);
        return Map(a, await HasEntriesAsync(id));
    }

    [Authorize(FinancePermissions.Account.Manage)]
    public virtual async Task<FinAccountDto> CreateAsync(CreateUpdateFinAccountDto input)
    {
        var code = Validate(input);
        var db = await _db.GetDbContextAsync();
        await EnsureCodeUniqueAsync(db, code, null);
        await EnsureParentAsync(db, input.ParentId, null);
        var a = new FinAccount(GuidGenerator.Create(), code, input.Name.Trim(), input.Type, input.Direction,
            isSystem: false, parentId: input.ParentId, tenantId: CurrentTenant.Id);
        await db.Accounts.AddAsync(a);
        await db.SaveChangesAsync();
        return Map(a, false);
    }

    [Authorize(FinancePermissions.Account.Manage)]
    public virtual async Task<FinAccountDto> UpdateAsync(Guid id, CreateUpdateFinAccountDto input)
    {
        var code = Validate(input);
        var db = await _db.GetDbContextAsync();
        var a = await FindAsync(id, tracking: true);
        EnsureNotSystem(a);
        var has = await HasEntriesAsync(id);
        if (has && (a.Code != code || a.Type != input.Type || a.NormalSide != input.Direction))
        {
            throw new BusinessException(FinanceErrorCodes.AccountHasEntries).WithData("Code", a.Code);
        }

        if (a.Code != code) { await EnsureCodeUniqueAsync(db, code, id); }
        await EnsureParentAsync(db, input.ParentId, id);
        a.Code = code;
        a.Name = input.Name.Trim();
        a.Type = input.Type;
        a.NormalSide = input.Direction;
        a.ParentId = input.ParentId;
        await db.SaveChangesAsync();
        return Map(a, has);
    }

    [Authorize(FinancePermissions.Account.Manage)]
    public virtual async Task DeleteAsync(Guid id)
    {
        var db = await _db.GetDbContextAsync();
        var a = await FindAsync(id, tracking: true);
        EnsureNotSystem(a);
        if (await HasEntriesAsync(id) || await db.ManualAdjusts.AnyAsync(m => m.DebitAccountId == id || m.CreditAccountId == id))
        {
            throw new BusinessException(FinanceErrorCodes.AccountHasEntries).WithData("Code", a.Code);
        }

        if (await db.Accounts.AnyAsync(x => x.ParentId == id))
        {
            throw new BusinessException(FinanceErrorCodes.AccountHasChildren).WithData("Code", a.Code);
        }

        var subIds = await db.SubAccounts.Where(s => s.AccountId == id).Select(s => s.Id).ToListAsync();
        if (subIds.Count > 0)
        {
            db.BalanceProjections.RemoveRange(await db.BalanceProjections.Where(p => subIds.Contains(p.SubAccountId)).ToListAsync());
            db.SubAccounts.RemoveRange(await db.SubAccounts.Where(s => s.AccountId == id).ToListAsync());
        }

        db.Accounts.Remove(a);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            if (await db.Accounts.AnyAsync(x => x.Id == id))
            {
                throw new BusinessException(FinanceErrorCodes.AccountHasEntries).WithData("Code", a.Code);
            }

            throw;
        }
    }

    [Authorize(FinancePermissions.Account.Manage)]
    public virtual Task<FinAccountDto> DisableAsync(Guid id) => SetActiveAsync(id, false);

    [Authorize(FinancePermissions.Account.Manage)]
    public virtual Task<FinAccountDto> EnableAsync(Guid id) => SetActiveAsync(id, true);

    protected virtual async Task<FinAccountDto> SetActiveAsync(Guid id, bool active)
    {
        var db = await _db.GetDbContextAsync();
        var a = await FindAsync(id, tracking: true);
        EnsureNotSystem(a);
        a.IsActive = active;
        await db.SaveChangesAsync();
        return Map(a, await HasEntriesAsync(id));
    }

    private static string Validate(CreateUpdateFinAccountDto input)
    {
        var code = input.Code?.Trim() ?? "";
        if (code.Length == 0 || code.Length > LedgerConsts.MaxCodeLength)
        {
            throw new BusinessException(FinanceErrorCodes.InvalidEvent).WithData("Field", "code");
        }

        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > LedgerConsts.MaxNameLength)
        {
            throw new BusinessException(FinanceErrorCodes.InvalidEvent).WithData("Field", "name");
        }

        if (!Enum.IsDefined(input.Type) || !Enum.IsDefined(input.Direction))
        {
            throw new BusinessException(FinanceErrorCodes.InvalidEvent).WithData("Field", "type/direction");
        }

        return code;
    }

    private static void EnsureNotSystem(FinAccount a)
    {
        if (a.IsSystem)
        {
            throw new BusinessException(FinanceErrorCodes.AccountSystemReadOnly).WithData("Code", a.Code);
        }
    }

    private static async Task EnsureCodeUniqueAsync(LedgerDbContext db, string code, Guid? selfId)
    {
        if (await db.Accounts.AnyAsync(a => a.Code == code && a.Id != selfId))
        {
            throw new BusinessException(FinanceErrorCodes.AccountCodeDuplicate).WithData("Code", code);
        }
    }

    private static async Task EnsureParentAsync(LedgerDbContext db, Guid? parentId, Guid? selfId)
    {
        if (parentId == null) { return; }
        if (parentId == selfId || !await db.Accounts.AnyAsync(a => a.Id == parentId))
        {
            throw new BusinessException(FinanceErrorCodes.AccountNotFound).WithData("ParentId", parentId);
        }

        var cur = parentId;
        for (var i = 0; cur != null && i < 64; i++)
        {
            if (cur == selfId) { throw new BusinessException(FinanceErrorCodes.AccountNotFound).WithData("ParentId", parentId); }
            cur = await db.Accounts.Where(a => a.Id == cur).Select(a => a.ParentId).FirstOrDefaultAsync();
        }
    }

    private async Task<FinAccount> FindAsync(Guid id, bool tracking = false)
    {
        var db = await _db.GetDbContextAsync();
        var q = tracking ? db.Accounts : db.Accounts.AsNoTracking();
        return await q.FirstOrDefaultAsync(a => a.Id == id)
               ?? throw new BusinessException(FinanceErrorCodes.AccountNotFound).WithData("Id", id);
    }

    private async Task<bool> HasEntriesAsync(Guid id)
    {
        var db = await _db.GetDbContextAsync();
        return await db.Entries.AnyAsync(e => db.SubAccounts.Any(s => s.Id == e.SubAccountId && s.AccountId == id));
    }

    private static FinAccountDto Map(FinAccount a, bool has) => new()
    {
        Id = a.Id, Code = a.Code, Name = a.Name, Type = a.Type, Direction = a.NormalSide,
        ParentId = a.ParentId, IsSystem = a.IsSystem, IsActive = a.IsActive, HasEntries = has,
    };
}

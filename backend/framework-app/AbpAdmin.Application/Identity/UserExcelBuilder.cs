using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.DataDictionaries;
using AbpAdmin.Desensitization;
using AbpAdmin.Grids;
using Volo.Abp.Data;
using EasyAbp.Abp.DataDictionary;
using MiniExcelLibs;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

public class UserExcelBuilder : IUserExcelBuilder, ITransientDependency
{
    private static readonly MaskedAttribute EmailMaskSpec = new(MaskKindEnum.Email);
    private static readonly MaskedAttribute MobileMaskSpec = new(MaskKindEnum.Mobile);

    private const int OuMembershipBatchSize = 1000;

    private readonly IRepository<IdentityUser, Guid> _gridUsers;
    private readonly IUserDirectRoleNameLookup _directRoleNameLookup;
    private readonly IRepository<IdentityUserOrganizationUnit> _userOuRepository;
    private readonly IOrganizationUnitRepository _organizationUnitRepository;
    private readonly IDataDictionaryRenderer _dataDictionaryRenderer;

    private readonly IAdminGridProjections _gridProjections;

    public UserExcelBuilder(
        IRepository<IdentityUser, Guid> gridUsers,
        IUserDirectRoleNameLookup directRoleNameLookup,
        IRepository<IdentityUserOrganizationUnit> userOuRepository,
        IOrganizationUnitRepository organizationUnitRepository,
        IDataDictionaryRenderer dataDictionaryRenderer,
        IAdminGridProjections gridProjections)
    {
        _gridUsers = gridUsers;
        _gridProjections = gridProjections;
        _directRoleNameLookup = directRoleNameLookup;
        _userOuRepository = userOuRepository;
        _organizationUnitRepository = organizationUnitRepository;
        _dataDictionaryRenderer = dataDictionaryRenderer;
    }

    private async Task<IQueryable<UserGridRecord>> OrderedGridAsync(GridQueryInput input, EmployeeFields fields, DateTimeOffset asOf)
        => IdentityUserGridQuery.Apply((await _gridProjections.UsersAsync()).Where(r => r.CanExport), input, fields, asOf);

    [UnitOfWork(isTransactional: false)]
    public virtual async Task<long> CountGridAsync(GridQueryInput query, EmployeeFields fields, DateTimeOffset asOf, CancellationToken cancellationToken = default)
        => await _gridUsers.AsyncExecuter.LongCountAsync(await OrderedGridAsync(query, fields, asOf), cancellationToken);

    [UnitOfWork(isTransactional: false)]
    public virtual async Task<UserExportContent> BuildGridAsync(GridQueryInput query, int maxResultCount, EmployeeFields fields, DateTimeOffset asOf, CancellationToken cancellationToken = default)
    {
        var ordered = await OrderedGridAsync(query, fields, asOf);
        var rows = await _gridUsers.AsyncExecuter.ToListAsync(ordered.Take(maxResultCount)
            .Select(r => new ExportRow(r.User, fields.Contact && r.CanViewContact, fields.Security && r.CanViewSecurity)), cancellationToken);
        var access = new UserExportAccess(
            rows.Select(r => r.User.Id).ToArray(),
            rows.Where(r => r.Contact).Select(r => r.User.Id).ToArray(),
            rows.Where(r => r.Security).Select(r => r.User.Id).ToArray());
        return new UserExportContent(await BuildWorkbookAsync(rows, cancellationToken), access);
    }

    private sealed record ExportRow(IdentityUser User, bool Contact, bool Security);

    private async Task<byte[]> BuildWorkbookAsync(List<ExportRow> users, CancellationToken cancellationToken)
    {
        var userIds = users.Select(u => u.User.Id).ToList();
        var directRoleMap = await _directRoleNameLookup.GetManyAsync(userIds, cancellationToken);
        var roleNamesById = userIds.ToDictionary(
            id => id,
            id => (IList<string>)directRoleMap[id].ToList());

        var ouIdsByUserId = new Dictionary<Guid, List<Guid>>();
        foreach (var userIdChunk in userIds.Chunk(OuMembershipBatchSize))
        {
            var chunkIds = userIdChunk.ToList();
            var memberships = await _userOuRepository.GetListAsync(
                x => chunkIds.Contains(x.UserId),
                includeDetails: false,
                cancellationToken);
            foreach (var membership in memberships)
            {
                if (!ouIdsByUserId.TryGetValue(membership.UserId, out var ouIds))
                {
                    ouIdsByUserId[membership.UserId] = ouIds = new List<Guid>();
                }

                ouIds.Add(membership.OrganizationUnitId);
            }
        }

        var ouIdSet = ouIdsByUserId.Values
            .SelectMany(ids => ids)
            .Distinct()
            .ToList();
        var ouDisplayNameById = ouIdSet.Count == 0
            ? new Dictionary<Guid, string>()
            : (await _organizationUnitRepository.GetListAsync(ouIdSet, cancellationToken: cancellationToken))
                .ToDictionary(ou => ou.Id, ou => ou.DisplayName);
        var ouDisplayNamesByUserId = ouIdsByUserId.ToDictionary(
            kv => kv.Key,
            kv => (IList<string>)kv.Value
                .Select(id => ouDisplayNameById.GetValueOrDefault(id))
                .Where(n => n != null)
                .Select(n => n!)
                .ToList());

        var renderDtos = users.Select(x => new UserExportRenderDto
        {
            IsActiveCode = x.User.IsActive
                ? AbpAdminDictionaryCodes.EnabledStatusItems.Enabled
                : AbpAdminDictionaryCodes.EnabledStatusItems.Disabled
        }).ToList();
        renderDtos = await _dataDictionaryRenderer.RenderListAsync(renderDtos);

        var includeSecurity = users.Any(u => u.Security);
        var rows = users.Zip(renderDtos, (entry, r) =>
        {
            var x = entry.User;
            var safeLogin = UserNickname.SafeLoginName(x.UserName, x.PhoneNumber) ?? "";
            var row = new Dictionary<string, object?>
            {
                [UserExportColumnNames.Nickname] = SpreadsheetTextSanitizer.Sanitize(x.GetProperty<string>(UserNickname.PropertyName) ?? safeLogin),
                [UserExportColumnNames.UserName] = SpreadsheetTextSanitizer.Sanitize(entry.Contact ? x.UserName : safeLogin),
                [UserExportColumnNames.Name] = SpreadsheetTextSanitizer.Sanitize(x.Name),
                [UserExportColumnNames.Surname] = SpreadsheetTextSanitizer.Sanitize(x.Surname),
                [UserExportColumnNames.Email] = SpreadsheetTextSanitizer.Sanitize(
                    entry.Contact ? x.Email : StringMasker.Mask(x.Email, EmailMaskSpec)),
                [UserExportColumnNames.PhoneNumber] = SpreadsheetTextSanitizer.Sanitize(
                    entry.Contact ? x.PhoneNumber : StringMasker.Mask(x.PhoneNumber, MobileMaskSpec)),
                [UserExportColumnNames.IsActive] = r.IsActiveText ?? (x.IsActive ? UserExportBooleanTexts.Yes : UserExportBooleanTexts.No),
                [UserExportColumnNames.RoleNames] = SpreadsheetTextSanitizer.Sanitize(string.Join(";", roleNamesById.GetValueOrDefault(x.Id, new List<string>()))),
                [UserExportColumnNames.OrganizationUnits] = SpreadsheetTextSanitizer.Sanitize(string.Join(";", ouDisplayNamesByUserId.GetValueOrDefault(x.Id, new List<string>()))),
                [UserExportColumnNames.CreationTime] = x.CreationTime.ToString("yyyy-MM-dd HH:mm:ss"),
            };
            if (includeSecurity)
            {
                row[UserExportColumnNames.EmailConfirmed] = !entry.Security ? null : x.EmailConfirmed ? UserExportBooleanTexts.Yes : UserExportBooleanTexts.No;
                row[UserExportColumnNames.PhoneNumberConfirmed] = !entry.Security ? null : x.PhoneNumberConfirmed ? UserExportBooleanTexts.Yes : UserExportBooleanTexts.No;
                row[UserExportColumnNames.LockoutEnd] = entry.Security ? x.LockoutEnd?.ToString("yyyy-MM-dd HH:mm:ss") : null;
                row[UserExportColumnNames.LastPasswordChangeTime] = entry.Security ? x.LastPasswordChangeTime?.ToString("yyyy-MM-dd HH:mm:ss") : null;
            }
            return row;
        });

        using var stream = new MemoryStream();
        MiniExcel.SaveAs(stream, rows);
        return stream.ToArray();
    }
}

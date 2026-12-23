using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.Identity;
using P = AbpAdmin.Identity.EmployeeDirectoryPermissions;
using AbpAdmin.Tenants;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.OpenIddict.Applications;
using Volo.Abp.OpenIddict.Authorizations;
using Volo.Abp.OpenIddict.Tokens;

namespace AbpAdmin.EntityFrameworkCore;

public sealed class EfCoreAdminGridProjections(IDbContextProvider<AbpAdminDbContext> provider,
    EmployeeDirectory employees)
    : IAdminGridProjections, ITransientDependency
{
    private sealed class ExtensionValue
    {
        public Guid Id { get; set; }
        public string? Value { get; set; }
    }

    public async Task<IQueryable<UserGridRecord>> UsersAsync()
    {
        var db = await provider.GetDbContextAsync();
        var (users, rights) = await employees.GetGridAsync();
        IQueryable<Guid> Ids(string permission) =>
            EmployeeDirectory.Filter(db.Users, rights[permission]).Select(u => u.Id);
        var viewContact = Ids(P.ViewContact);
        var viewSecurity = Ids(P.ViewSecurity);
        var update = Ids(P.Update);
        var export = Ids(P.Export);
        var delete = Ids(P.Delete);
        var manageAccess = Ids(P.ManageAccess);
        var manageDepartments = Ids(P.ManageDepartments);
        var manageRoles = Ids(P.ManageRoles);
        var managePermissions = Ids(P.ManagePermissions);
        var impersonate = Ids(P.Impersonate);

        return from user in users
               from employee in db.EmployeeAccess.Where(e => e.Id == user.Id && e.TenantId == user.TenantId)
                   .DefaultIfEmpty()
               let login = user.UserName
               let emailShaped = !login.StartsWith("@") && !login.EndsWith("@")
                   && login.Length - login.Replace("@", "").Length == 1
               let safeLogin = emailShaped || login == user.PhoneNumber ? null : login
               let nickname = EF.Property<string?>(user, UserNickname.PropertyName)
               select new UserGridRecord
               {
                   User = user, Nickname = nickname, SafeLoginName = safeLogin,
                   DisplayName = nickname ?? safeLogin, Employee = employee,
                   CanViewContact = rights[P.ViewContact].IsAll || viewContact.Contains(user.Id),
                   CanViewSecurity = rights[P.ViewSecurity].IsAll || viewSecurity.Contains(user.Id),
                   CanUpdate = rights[P.Update].IsAll || update.Contains(user.Id),
                   CanExport = rights[P.Export].IsAll || export.Contains(user.Id),
                   CanDelete = rights[P.Delete].IsAll || delete.Contains(user.Id),
                   CanManageAccess = rights[P.ManageAccess].IsAll || manageAccess.Contains(user.Id),
                   CanManageDepartments = rights[P.ManageDepartments].IsAll || manageDepartments.Contains(user.Id),
                   CanManageRoles = rights[P.ManageRoles].IsAll || manageRoles.Contains(user.Id),
                   CanManagePermissions = rights[P.ManagePermissions].IsAll || managePermissions.Contains(user.Id),
                   CanImpersonate = rights[P.Impersonate].IsAll || impersonate.Contains(user.Id)
               };
    }

    public async Task<Dictionary<Guid, string?>> UserDisplayNamesAsync(
        IEnumerable<Guid?> ids, CancellationToken cancellationToken = default)
    {
        var keys = ids.OfType<Guid>().Distinct().ToArray();
        if (keys.Length == 0)
        {
            return [];
        }

        return await (await UsersAsync())
            .Where(x => keys.Contains(x.User.Id))
            .Select(x => new { x.User.Id, x.DisplayName })
            .ToDictionaryAsync(x => x.Id, x => x.DisplayName, cancellationToken);
    }

    public async Task<IQueryable<SubjectGridRecord<OpenIddictToken>>> TokensAsync()
    {
        var db = await provider.GetDbContextAsync();
        var users = await UsersAsync();
        return from row in db.Set<OpenIddictToken>().AsNoTracking()
               join app in db.Set<OpenIddictApplication>() on row.ApplicationId equals app.Id into applications
               from app in applications.DefaultIfEmpty()
               join user in users on row.Subject equals user.User.Id.ToString() into directory
               from user in directory.DefaultIfEmpty()
               select new SubjectGridRecord<OpenIddictToken>
               {
                   Row = row, ApplicationClientId = app.ClientId, UserDisplayName = user.DisplayName
               };
    }

    public async Task<IQueryable<SubjectGridRecord<OpenIddictAuthorization>>> AuthorizationsAsync()
    {
        var db = await provider.GetDbContextAsync();
        var users = await UsersAsync();
        return from row in db.Set<OpenIddictAuthorization>().AsNoTracking()
               join app in db.Set<OpenIddictApplication>() on row.ApplicationId equals app.Id into applications
               from app in applications.DefaultIfEmpty()
               join user in users on row.Subject equals user.User.Id.ToString() into directory
               from user in directory.DefaultIfEmpty()
               select new SubjectGridRecord<OpenIddictAuthorization>
               {
                   Row = row, ApplicationClientId = app.ClientId, UserDisplayName = user.DisplayName
               };
    }

    public async Task<IQueryable<RoleGridRecord>> RolesAsync()
    {
        var db = await provider.GetDbContextAsync();
        var remarks = db.Database.SqlQuery<ExtensionValue>(
            $"""SELECT "Id", "ExtraProperties"::jsonb ->> 'Remark' AS "Value" FROM "AbpRoles" """);
        return from role in db.Roles.AsNoTracking()
               join remark in remarks on role.Id equals remark.Id
               select new RoleGridRecord { Role = role, Remark = remark.Value };
    }

    private sealed class TenantAssignments
    {
        public Guid Id { get; set; }
        public string? EditionId { get; set; }
        public string? PackageId { get; set; }
    }

    public async Task<IQueryable<TenantGridRecord>> TenantsAsync(bool canReadEditionNames, bool canReadPackages)
    {
        var db = await provider.GetDbContextAsync();
        var assignments = db.Database.SqlQuery<TenantAssignments>(
            $"""
             SELECT "Id", "ExtraProperties"::jsonb ->> 'EditionId' AS "EditionId",
                    "ExtraProperties"::jsonb ->> 'PackageId' AS "PackageId" FROM "AbpTenants"
             """);
        return from tenant in db.Tenants.AsNoTracking()
               join property in assignments on tenant.Id equals property.Id
               join edition in db.Editions.Where(x => canReadEditionNames) on property.EditionId equals edition.Id.ToString() into editions
               from edition in editions.DefaultIfEmpty()
               join plan in db.TenantPackages.Where(x => canReadPackages) on property.PackageId equals plan.Id.ToString() into plans
               from plan in plans.DefaultIfEmpty()
               select new TenantGridRecord
               {
                   Tenant = tenant,
                   Edition = edition == null ? property.EditionId : edition.DisplayName,
                   Package = !canReadPackages ? null : plan == null ? property.PackageId : plan.Name,
                   ActivationState = EF.Property<byte>(tenant, AbpAdminTenantConsts.ActivationStatePropertyName),
                   EditionEnd = EF.Property<DateTime?>(tenant, AbpAdminTenantConsts.EditionEndDateUtcPropertyName)
               };
    }
}

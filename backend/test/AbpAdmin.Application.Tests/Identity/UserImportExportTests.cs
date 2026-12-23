using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Controllers;
using AbpAdmin.DataScopes;
using AbpAdmin.Permissions;
using AbpAdmin.Grids;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.BlobStoring;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using MiniExcelLibs;
using Shouldly;
using Volo.Abp.Identity;
using Volo.Abp.Identity.Settings;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Security.Claims;
using Volo.Abp.Linq;
using Volo.Abp.SettingManagement;
using Xunit;
using UserGrants = AbpAdmin.Permissions.AbpAdminPermissions.Identity.Users;

namespace AbpAdmin.Identity;

public abstract class UserImportExportTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IIdentityUserAdminAppService _identityUserAdminAppService;
    private readonly IdentityUserManager _userManager;
    private readonly ISettingManager _settingManager;

    protected UserImportExportTests()
    {
        _identityUserAdminAppService = GetRequiredService<IIdentityUserAdminAppService>();
        _userManager = GetRequiredService<IdentityUserManager>();
        _settingManager = GetRequiredService<ISettingManager>();
    }

    [Fact]
    public async Task Masked_export_does_not_repeat_a_mobile_number_in_the_login_or_nickname()
    {
        var mobile = "139" + Random.Shared.Next(10000000, 100000000);
        var user = new IdentityUser(Guid.NewGuid(), mobile, $"{Guid.NewGuid():N}@example.test");
        user.SetPhoneNumber(mobile, true);
        (await _userManager.CreateAsync(user, "Test@123456")).Succeeded.ShouldBeTrue();
        var query = new GridQueryInput
        {
            Filters = [new() { Field = "id", Conditions = [new() { Op = "eq", Value = user.Id.ToString() }] }]
        };
        var export = await GetRequiredService<IUserExcelBuilder>().BuildGridAsync(query, 1, default, DateTimeOffset.UtcNow);
        export.Access.Rows.ShouldBe([user.Id]);
        export.Access.Contacts.ShouldBeEmpty();
        using var stream = new MemoryStream(export.Bytes);
        var row = stream.Query(useHeaderRow: true).Cast<IDictionary<string, object>>().Single();
        row[UserExportColumnNames.PhoneNumber].ToString()!.ShouldContain("*");
        row.Values.ShouldNotContain(mobile);
    }

    [Fact]
    public async Task Export_checks_each_row_and_blocks_old_plaintext_when_a_colleague_moves()
    {
        var prefix = $"row_{Guid.NewGuid():N}";
        var actor = await CreateIdentityUserAsync(_userManager, prefix + "_actor", prefix + "_actor@example.test", "Test@123456");
        var colleague = await CreateIdentityUserAsync(_userManager, prefix + "_team", prefix + "_team@example.test", "Test@123456");
        var outside = await CreateIdentityUserAsync(_userManager, prefix + "_0", prefix + "_0@example.test", "Test@123456");
        var unit = new OrganizationUnit(Guid.NewGuid(), prefix);
        var directory = new IdentityRole(Guid.NewGuid(), prefix + "-all");
        var supervisor = new IdentityRole(Guid.NewGuid(), prefix + "-team");
        var grants = GetRequiredService<IPermissionDataSeeder>();
        await WithUnitOfWorkAsync(async () =>
        {
            await GetRequiredService<EmployeeRegistry>().EnrollAsync(actor);
            await GetRequiredService<OrganizationUnitManager>().CreateAsync(unit);
            foreach (var role in new[] { directory, supervisor })
            {
                await GetRequiredService<IIdentityRoleRepository>().InsertAsync(role, autoSave: true);
                await GetRequiredService<IRepository<RoleDataScope, Guid>>().InsertAsync(
                    new RoleDataScope(Guid.NewGuid(), role.Name,
                        role == directory ? DataScopeTypeEnum.All : DataScopeTypeEnum.CurrentOu,
                        purpose: DataScopePurposeEnum.Employees));
                (await _userManager.AddToRoleAsync(await _userManager.GetByIdAsync(actor), role.Name)).Succeeded.ShouldBeTrue();
            }
            await grants.SeedAsync("R", directory.Name, [IdentityPermissions.Users.Default]);
            await grants.SeedAsync("R", supervisor.Name,
                [IdentityPermissions.Users.Default, UserGrants.Export, UserGrants.ViewContact, UserGrants.ViewSecurity]);
            await _userManager.SetOrganizationUnitsAsync(actor, [unit.Id]);
            await _userManager.SetOrganizationUnitsAsync(colleague, [unit.Id]);
        });

        using var principal = GetRequiredService<ICurrentPrincipalAccessor>().Change(
            new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(AbpClaimTypes.UserId, actor.ToString()),
                new Claim(AbpClaimTypes.Role, directory.Name), new Claim(AbpClaimTypes.Role, supervisor.Name)], "Testing")));
        var builder = GetRequiredService<IUserExcelBuilder>();
        var files = GetRequiredService<IRepository<UserExcelFile, Guid>>();
        var blobs = GetRequiredService<IBlobContainer<UserExportBlobContainer>>();
        var controller = new UserExportController(GetRequiredService<IAdminGridProjections>(), GetRequiredService<IAsyncQueryableExecuter>(),
            builder, files, blobs, GetRequiredService<IPermissionChecker>())
        {
            LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>(),
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        Task<IActionResult> DownloadAsync(Guid id) => WithUnitOfWorkAsync(() => controller.GetExportFileAsync(id));
        Task<string> DigestAsync() => WithUnitOfWorkAsync(() =>
            UserExportJobArgs.GetAccessDigestAsync(GetRequiredService<ICurrentDataScopeProvider>()));
        var fields = new EmployeeFields(true, true);
        var query = new GridQueryInput { Keyword = prefix, Sort = [new() { Field = "userName", Direction = "asc" }] };
        var asOf = DateTimeOffset.UtcNow;
        (await builder.CountGridAsync(query, fields, asOf)).ShouldBe(2);
        var team = await builder.BuildGridAsync(query, 100, fields, asOf);
        team.Access.Rows.ShouldBe([actor, colleague]);

        var job = GetRequiredService<UserExportJob>();
        var args = new UserExportJobArgs
        {
            UserId = actor, GridQuery = query, MaskSensitive = false, IncludeSecurity = true,
            StatusAsOf = asOf, AccessDigest = await DigestAsync()
        };
        await WithUnitOfWorkAsync(() => grants.SeedAsync("R", directory.Name, [UserGrants.Export]));
        await WithUnitOfWorkAsync(() => job.ExecuteAsync(args));
        (await WithUnitOfWorkAsync(controller.GetExportFilesAsync)).ShouldBeEmpty();
        args.AccessDigest = null;
        await WithUnitOfWorkAsync(() => job.ExecuteAsync(args));
        (await WithUnitOfWorkAsync(controller.GetExportFilesAsync)).ShouldBeEmpty();
        args.AccessDigest = await DigestAsync();
        await job.ExecuteAsync(args);
        var file = (await WithUnitOfWorkAsync(controller.GetExportFilesAsync)).ShouldHaveSingleItem();
        var bytes = (await DownloadAsync(file.Id)).ShouldBeOfType<FileContentResult>().FileContents;
        using var stream = new MemoryStream(bytes);
        var rows = stream.Query(useHeaderRow: true).Cast<IDictionary<string, object>>().ToList();
        rows.Count.ShouldBe(3);
        rows[0][UserExportColumnNames.UserName].ShouldBe(prefix + "_0");
        rows[0][UserExportColumnNames.Email].ToString()!.ShouldContain("*");
        rows[0][UserExportColumnNames.EmailConfirmed].ShouldBeNull();
        rows[2][UserExportColumnNames.Email].ShouldBe(prefix + "_team@example.test");
        rows[2][UserExportColumnNames.EmailConfirmed].ShouldBe(UserExportBooleanTexts.No);

        var legacy = new UserExcelFile(Guid.NewGuid(), "old.xlsx", creatorId: actor,
            accessSnapshot: JsonSerializer.Serialize(new { Fields = fields, UserIds = new[] { actor, colleague } }));
        await WithUnitOfWorkAsync(async () =>
        {
            await files.InsertAsync(legacy);
            await blobs.SaveAsync(legacy.Id.ToString(), team.Bytes);
        });
        (await DownloadAsync(legacy.Id)).ShouldBeOfType<FileContentResult>();
        await WithUnitOfWorkAsync(() => _userManager.SetOrganizationUnitsAsync(colleague, []));
        (await DownloadAsync(file.Id)).ShouldBeOfType<ForbidResult>();
        (await DownloadAsync(legacy.Id)).ShouldBeOfType<ForbidResult>();
        var after = await builder.BuildGridAsync(query, 100, fields, asOf);
        after.Access.Rows.ShouldBe([outside, actor, colleague]);
        after.Access.Contacts.ShouldBe([actor]);
        after.Access.Security.ShouldBe([actor]);
        (await builder.CountGridAsync(new() { Keyword = prefix + "_team@example.test" }, fields, asOf)).ShouldBe(0);

        await WithUnitOfWorkAsync(() => _userManager.SetOrganizationUnitsAsync(colleague, [unit.Id]));
        (await DownloadAsync(file.Id)).ShouldBeOfType<FileContentResult>();
        await WithUnitOfWorkAsync(async () =>
            (await _userManager.RemoveFromRoleAsync(await _userManager.GetByIdAsync(actor), supervisor.Name)).Succeeded.ShouldBeTrue());
        (await DownloadAsync(file.Id)).ShouldBeOfType<ForbidResult>();
        var revoked = await builder.BuildGridAsync(query, 100, fields, asOf);
        revoked.Access.Rows.ShouldBe([outside, actor, colleague]);
        revoked.Access.Contacts.ShouldBeEmpty();
        revoked.Access.Security.ShouldBeEmpty();
    }

    [Fact]
    public async Task Export_job_and_download_recheck_actual_memberships_fields_and_admission()
    {
        var prefix = $"excel_{Guid.NewGuid():N}";
        var actor = await CreateIdentityUserAsync(_userManager, prefix, $"{prefix}@example.test", "Test@123456");
        var report = await CreateIdentityUserAsync(_userManager, prefix + "_report", $"{prefix}_report@example.test", "Test@123456");
        await CreateIdentityUserAsync(_userManager, prefix + "_other", $"{prefix}_other@example.test", "Test@123456");
        var unit = new OrganizationUnit(Guid.NewGuid(), prefix);
        var role = new IdentityRole(Guid.NewGuid(), prefix);
        await WithUnitOfWorkAsync(async () =>
        {
            await GetRequiredService<EmployeeRegistry>().EnrollAsync(actor);
            await GetRequiredService<OrganizationUnitManager>().CreateAsync(unit);
            await GetRequiredService<IIdentityRoleRepository>().InsertAsync(role, autoSave: true);
            await GetRequiredService<IPermissionDataSeeder>().SeedAsync("R", role.Name,
                [IdentityPermissions.Users.Default, UserGrants.Export, UserGrants.ViewSecurity]);
            await GetRequiredService<IRepository<RoleDataScope, Guid>>().InsertAsync(
                new RoleDataScope(Guid.NewGuid(), role.Name, DataScopeTypeEnum.CurrentOu, purpose: DataScopePurposeEnum.Employees));
            (await _userManager.AddToRoleAsync(await _userManager.GetByIdAsync(actor), role.Name)).Succeeded.ShouldBeTrue();
            await _userManager.SetOrganizationUnitsAsync(actor, [unit.Id]);
            await _userManager.SetOrganizationUnitsAsync(report, [unit.Id]);
        });

        var files = GetRequiredService<IRepository<UserExcelFile, Guid>>();
        var job = GetRequiredService<UserExportJob>();
        var input = new UserExportJobArgs { UserId = actor, Filter = prefix, IncludeSecurity = true };
        using (GetRequiredService<ICurrentPrincipalAccessor>().Change(
                   new ClaimsPrincipal(new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, actor.ToString())], "Testing"))))
        {
            input.AccessDigest = await WithUnitOfWorkAsync(() =>
                UserExportJobArgs.GetAccessDigestAsync(GetRequiredService<ICurrentDataScopeProvider>()));
        }
        await WithUnitOfWorkAsync(() => job.ExecuteAsync(input));
        var file = (await WithUnitOfWorkAsync(() => files.GetListAsync(f => f.CreatorId == actor))).Single();
        var permissions = Substitute.For<IPermissionChecker>();
        permissions.IsGrantedAsync(AbpAdminPermissions.Identity.Users.ViewSecurity).Returns(true);
        var controller = new UserExportController(GetRequiredService<IAdminGridProjections>(), GetRequiredService<IAsyncQueryableExecuter>(),
            GetRequiredService<IUserExcelBuilder>(), files, GetRequiredService<IBlobContainer<UserExportBlobContainer>>(), permissions)
        {
            LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>(),
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        Task<IActionResult> DownloadAsync(Guid id) => WithUnitOfWorkAsync(() => controller.GetExportFileAsync(id));
        (await DownloadAsync(file.Id)).ShouldBeOfType<ForbidResult>();
        (await WithUnitOfWorkAsync(controller.GetExportFilesAsync)).ShouldNotContain(f => f.Id == file.Id);

        using var principal = GetRequiredService<ICurrentPrincipalAccessor>().Change(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, actor.ToString())], "Testing")));
        var content = (await DownloadAsync(file.Id)).ShouldBeOfType<FileContentResult>();
        var history = await WithUnitOfWorkAsync(controller.GetExportFilesAsync);
        history.ShouldHaveSingleItem().Id.ShouldBe(file.Id);
        history[0].FileName.ShouldBe(file.FileName);
        using var stream = new MemoryStream(content.FileContents);
        var rows = stream.Query(useHeaderRow: true).Cast<IDictionary<string, object>>().ToList();
        rows.Select(r => r[UserExportColumnNames.UserName]?.ToString()).Order().ShouldBe([prefix, prefix + "_report"]);
        rows.All(r => r[UserExportColumnNames.Email].ToString()!.Contains('*')).ShouldBeTrue();
        rows[0].ContainsKey(UserExportColumnNames.LockoutEnd).ShouldBeTrue();

        var maskedLegacy = new UserExcelFile(Guid.NewGuid(), "old-masked.xlsx", creatorId: actor,
            accessSnapshot: JsonSerializer.Serialize(new { Fields = new EmployeeFields(false, true), UserIds = new[] { actor, report } }));
        await WithUnitOfWorkAsync(() => files.InsertAsync(maskedLegacy));
        (await DownloadAsync(maskedLegacy.Id)).ShouldBeOfType<ForbidResult>();
        foreach (var broken in new string?[]
        {
            null, "{", "{}", """{"UserIds":[],"Fields":{}}""",
            """{"Rows":[],"Contacts":[],"Security":null}""",
            """{"Rows":[],"Rows":[],"Contacts":[],"Security":[]}""",
            """{"Rows":[],"Contacts":[],"Security":[],"UserIds":[],"Fields":{"Contact":false,"Security":false}}""",
            JsonSerializer.Serialize(new UserExportAccess([actor], [], [report]))
        })
        {
            var old = new UserExcelFile(Guid.NewGuid(), "legacy.xlsx", creatorId: actor, accessSnapshot: broken);
            await WithUnitOfWorkAsync(() => files.InsertAsync(old));
            (await DownloadAsync(old.Id)).ShouldBeOfType<ForbidResult>();
        }
        var missing = new UserExcelFile(Guid.NewGuid(), "missing.xlsx", creatorId: actor, accessSnapshot: file.AccessSnapshot);
        await WithUnitOfWorkAsync(() => files.InsertAsync(missing));
        (await DownloadAsync(missing.Id)).ShouldBeOfType<NotFoundResult>();

        permissions.IsGrantedAsync(AbpAdminPermissions.Identity.Users.ViewSecurity).Returns(false);
        (await DownloadAsync(file.Id)).ShouldBeOfType<ForbidResult>();
        permissions.IsGrantedAsync(AbpAdminPermissions.Identity.Users.ViewSecurity).Returns(true);
        await WithUnitOfWorkAsync(() => _userManager.SetOrganizationUnitsAsync(report, []));
        (await DownloadAsync(file.Id)).ShouldBeOfType<ForbidResult>();

        await WithUnitOfWorkAsync(async () =>
        {
            var access = await GetRequiredService<IRepository<EmployeeAccess, Guid>>().GetAsync(actor);
            access.ChangeAdmission(false);
        });
        var before = await WithUnitOfWorkAsync(() => files.CountAsync(f => f.CreatorId == actor));
        await WithUnitOfWorkAsync(() => job.ExecuteAsync(input));
        (await WithUnitOfWorkAsync(() => files.CountAsync(f => f.CreatorId == actor))).ShouldBe(before);
    }

    [Fact]
    public async Task EnqueueExportAsync_Should_Return_Queued_Status()
    {
        var result = await _identityUserAdminAppService.EnqueueExportAsync(null);

        result.ShouldNotBeNull();
        result.IsQueued.ShouldBeTrue();
        result.Message.ShouldNotBeNullOrEmpty();
        result.Message.ShouldContain("已排队");
    }

    [Fact]
    public async Task GridExport_Should_Keep_Filtered_Order_Across_Pages_And_Mask_Contact_Details()
    {
        var prefix = "grid-export-" + Guid.NewGuid().ToString("N")[..8];
        var usernames = new[] { prefix + "-a", prefix + "-b" };
        var ids = new List<Guid>();
        try
        {
            foreach (var name in usernames)
                ids.Add(await CreateIdentityUserAsync(_userManager, name, name + "@example.org", "Test@123456"));

            var query = new GridQueryInput
            {
                SkipCount = 1, MaxResultCount = 1, Keyword = prefix.ToUpperInvariant(),
                Filters = [new() { Field = "isActive", Conditions = [new() { Op = "eq", Value = "true" }] }],
                Sort = [new() { Field = "userName", Direction = "desc" }]
            };
            var builder = GetRequiredService<IUserExcelBuilder>();
            var asOf = DateTimeOffset.UtcNow;
            (await builder.CountGridAsync(query, default, asOf)).ShouldBe(2);
            var export = await builder.BuildGridAsync(query, 1000, default, asOf);
            export.Access.Rows.ShouldBe(ids.AsEnumerable().Reverse());
            using var stream = new MemoryStream(export.Bytes);
            var rows = stream.Query(useHeaderRow: true).Cast<IDictionary<string, object>>().ToList();
            rows.Select(r => r[UserExportColumnNames.UserName]?.ToString()).ShouldBe(usernames.Reverse());
            foreach (var row in rows)
            {
                row[UserExportColumnNames.Email].ToString().ShouldNotBeNull().ShouldContain("*");
                row.ContainsKey(UserExportColumnNames.LockoutEnd).ShouldBeFalse();
                row.ContainsKey(UserExportColumnNames.LastPasswordChangeTime).ShouldBeFalse();
                row.ContainsKey(UserExportColumnNames.EmailConfirmed).ShouldBeFalse();
                row.ContainsKey(UserExportColumnNames.PhoneNumberConfirmed).ShouldBeFalse();
            }
        }
        finally
        {
            foreach (var id in ids)
                await CleanupTestUserAsync(_userManager, id);
        }
    }

    [Theory]
    [InlineData(1000, false, false)]
    [InlineData(1001, false, true)]
    [InlineData(2, true, true)]
    public async Task GridExport_Should_Choose_Download_Or_Queue_Using_The_Filtered_Count(int total, bool background, bool queued)
    {
        var query = new GridQueryInput { Keyword = "test" };
        var builder = Substitute.For<IUserExcelBuilder>();
        var jobs = Substitute.For<IBackgroundJobManager>();
        var permissions = Substitute.For<IPermissionChecker>();
        builder.CountGridAsync(query, default, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns((long)total);
        builder.BuildGridAsync(query, total, default, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(new UserExportContent([1], new([], [], [])));
        var controller = new UserExportController(GetRequiredService<IAdminGridProjections>(), GetRequiredService<IAsyncQueryableExecuter>(), builder,
            GetRequiredService<IRepository<UserExcelFile, Guid>>(), GetRequiredService<IBlobContainer<UserExportBlobContainer>>(), permissions)
        {
            LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>(),
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var result = await WithUnitOfWorkAsync(() => controller.ExportQueryAsync(query, jobs, background));
        if (queued)
        {
            result.ShouldBeOfType<AcceptedResult>().Value.ShouldBeOfType<UserExportResultDto>().IsQueued.ShouldBeTrue();
            await jobs.Received(1).EnqueueAsync(Arg.Is<UserExportJobArgs>(a =>
                a.GridQuery == query && a.MaskSensitive && a.StatusAsOf != default && a.UserId != Guid.Empty
                && !string.IsNullOrEmpty(a.AccessDigest)));
        }
        else
        {
            result.ShouldBeOfType<FileContentResult>().FileContents.ShouldBe(new byte[] { 1 });
            await jobs.DidNotReceiveWithAnyArgs().EnqueueAsync<UserExportJobArgs>(default!);
        }
    }

    [Fact]
    public async Task BuildAsync_Should_Export_OrganizationUnit_DisplayNames()
    {
        var userName = $"export-ou-{Guid.NewGuid().ToString("N")[..8]}";
        var userId = await CreateIdentityUserAsync(_userManager, userName, $"{userName}@test.com", "Test@123456");

        var ouManager = GetRequiredService<OrganizationUnitManager>();
        var ou = new OrganizationUnit(Guid.NewGuid(), $"ExportOu-{Guid.NewGuid().ToString("N")[..6]}", parentId: null);
        await WithUnitOfWorkAsync(async () =>
        {
            await ouManager.CreateAsync(ou);
            var user = (await _userManager.FindByIdAsync(userId.ToString()))!;
            await _userManager.AddToOrganizationUnitAsync(user, ou);
        });

        try
        {
            var builder = GetRequiredService<IUserExcelBuilder>();
            var file = await builder.BuildGridAsync(new GridQueryInput { Keyword = userName }, 10,
                new EmployeeFields(true, true), DateTimeOffset.UtcNow);

            using var stream = new MemoryStream(file.Bytes);
            var rows = stream.Query(useHeaderRow: true)
                .Cast<IDictionary<string, object>>()
                .ToList();
            rows.ShouldNotBeEmpty();

            var row = rows.Single(x => x[UserExportColumnNames.UserName]?.ToString() == userName);
            row[UserExportColumnNames.Email]?.ToString().ShouldBe($"{userName}@test.com");
            row.ContainsKey(UserExportColumnNames.LockoutEnd).ShouldBeTrue();
            row.ContainsKey(UserExportColumnNames.LastPasswordChangeTime).ShouldBeTrue();
            row[UserExportColumnNames.OrganizationUnits]!.ToString()!.ShouldContain(ou.DisplayName);
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var user = await _userManager.FindByIdAsync(userId.ToString());
                if (user != null)
                {
                    await _userManager.RemoveFromOrganizationUnitAsync(user, ou);
                }
                await ouManager.DeleteAsync(ou.Id);
            });
            await CleanupTestUserAsync(_userManager, userId);
        }
    }

    [Fact]
    public async Task BuildAsync_Should_Export_Direct_Roles_Only()
    {
        var userName = $"export-role-{Guid.NewGuid().ToString("N")[..8]}";
        var directRoleName = "export-direct-" + Guid.NewGuid().ToString("N")[..6];
        var ouRoleName = "export-ou-role-" + Guid.NewGuid().ToString("N")[..6];
        var userId = await CreateIdentityUserAsync(_userManager, userName, $"{userName}@test.com", "Test@123456");
        var roleManager = GetRequiredService<IdentityRoleManager>();
        var ouManager = GetRequiredService<OrganizationUnitManager>();
        var ouRepository = GetRequiredService<IOrganizationUnitRepository>();
        Guid? ouId = null;
        Guid? directRoleId = null;
        Guid? ouRoleId = null;

        await WithUnitOfWorkAsync(async () =>
        {
            var directRole = new IdentityRole(Guid.NewGuid(), directRoleName);
            var ouRole = new IdentityRole(Guid.NewGuid(), ouRoleName);
            (await roleManager.CreateAsync(directRole)).Succeeded.ShouldBeTrue();
            (await roleManager.CreateAsync(ouRole)).Succeeded.ShouldBeTrue();
            directRoleId = directRole.Id;
            ouRoleId = ouRole.Id;
            var ou = new OrganizationUnit(Guid.NewGuid(), $"ExportRoleOu-{Guid.NewGuid().ToString("N")[..6]}");
            await ouManager.CreateAsync(ou);
            ouId = ou.Id;
        });
        await WithUnitOfWorkAsync(async () =>
        {
            await ouManager.AddRoleToOrganizationUnitAsync(ouRoleId!.Value, ouId!.Value);
            var user = (await _userManager.FindByIdAsync(userId.ToString()))!;
            (await _userManager.AddToRoleAsync(user, directRoleName)).Succeeded.ShouldBeTrue();
            await _userManager.AddToOrganizationUnitAsync(user, await ouRepository.GetAsync(ouId.Value));
        });

        try
        {
            var file = await GetRequiredService<IUserExcelBuilder>()
                .BuildGridAsync(new GridQueryInput { Keyword = userName }, 10, new EmployeeFields(true, true), DateTimeOffset.UtcNow);
            using var stream = new MemoryStream(file.Bytes);
            var row = stream.Query(useHeaderRow: true)
                .Cast<IDictionary<string, object>>()
                .Single(x => x[UserExportColumnNames.UserName]?.ToString() == userName);
            var roles = row[UserExportColumnNames.RoleNames]?.ToString() ?? "";
            roles.ShouldContain(directRoleName);
            roles.ShouldNotContain(ouRoleName);
        }
        finally
        {
            await CleanupTestUserAsync(_userManager, userId);
            await WithUnitOfWorkAsync(async () =>
            {
                foreach (var id in new[] { directRoleId, ouRoleId })
                {
                    if (id is not Guid roleId)
                    {
                        continue;
                    }

                    var role = await roleManager.FindByIdAsync(roleId.ToString());
                    if (role != null)
                    {
                        await roleManager.DeleteAsync(role);
                    }
                }
            });
            await WithUnitOfWorkAsync(async () =>
            {
                if (ouId is Guid id && await ouRepository.FindAsync(id) != null)
                {
                    await ouManager.DeleteAsync(id);
                }
            });
        }
    }

    private async Task<IdentityUser> CreateUserWithLastPasswordChangeAsync(
        string userName, DateTimeOffset? lastPasswordChangeTime, bool isExternal = false)
    {
        var user = new IdentityUser(Guid.NewGuid(), userName, $"{userName}@test.com");
        if (isExternal)
        {
            user.IsExternal = true;
            (await _userManager.CreateAsync(user)).Succeeded.ShouldBeTrue();
        }
        else
        {
            (await _userManager.CreateAsync(user, "Test@123456")).Succeeded.ShouldBeTrue();
        }
        user.SetLastPasswordChangeTime(lastPasswordChangeTime);
        return user;
    }

    [Fact]
    public async Task PeriodicPasswordChange_Should_Be_False_When_Feature_Disabled()
    {
        var user = await CreateUserWithLastPasswordChangeAsync(
            $"pwd-off-{Guid.NewGuid():N}"[..20], DateTimeOffset.UtcNow.AddDays(-365));
        try
        {
            (await _userManager.ShouldPeriodicallyChangePasswordAsync(user)).ShouldBeFalse();
        }
        finally
        {
            await CleanupTestUserAsync(_userManager, user.Id);
        }
    }

    [Fact]
    public async Task PeriodicPasswordChange_Should_Be_False_When_Period_Is_Zero()
    {
        await _settingManager.SetGlobalAsync(
            IdentitySettingNames.Password.ForceUsersToPeriodicallyChangePassword, "true");
        await _settingManager.SetGlobalAsync(
            IdentitySettingNames.Password.PasswordChangePeriodDays, "0");

        var user = await CreateUserWithLastPasswordChangeAsync(
            $"pwd-zero-{Guid.NewGuid():N}"[..20], DateTimeOffset.UtcNow.AddDays(-365));
        try
        {
            (await _userManager.ShouldPeriodicallyChangePasswordAsync(user)).ShouldBeFalse();
        }
        finally
        {
            await CleanupTestUserAsync(_userManager, user.Id);
            await _settingManager.SetGlobalAsync(
                IdentitySettingNames.Password.ForceUsersToPeriodicallyChangePassword, "false");
            await _settingManager.SetGlobalAsync(
                IdentitySettingNames.Password.PasswordChangePeriodDays, "0");
        }
    }

    [Fact]
    public async Task PeriodicPasswordChange_Should_Be_True_When_Password_Expired()
    {
        await _settingManager.SetGlobalAsync(
            IdentitySettingNames.Password.ForceUsersToPeriodicallyChangePassword, "true");
        await _settingManager.SetGlobalAsync(
            IdentitySettingNames.Password.PasswordChangePeriodDays, "30");

        var user = await CreateUserWithLastPasswordChangeAsync(
            $"pwd-exp-{Guid.NewGuid():N}"[..20], DateTimeOffset.UtcNow.AddDays(-40));
        try
        {
            (await _userManager.ShouldPeriodicallyChangePasswordAsync(user)).ShouldBeTrue();
        }
        finally
        {
            await CleanupTestUserAsync(_userManager, user.Id);
            await _settingManager.SetGlobalAsync(
                IdentitySettingNames.Password.ForceUsersToPeriodicallyChangePassword, "false");
            await _settingManager.SetGlobalAsync(
                IdentitySettingNames.Password.PasswordChangePeriodDays, "0");
        }
    }

    [Fact]
    public async Task PeriodicPasswordChange_Should_Be_False_When_Password_Not_Expired()
    {
        await _settingManager.SetGlobalAsync(
            IdentitySettingNames.Password.ForceUsersToPeriodicallyChangePassword, "true");
        await _settingManager.SetGlobalAsync(
            IdentitySettingNames.Password.PasswordChangePeriodDays, "30");

        var user = await CreateUserWithLastPasswordChangeAsync(
            $"pwd-ok-{Guid.NewGuid():N}"[..20], DateTimeOffset.UtcNow.AddDays(-10));
        try
        {
            (await _userManager.ShouldPeriodicallyChangePasswordAsync(user)).ShouldBeFalse();
        }
        finally
        {
            await CleanupTestUserAsync(_userManager, user.Id);
            await _settingManager.SetGlobalAsync(
                IdentitySettingNames.Password.ForceUsersToPeriodicallyChangePassword, "false");
            await _settingManager.SetGlobalAsync(
                IdentitySettingNames.Password.PasswordChangePeriodDays, "0");
        }
    }

    [Fact]
    public async Task PeriodicPasswordChange_Should_Be_False_For_External_User()
    {
        await _settingManager.SetGlobalAsync(
            IdentitySettingNames.Password.ForceUsersToPeriodicallyChangePassword, "true");
        await _settingManager.SetGlobalAsync(
            IdentitySettingNames.Password.PasswordChangePeriodDays, "30");

        var user = await CreateUserWithLastPasswordChangeAsync(
            $"pwd-ext-{Guid.NewGuid():N}"[..20], DateTimeOffset.UtcNow.AddDays(-40), isExternal: true);
        try
        {
            user.PasswordHash.ShouldBeNull();
            (await _userManager.ShouldPeriodicallyChangePasswordAsync(user)).ShouldBeFalse();
        }
        finally
        {
            await CleanupTestUserAsync(_userManager, user.Id);
            await _settingManager.SetGlobalAsync(
                IdentitySettingNames.Password.ForceUsersToPeriodicallyChangePassword, "false");
            await _settingManager.SetGlobalAsync(
                IdentitySettingNames.Password.PasswordChangePeriodDays, "0");
        }
    }
}

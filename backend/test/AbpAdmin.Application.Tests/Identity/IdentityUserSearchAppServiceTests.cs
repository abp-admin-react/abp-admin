using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.Linq.DynamicQueryable;
using AbpAdmin.Permissions;
using NSubstitute;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Validation;
using Xunit;

namespace AbpAdmin.Identity;

public abstract class IdentityUserSearchAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IIdentityUserSearchAppService _searchAppService;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IdentityUserManager _userManager;

    protected IdentityUserSearchAppServiceTests()
    {
        _searchAppService = GetRequiredService<IIdentityUserSearchAppService>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
        _userManager = GetRequiredService<IdentityUserManager>();
    }

    [Fact]
    public async Task GetAvailableFields_Should_Return_Whitelist_With_Metadata()
    {
        var fields = await _searchAppService.GetAvailableFieldsAsync();

        fields.ShouldNotBeEmpty();
        fields.Select(f => f.Field).ShouldContain("UserName");
        fields.Select(f => f.Field).ShouldContain("CreationTime");
        var userName = fields.Single(f => f.Field == "UserName");
        userName.ValueType.ShouldBe("string");
        userName.Comparisons.ShouldContain(DynamicComparison.Contains);
    }

    [Fact]
    public async Task Search_Should_Filter_By_Contains()
    {
        var marker = $"dynsearch_{_guidGenerator.Create():N}";
        await CreateUserAsync($"{marker}_alice");
        await CreateUserAsync($"{marker}_bob");

        var result = await _searchAppService.SearchAsync(new IdentityUserDynamicSearchInput
        {
            Conditions = new()
            {
                new DynamicCondition { Field = "UserName", Comparison = DynamicComparison.Contains, Value = marker },
            },
            MaxResultCount = 50,
        });

        result.TotalCount.ShouldBe(2);
        result.Items.All(u => u.UserName.Contains(marker)).ShouldBeTrue();
    }

    [Fact]
    public async Task Search_Should_Filter_By_Boolean_Equality()
    {
        var marker = $"dynsearch_{_guidGenerator.Create():N}";
        await CreateUserAsync($"{marker}_alice");

        var result = await _searchAppService.SearchAsync(new IdentityUserDynamicSearchInput
        {
            Conditions = new()
            {
                new DynamicCondition { Field = "UserName", Comparison = DynamicComparison.Contains, Value = marker },
                new DynamicCondition { Field = "IsActive", Comparison = DynamicComparison.Equal, Value = "true" },
            },
            MaxResultCount = 50,
        });

        result.TotalCount.ShouldBe(1);
        result.Items[0].UserName.ShouldBe($"{marker}_alice");
    }

    [Fact]
    public async Task Search_Should_Combine_Conditions_With_Or()
    {
        var marker = $"dynsearch_{_guidGenerator.Create():N}";
        await CreateUserAsync($"{marker}_alice");
        await CreateUserAsync($"{marker}_bob");
        await CreateUserAsync($"{marker}_carol");

        var result = await _searchAppService.SearchAsync(new IdentityUserDynamicSearchInput
        {
            Conditions = new()
            {
                new DynamicCondition { Field = "UserName", Comparison = DynamicComparison.EndsWith, Value = "_alice" },
                new DynamicCondition { Field = "UserName", Comparison = DynamicComparison.EndsWith, Value = "_bob", Logic = DynamicLogic.Or },
            },
            MaxResultCount = 50,
        });

        result.TotalCount.ShouldBe(2);
    }

    [Fact]
    public async Task Search_Should_Reject_Too_Many_Conditions()
    {
        var conditions = Enumerable.Range(0, 33)
            .Select(i => new DynamicCondition { Field = "UserName", Comparison = DynamicComparison.Contains, Value = i.ToString() })
            .ToList();

        var exception = await Should.ThrowAsync<AbpValidationException>(() =>
            _searchAppService.SearchAsync(new IdentityUserDynamicSearchInput { Conditions = conditions }));

        exception.Message.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Search_Should_Reject_Field_Outside_Whitelist()
    {
        var exception = await Should.ThrowAsync<UserFriendlyException>(() =>
            _searchAppService.SearchAsync(new IdentityUserDynamicSearchInput
            {
                Conditions = new()
                {
                    new DynamicCondition { Field = "PasswordHash", Comparison = DynamicComparison.Equal, Value = "x" },
                },
            }));

        exception.Message.ShouldContain("PasswordHash");
    }

    [Fact]
    public async Task Search_Should_Reject_Invalid_Sorting()
    {
        await Should.ThrowAsync<AbpValidationException>(() =>
            _searchAppService.SearchAsync(new IdentityUserDynamicSearchInput
            {
                Sorting = "PasswordHash ASC",
            }));
    }

    [Fact]
    public async Task Grid_should_filter_and_sort_all_users_before_paging()
    {
        var prefix = $"grid_{_guidGenerator.Create():N}";
        await CreateUserAsync(prefix + "_alice");
        var betty = await CreateUserAsync(prefix + "_betty");
        var carl = await CreateUserAsync(prefix + "_carl");
        (await _userManager.SetLockoutEndDateAsync(betty, DateTimeOffset.UtcNow.AddDays(1))).Succeeded.ShouldBeTrue();
        (await _userManager.SetTwoFactorEnabledAsync(carl, true)).Succeeded.ShouldBeTrue();

        var query = new GridQueryInput { Keyword = prefix, MaxResultCount = 1 };
        (await _searchAppService.QueryAsync(query)).Items.Single().UserName.ShouldBe(prefix + "_alice");
        query.Filters =
        [
            new() { Field = "status", Join = "or", Conditions = [
                new() { Op = "eq", Value = "active" }, new() { Op = "eq", Value = "locked" }] },
            new() { Field = "userName", Conditions = [new() { Op = "notContains", Value = "alice" }] }
        ];
        query.Sort = [new() { Field = "twoFactorEnabled", Direction = "desc" }, new() { Field = "userName" }];
        var first = await _searchAppService.QueryAsync(query);
        first.TotalCount.ShouldBe(2);
        first.Items.Single().Id.ShouldBe(carl.Id);
        first.Items.Single().TwoFactorEnabled.ShouldBe(true);
        query.SkipCount = 1;
        var second = await _searchAppService.QueryAsync(query);
        second.Items.Single().Status.ShouldBe("locked");
        second.Items.Single().IsLocked.ShouldBe(true);
        second.Items.Single().ConcurrencyStamp.ShouldBe(betty.ConcurrencyStamp);
        using (GetRequiredService<ICurrentTenant>().Change(Guid.NewGuid()))
        {
            (await _searchAppService.QueryAsync(query)).TotalCount.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Read_only_users_cannot_infer_security_fields_from_the_row_search_or_sort()
    {
        var user = await CreateUserAsync($"private_{_guidGenerator.Create():N}");
        (await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddDays(1))).Succeeded.ShouldBeTrue();
        (await _userManager.AccessFailedAsync(user)).Succeeded.ShouldBeTrue();
        await WithUnitOfWorkAsync(async () =>
        {
            var readOnly = new IdentityUserSearchAppService(
                Substitute.For<IPermissionChecker>(), GetRequiredService<IAdminGridProjections>())
            {
                LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>()
            };
            var input = new GridQueryInput { Keyword = user.Email };
            (await readOnly.QueryAsync(input)).TotalCount.ShouldBe(0);
            (await _searchAppService.QueryAsync(input)).Items.Single().Id.ShouldBe(user.Id);
            input.Keyword = user.UserName;
            var row = (await readOnly.QueryAsync(input)).Items.Single();
            row.TwoFactorEnabled.ShouldBeNull();
            row.IsLocked.ShouldBeNull();
            row.LockoutEnabled.ShouldBeNull();
            row.LockoutEnd.ShouldBeNull();
            row.EmailConfirmed.ShouldBeNull();
            row.PhoneNumberConfirmed.ShouldBeNull();
            row.AccessFailedCount.ShouldBeNull();
            row.LastPasswordChangeTime.ShouldBeNull();
            row.Status.ShouldBe("active");
            var full = (await _searchAppService.QueryAsync(input)).Items.Single();
            full.AccessFailedCount.ShouldBe(1);
            full.Status.ShouldBe("locked");
            input.Filters = [new() { Field = "status", Conditions = [new() { Op = "eq", Value = "locked" }] }];
            (await readOnly.QueryAsync(input)).TotalCount.ShouldBe(0);

            foreach (var field in new[] { "email", "phoneNumber", "twoFactorEnabled", "emailConfirmed", "isLocked", "accessFailedCount" })
            {
                var filter = new GridQueryInput { Filters = [new() { Field = field, Conditions = [new() { Op = "eq", Value = "true" }] }] };
                await Should.ThrowAsync<AbpValidationException>(() => readOnly.QueryAsync(filter));
                var sort = new GridQueryInput { Sort = [new() { Field = field }] };
                await Should.ThrowAsync<AbpValidationException>(() => readOnly.QueryAsync(sort));
            }
        });
    }

    private async Task<IdentityUser> CreateUserAsync(string userName)
    {
        var user = new IdentityUser(_guidGenerator.Create(), userName, $"{userName}@abpadmin.test");
        (await _userManager.CreateAsync(user)).Succeeded.ShouldBeTrue();
        return user;
    }

    [Fact]
    public async Task Combined_roles_do_not_expose_hidden_contacts_or_security_through_filters_and_sorting()
    {
        var suffix = _guidGenerator.Create().ToString("N");
        var inside = await CreateUserAsync("z_" + suffix);
        var email = $"a_{suffix}@outside.test";
        var outside = new IdentityUser(_guidGenerator.Create(), email, email) { Name = "public-" + suffix };
        outside.SetPhoneNumber("13700009999", true);
        outside.SetEmailConfirmed(true);
        (await _userManager.CreateAsync(outside)).Succeeded.ShouldBeTrue();
        (await _userManager.SetTwoFactorEnabledAsync(outside, true)).Succeeded.ShouldBeTrue();
        (await _userManager.SetLockoutEndDateAsync(outside, DateTimeOffset.UtcNow.AddDays(1))).Succeeded.ShouldBeTrue();

        await WithUnitOfWorkAsync(async () =>
        {
            var users = await GetRequiredService<IAdminGridProjections>().UsersAsync();
            var grid = Substitute.For<IAdminGridProjections>();
            grid.UsersAsync().Returns(users.Where(r => r.User.Id == inside.Id || r.User.Id == outside.Id)
                .Select(r => new UserGridRecord
                {
                    User = r.User, Employee = r.Employee, Nickname = r.Nickname,
                    SafeLoginName = r.SafeLoginName, DisplayName = r.DisplayName,
                    CanViewContact = r.User.Id == inside.Id,
                    CanViewSecurity = r.User.Id == inside.Id,
                    CanUpdate = r.User.Id == inside.Id
                }));
            var app = new IdentityUserSearchAppService(GetRequiredService<IPermissionChecker>(), grid)
            {
                LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>()
            };
            var rows = await app.QueryAsync(new GridQueryInput { Sort = [new() { Field = "email" }] });
            rows.TotalCount.ShouldBe(2);
            var visible = rows.Items[0];
            visible.Id.ShouldBe(inside.Id);
            visible.Email.ShouldBe(inside.Email);
            visible.CanUpdate.ShouldBeTrue();
            var hidden = rows.Items[^1];
            hidden.CanUpdate.ShouldBeFalse();
            hidden.CanViewContact.ShouldBeFalse();
            hidden.CanViewSecurity.ShouldBeFalse();
            hidden.UserName.ShouldBeEmpty();
            hidden.Email.ShouldBe("a****@outside.test");
            hidden.PhoneNumber.ShouldBe("137****9999");
            hidden.TwoFactorEnabled.ShouldBeNull();
            hidden.EmailConfirmed.ShouldBeNull();
            hidden.IsLocked.ShouldBeNull();
            hidden.Status.ShouldBe("active");
            foreach (var keyword in new[] { outside.Email, outside.PhoneNumber })
                (await app.QueryAsync(new GridQueryInput { Keyword = keyword })).TotalCount.ShouldBe(0);

            foreach (var (field, op, value) in new[]
            {
                ("email", "eq", email), ("phoneNumber", "contains", "9999"), ("email", "ne", inside.Email),
                ("status", "eq", "locked"), ("twoFactorEnabled", "eq", "true"), ("isLocked", "ne", "false")
            })
            {
                var query = new GridQueryInput { Filters = [new() { Field = field, Conditions = [new() { Op = op, Value = value }] }] };
                (await app.QueryAsync(query)).TotalCount.ShouldBe(0);
            }

            var dynamic = new IdentityUserDynamicSearchInput { Sorting = "Email ASC" };
            var ordered = await app.SearchAsync(dynamic);
            ordered.Items[0].Id.ShouldBe(inside.Id);
            var masked = ordered.Items[^1];
            masked.Email.ShouldBe("a****@outside.test");
            masked.PhoneNumber.ShouldBe("137****9999");
            masked.EmailConfirmed.ShouldBeNull();
            dynamic.Conditions = [new() { Field = "Email", Comparison = DynamicComparison.NotEqual, Value = inside.Email }];
            (await app.SearchAsync(dynamic)).TotalCount.ShouldBe(0);
            dynamic.Conditions.Add(new DynamicCondition
            {
                Field = "Name", Comparison = DynamicComparison.Equal, Value = outside.Name, Logic = DynamicLogic.Or
            });
            (await app.SearchAsync(dynamic)).Items.Single().Id.ShouldBe(outside.Id);
            dynamic.Conditions = [new() { Field = "EmailConfirmed", Comparison = DynamicComparison.Equal, Value = "true" }];
            (await app.SearchAsync(dynamic)).TotalCount.ShouldBe(0);
            dynamic.Conditions = [new() { Field = "PhoneNumber", Comparison = DynamicComparison.Null }];
            (await app.SearchAsync(dynamic)).Items.Single().Id.ShouldBe(inside.Id);
            dynamic.Conditions = [new() { Field = "PhoneNumber", Comparison = DynamicComparison.NotNull }];
            (await app.SearchAsync(dynamic)).TotalCount.ShouldBe(0);
            dynamic.Conditions = [new() { Field = "UserName", Comparison = DynamicComparison.NotEqual, Value = inside.UserName }];
            (await app.SearchAsync(dynamic)).TotalCount.ShouldBe(0);
        });
    }

    [Fact]
    public async Task Legacy_email_as_login_is_not_searchable_as_nickname_by_read_only_users()
    {
        var mailbox = $"legacy-{Guid.NewGuid():N}@example.test";
        var user = new IdentityUser(_guidGenerator.Create(), mailbox, mailbox);
        await WithUnitOfWorkAsync(async () => (await _userManager.CreateAsync(user)).Succeeded.ShouldBeTrue());
        await WithUnitOfWorkAsync(async () =>
        {
            var reader = new IdentityUserSearchAppService(
                Substitute.For<IPermissionChecker>(), GetRequiredService<IAdminGridProjections>())
            {
                LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>()
            };
            var matched = await reader.QueryAsync(new GridQueryInput { Keyword = mailbox });
            matched.TotalCount.ShouldBe(0);
            var row = (await reader.QueryAsync(new GridQueryInput
            {
                Filters = [new() { Field = "id", Conditions = [new() { Op = "eq", Value = user.Id.ToString() }] }]
            })).Items.Single();
            row.UserName.ShouldBeEmpty();
            row.Nickname.ShouldBeNull();
            var legacy = await reader.SearchAsync(new IdentityUserDynamicSearchInput
            {
                Conditions = [new() { Field = "UserName", Comparison = DynamicComparison.Contains, Value = mailbox }]
            });
            legacy.TotalCount.ShouldBe(0);
            (await _searchAppService.QueryAsync(new GridQueryInput { Keyword = mailbox })).Items.Single().UserName.ShouldBe(mailbox);
        });
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Contact_and_security_are_separate_read_permissions(bool contact, bool security)
    {
        var user = await CreateUserAsync($"separate_{_guidGenerator.Create():N}");
        await WithUnitOfWorkAsync(async () =>
        {
            var permissions = Substitute.For<IPermissionChecker>();
            permissions.IsGrantedAsync(AbpAdminPermissions.Identity.Users.ViewContact).Returns(contact);
            permissions.IsGrantedAsync(AbpAdminPermissions.Identity.Users.ViewSecurity).Returns(security);
            var app = new IdentityUserSearchAppService(permissions, GetRequiredService<IAdminGridProjections>())
            {
                LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>()
            };
            var columns = (await app.GetAvailableFieldsAsync()).Select(x => x.Field).ToList();
            columns.Contains("Email").ShouldBe(contact);
            columns.Contains("PhoneNumber").ShouldBe(contact);
            columns.Contains("EmailConfirmed").ShouldBe(security);
            var row = (await app.QueryAsync(new GridQueryInput { Keyword = user.UserName })).Items.Single();
            row.AccessFailedCount.HasValue.ShouldBe(security);
            row.TwoFactorEnabled.HasValue.ShouldBe(security);
            (await app.QueryAsync(new GridQueryInput { Keyword = user.Email })).TotalCount.ShouldBe(contact ? 1L : 0L);
            var search = new IdentityUserDynamicSearchInput
            {
                Conditions = [new() { Field = "Email", Comparison = DynamicComparison.Equal, Value = user.Email }]
            };
            if (contact)
                (await app.SearchAsync(search)).Items.Single().EmailConfirmed.ShouldBeNull();
            else
            {
                await Should.ThrowAsync<UserFriendlyException>(() => app.SearchAsync(search));
                await Should.ThrowAsync<AbpValidationException>(() =>
                    app.SearchAsync(new IdentityUserDynamicSearchInput { Sorting = "Email ASC" }));
            }
        });
    }
}

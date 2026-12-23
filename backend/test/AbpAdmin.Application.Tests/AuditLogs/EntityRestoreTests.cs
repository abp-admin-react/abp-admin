using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.AuditLogging;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.AuditLogs;

public abstract class EntityRestoreTests<TStartupModule> : AuditLogTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IAuditLogAppService _auditLogAppService;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IdentityUserManager _userManager;
    private readonly IIdentityUserRepository _userRepository;

    protected EntityRestoreTests()
    {
        _auditLogAppService = GetRequiredService<IAuditLogAppService>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
        _userManager = GetRequiredService<IdentityUserManager>();
        _userRepository = GetRequiredService<IIdentityUserRepository>();
    }

    [Fact]
    public async Task Restore_Should_Write_Original_Values_Back()
    {
        var user = await CreateTestUserAsync();
        const string originalName = "AliceRestore";
        const string changedName = "BobBroken";
        const string originalSurname = "Wang";
        const string changedSurname = "Li";

        var change = await CreateEntityChangeForUserAsync(
            user, EntityChangeType.Updated,
            new Dictionary<string, (object? original, object current)>
            {
                ["Name"] = (originalName, changedName),
                ["Surname"] = (originalSurname, changedSurname),
                ["IsExternal"] = (true, false),
            });

        await WithUnitOfWorkAsync(async () =>
        {
            var tracked = await _userRepository.FindAsync(user.Id);
            tracked!.Name = changedName;
            tracked.Surname = changedSurname;
            tracked.IsExternal = false;
            await _userRepository.UpdateAsync(tracked);
        });

        var result = await _auditLogAppService.RestoreEntityChangeAsync(new RestoreEntityChangeInput
        {
            EntityChangeId = change.Id,
            EntityId = user.Id.ToString(),
            EntityTypeFullName = "Volo.Abp.Identity.IdentityUser"
        });

        result.RestoredProperties.ShouldBe(new[] { "Name", "Surname", "IsExternal" }, ignoreOrder: true);
        result.SkippedProperties.ShouldBeEmpty();

        await WithUnitOfWorkAsync(async () =>
        {
            var reloaded = await _userRepository.FindAsync(user.Id);
            reloaded!.Name.ShouldBe(originalName);
            reloaded.Surname.ShouldBe(originalSurname);
            reloaded.IsExternal.ShouldBe(true);
        });
    }

    [Fact]
    public async Task Restore_Should_Skip_Unresolvable_Properties_Without_Breaking_Others()
    {
        var user = await CreateTestUserAsync();

        var change = await CreateEntityChangeForUserAsync(
            user, EntityChangeType.Updated,
            new Dictionary<string, (object? original, object current)>
            {
                ["Name"] = ("AliceSkip", "BobSkip"),
                ["GhostProperty"] = ("x", "y"),
            });

        await WithUnitOfWorkAsync(async () =>
        {
            var tracked = await _userRepository.FindAsync(user.Id);
            tracked!.Name = "BobSkip";
            await _userRepository.UpdateAsync(tracked);
        });

        var result = await _auditLogAppService.RestoreEntityChangeAsync(new RestoreEntityChangeInput
        {
            EntityChangeId = change.Id,
            EntityId = user.Id.ToString(),
            EntityTypeFullName = "Volo.Abp.Identity.IdentityUser"
        });

        result.RestoredProperties.ShouldBe(new[] { "Name" });
        var skipped = result.SkippedProperties.ShouldHaveSingleItem();
        skipped.PropertyName.ShouldBe("GhostProperty");
        skipped.Reason.ShouldNotBeNullOrEmpty();

        await WithUnitOfWorkAsync(async () =>
        {
            var reloaded = await _userRepository.FindAsync(user.Id);
            reloaded!.Name.ShouldBe("AliceSkip");
        });
    }

    [Fact]
    public async Task Restore_Should_Reject_Non_Updated_Change()
    {
        var user = await CreateTestUserAsync();

        var change = await CreateEntityChangeForUserAsync(
            user, EntityChangeType.Created,
            new Dictionary<string, (object? original, object current)>
            {
                ["Name"] = (null, "BobCreated")
            });

        var exception = await Should.ThrowAsync<UserFriendlyException>(() =>
            _auditLogAppService.RestoreEntityChangeAsync(new RestoreEntityChangeInput
            {
                EntityChangeId = change.Id,
                EntityId = user.Id.ToString(),
                EntityTypeFullName = "Volo.Abp.Identity.IdentityUser"
            }));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.EntityRestore.OnlyUpdated);
    }

    [Fact]
    public async Task Restore_Should_Reject_Change_From_Another_Entity()
    {
        var user = await CreateTestUserAsync();

        var change = await CreateEntityChangeForUserAsync(
            user, EntityChangeType.Updated,
            new Dictionary<string, (object? original, object current)>
            {
                ["Name"] = ("a", "b")
            });

        var exception = await Should.ThrowAsync<UserFriendlyException>(() =>
            _auditLogAppService.RestoreEntityChangeAsync(new RestoreEntityChangeInput
            {
                EntityChangeId = change.Id,
                EntityId = Guid.NewGuid().ToString(),
                EntityTypeFullName = "Volo.Abp.Identity.IdentityUser"
            }));
        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.EntityChange.EntityMismatch);
    }

    [Fact]
    public async Task Restore_Should_Reject_Entity_Type_Outside_Whitelist()
    {
        var exception = await Should.ThrowAsync<UserFriendlyException>(() =>
            _auditLogAppService.RestoreEntityChangeAsync(new RestoreEntityChangeInput
            {
                EntityChangeId = Guid.NewGuid(),
                EntityId = Guid.NewGuid().ToString(),
                EntityTypeFullName = "Volo.Abp.Identity.IdentityClaimType"
            }));
        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.EntityRestore.EntityTypeNotAllowed);
    }

    [Fact]
    public async Task Restore_Should_Not_Write_Redacted_Values_Into_Sensitive_Properties()
    {
        var user = await CreateTestUserAsync();
        const string currentStamp = "stamp-after-change";

        var change = await CreateEntityChangeForUserAsync(
            user, EntityChangeType.Updated,
            new Dictionary<string, (object? original, object current)>
            {
                ["SecurityStamp"] = ("[REDACTED]", currentStamp),
                ["Name"] = ("AliceRedact", "BobRedact"),
            });

        await WithUnitOfWorkAsync(async () =>
        {
            var tracked = await _userRepository.FindAsync(user.Id);
            tracked!.Name = "BobRedact";
            await _userRepository.UpdateAsync(tracked);
        });

        var result = await _auditLogAppService.RestoreEntityChangeAsync(new RestoreEntityChangeInput
        {
            EntityChangeId = change.Id,
            EntityId = user.Id.ToString(),
            EntityTypeFullName = "Volo.Abp.Identity.IdentityUser"
        });

        result.RestoredProperties.ShouldBe(new[] { "Name" });
        var skipped = result.SkippedProperties.ShouldHaveSingleItem();
        skipped.PropertyName.ShouldBe("SecurityStamp");

        await WithUnitOfWorkAsync(async () =>
        {
            var reloaded = await _userRepository.FindAsync(user.Id);
            reloaded!.Name.ShouldBe("AliceRedact");
        });
    }

    [Fact]
    public async Task Restore_Then_Restore_Again_Should_Roll_Forward()
    {
        var user = await CreateTestUserAsync();

        var change = await CreateEntityChangeForUserAsync(
            user, EntityChangeType.Updated,
            new Dictionary<string, (object? original, object current)>
            {
                ["Name"] = ("AliceForward", "BobForward"),
            });

        await WithUnitOfWorkAsync(async () =>
        {
            var tracked = await _userRepository.FindAsync(user.Id);
            tracked!.Name = "BobForward";
            await _userRepository.UpdateAsync(tracked);
        });

        await _auditLogAppService.RestoreEntityChangeAsync(new RestoreEntityChangeInput
        {
            EntityChangeId = change.Id,
            EntityId = user.Id.ToString(),
            EntityTypeFullName = "Volo.Abp.Identity.IdentityUser"
        });

        var history = await _auditLogAppService.GetEntityChangeHistoryAsync(new GetEntityChangeHistoryInput
        {
            EntityTypeFullName = "Volo.Abp.Identity.IdentityUser",
            EntityId = user.Id.ToString(),
            MaxResultCount = 5,
        });
        var forwardChange = history.Items.FirstOrDefault(x => x.Id != change.Id && x.ChangeType == (byte)EntityChangeType.Updated);
        forwardChange.ShouldNotBeNull("回滚应生成一条新的 Updated 变更记录");
        forwardChange.PropertyChanges.ShouldContain(p => p.PropertyName == "Name");

        await _auditLogAppService.RestoreEntityChangeAsync(new RestoreEntityChangeInput
        {
            EntityChangeId = forwardChange.Id,
            EntityId = user.Id.ToString(),
            EntityTypeFullName = "Volo.Abp.Identity.IdentityUser"
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var reloaded = await _userRepository.FindAsync(user.Id);
            reloaded!.Name.ShouldBe("BobForward");
        });
    }

    [Fact]
    public async Task Restore_Should_Throw_When_Nothing_Restorable()
    {
        var user = await CreateTestUserAsync();

        var change = await CreateEntityChangeForUserAsync(
            user, EntityChangeType.Updated,
            new Dictionary<string, (object? original, object current)>
            {
                ["GhostProperty"] = ("x", "y")
            });

        var before = await WithUnitOfWorkAsync(() => _userRepository.FindAsync(user.Id));

        var exception = await Should.ThrowAsync<UserFriendlyException>(() =>
            _auditLogAppService.RestoreEntityChangeAsync(new RestoreEntityChangeInput
            {
                EntityChangeId = change.Id,
                EntityId = user.Id.ToString(),
                EntityTypeFullName = "Volo.Abp.Identity.IdentityUser"
            }));

        exception.Message.ShouldNotBeNullOrEmpty();
        await WithUnitOfWorkAsync(async () =>
        {
            var after = await _userRepository.FindAsync(user.Id);
            after!.Name.ShouldBe(before!.Name);
        });
    }

    private async Task<IdentityUser> CreateTestUserAsync()
    {
        var userId = _guidGenerator.Create();
        var userName = $"restore_{userId:N}";
        var user = new IdentityUser(userId, userName, $"{userName}@abpadmin.test");
        user.Name = "AliceRestore";

        (await _userManager.CreateAsync(user)).Succeeded.ShouldBeTrue();
        return user;
    }

    private async Task<EntityChange> CreateEntityChangeForUserAsync(
        IdentityUser user,
        EntityChangeType changeType,
        Dictionary<string, (object? Original, object Current)> propertyValues)
    {
        var auditLogId = _guidGenerator.Create();
        var changeInfo = new EntityChangeInfo
        {
            ChangeTime = DateTime.UtcNow,
            ChangeType = changeType,
            EntityId = user.Id.ToString(),
            EntityTypeFullName = "Volo.Abp.Identity.IdentityUser",
            PropertyChanges = propertyValues.Select(kv => new EntityPropertyChangeInfo
            {
                PropertyName = kv.Key,
                PropertyTypeFullName = (kv.Value.Original ?? kv.Value.Current).GetType().FullName!,
                OriginalValue = kv.Value.Original == null ? null : JsonSerializer.Serialize(kv.Value.Original),
                NewValue = JsonSerializer.Serialize(kv.Value.Current)
            }).ToList()
        };
        var change = new EntityChange(_guidGenerator, auditLogId, changeInfo, tenantId: null);

        await CreateAuditLogAsync(
            DateTime.UtcNow,
            $"restore-test/{auditLogId:N}",
            entityChanges: new List<EntityChange> { change });

        return change;
    }
}

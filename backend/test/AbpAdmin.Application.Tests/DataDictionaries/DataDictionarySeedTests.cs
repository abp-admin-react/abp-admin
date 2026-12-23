using System;
using System.Linq;
using System.Threading.Tasks;
using EasyAbp.Abp.DataDictionary;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities.Events.Distributed;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Xunit;

namespace AbpAdmin.DataDictionaries;

public abstract class DataDictionarySeedTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IDataDictionaryRepository _dictionaryRepository;
    private readonly IRepository<DataDictionaryItemMeta, Guid> _metaRepository;
    private readonly EnumDataDictionarySyncDataSeedContributor _syncContributor;
    private readonly DataDictionaryDataSeedContributor _handWrittenContributor;
    private readonly ICurrentTenant _currentTenant;
    private readonly IDistributedEventBus _distributedEventBus;

    protected DataDictionarySeedTests()
    {
        _dictionaryRepository = GetRequiredService<IDataDictionaryRepository>();
        _metaRepository = GetRequiredService<IRepository<DataDictionaryItemMeta, Guid>>();
        _syncContributor = GetRequiredService<EnumDataDictionarySyncDataSeedContributor>();
        _handWrittenContributor = GetRequiredService<DataDictionaryDataSeedContributor>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _distributedEventBus = GetRequiredService<IDistributedEventBus>();
    }

    [Fact]
    public async Task Should_Seed_Initial_Dictionaries_As_Static()
    {
        var dicts = await WithUnitOfWorkAsync(() => _dictionaryRepository.GetListAsync(includeDetails: true));

        dicts.Count.ShouldBe(12);
        dicts.ShouldNotContain(d => d.Code == "PostStatus");
        dicts.ShouldAllBe(d => d.IsStatic);

        foreach (var code in AbpAdminDictionaryCodes.All)
        {
            dicts.ShouldContain(d => d.Code == code, $"缺少手写字典 {code}");
        }

        var activation = dicts.Single(d => d.Code == "TenantActivationState");
        activation.Items.Count.ShouldBe(3);
        activation.Items.ShouldAllBe(i => i.IsStatic);
        activation.Items.Single(i => i.Code == "0").DisplayText.ShouldBe("激活");
        activation.Items.Single(i => i.Code == "1").DisplayText.ShouldBe("限时激活");
        activation.Items.Single(i => i.Code == "2").DisplayText.ShouldBe("已停用");
        activation.Items.Single(i => i.Code == "2").Description.ShouldBe("Passive");

        var thumbnail = dicts.Single(d => d.Code == "FileThumbnailState");
        thumbnail.Items.Count.ShouldBe(4);
        thumbnail.Items.Single(i => i.Code == "2").DisplayText.ShouldBe("不支持");

        var purpose = dicts.Single(d => d.Code == "DataScopePurpose");
        purpose.DisplayText.ShouldBe("数据范围用途");
        purpose.Items.Count.ShouldBe(2);
        purpose.Items.ShouldAllBe(i => i.IsStatic);
        purpose.Items.Single(i => i.Code == "0").DisplayText.ShouldBe("业务");
        purpose.Items.Single(i => i.Code == "1").DisplayText.ShouldBe("员工");

        var gender = dicts.Single(d => d.Code == AbpAdminDictionaryCodes.Gender);
        gender.Items.Count.ShouldBe(3);
        gender.Items.Single(i => i.Code == "Male").DisplayText.ShouldBe("男");
    }

    [Fact]
    public async Task Should_Seed_Item_Metas_With_TagType_And_Order()
    {
        var metas = await WithUnitOfWorkAsync(() => _metaRepository.GetListAsync());

        var passive = metas.Single(m => m.DictionaryCode == "TenantActivationState" && m.ItemCode == "2");
        passive.TagType.ShouldBe(DataDictionaryTagTypes.Red);
        passive.Order.ShouldBe(2);

        var pending = metas.Single(m => m.DictionaryCode == "TenantActivationState" && m.ItemCode == "0");
        pending.TagType.ShouldBe(DataDictionaryTagTypes.Green);
        pending.Order.ShouldBe(0);

        var jobSuccess = metas.Single(m => m.DictionaryCode == AbpAdminDictionaryCodes.ScheduledJobResult && m.ItemCode == "true");
        jobSuccess.TagType.ShouldBe(DataDictionaryTagTypes.Success);

        var keys = metas.Select(m => $"{m.DictionaryCode}/{m.ItemCode}/{m.TagType}").ToList();
        keys.ShouldContain("DataScopeType/0/");
        var scopeMeta = metas.Single(m => m.DictionaryCode == "DataScopeType" && m.ItemCode == "0");
        scopeMeta.TagType.ShouldBeNull();
    }

    [Fact]
    public async Task Should_Be_Idempotent_When_Seeded_Twice()
    {
        var before = await SnapshotAsync();

        await RunSeedContributorsAsync(null);

        var after = await SnapshotAsync();
        after.ShouldBe(before);
    }

    [Fact]
    public async Task Should_Not_Reset_User_Customizations_On_Reseed()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var gender = await _dictionaryRepository.FindAsync(d => d.Code == AbpAdminDictionaryCodes.Gender);
            gender!.SetContent("性别（自定义）", null);
            gender.Items.Single(i => i.Code == "Male").SetContent("男性自定义", null);
            await _dictionaryRepository.UpdateAsync(gender);

            var meta = await _metaRepository.FindAsync(m =>
                m.DictionaryCode == AbpAdminDictionaryCodes.Gender && m.ItemCode == "Male");
            meta!.Update(DataDictionaryTagTypes.Purple, 42);
            await _metaRepository.UpdateAsync(meta);
        });

        await RunSeedContributorsAsync(null);

        await WithUnitOfWorkAsync(async () =>
        {
            var gender = await _dictionaryRepository.FindAsync(d => d.Code == AbpAdminDictionaryCodes.Gender);
            gender!.DisplayText.ShouldBe("性别（自定义）");
            gender.Items.Single(i => i.Code == "Male").DisplayText.ShouldBe("男性自定义");

            var meta = await _metaRepository.FindAsync(m =>
                m.DictionaryCode == AbpAdminDictionaryCodes.Gender && m.ItemCode == "Male");
            meta!.TagType.ShouldBe(DataDictionaryTagTypes.Purple);
            meta.Order.ShouldBe(42);
        });
    }

    [Fact]
    public async Task Should_Not_Reset_User_Customizations_On_Enum_Dictionaries()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var activation = await _dictionaryRepository.FindAsync(d => d.Code == "TenantActivationState");
            activation!.SetContent("租户状态（自定义）", null);
            activation.Items.Single(i => i.Code == "1").SetContent("限时激活（自定义）", null);
            await _dictionaryRepository.UpdateAsync(activation);

            var meta = await _metaRepository.FindAsync(m =>
                m.DictionaryCode == "TenantActivationState" && m.ItemCode == "1");
            meta!.Update(DataDictionaryTagTypes.Purple, 42);
            await _metaRepository.UpdateAsync(meta);
        });

        await RunSeedContributorsAsync(null);

        await WithUnitOfWorkAsync(async () =>
        {
            var activation = await _dictionaryRepository.FindAsync(d => d.Code == "TenantActivationState");
            activation!.DisplayText.ShouldBe("租户状态（自定义）");
            activation.Items.Single(i => i.Code == "1").DisplayText.ShouldBe("限时激活（自定义）");

            var meta = await _metaRepository.FindAsync(m =>
                m.DictionaryCode == "TenantActivationState" && m.ItemCode == "1");
            meta!.TagType.ShouldBe(DataDictionaryTagTypes.Purple);
            meta.Order.ShouldBe(42);
        });
    }

    [Fact]
    public async Task Should_Backfill_Missing_Meta_Rows_For_HandWritten_Dictionaries_On_Reseed()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var metas = await _metaRepository.GetListAsync(
                m => m.DictionaryCode == AbpAdminDictionaryCodes.Gender);
            foreach (var meta in metas)
            {
                await _metaRepository.DeleteAsync(meta);
            }
        });

        await RunSeedContributorsAsync(null);

        await WithUnitOfWorkAsync(async () =>
        {
            var gender = await _dictionaryRepository.FindAsync(d => d.Code == AbpAdminDictionaryCodes.Gender);
            var metas = await _metaRepository.GetListAsync(
                m => m.DictionaryCode == AbpAdminDictionaryCodes.Gender);
            metas.Select(m => m.ItemCode).OrderBy(x => x, StringComparer.Ordinal).ToList()
                .ShouldBe(gender!.Items.Select(i => i.Code)
                    .OrderBy(x => x, StringComparer.Ordinal).ToList());
        });
    }

    [Fact]
    public async Task Should_Backfill_Missing_Meta_Rows_For_Existing_Enum_Items_On_Reseed()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var metas = await _metaRepository.GetListAsync(
                m => m.DictionaryCode == "TenantActivationState");
            foreach (var meta in metas)
            {
                await _metaRepository.DeleteAsync(meta);
            }
        });

        await RunSeedContributorsAsync(null);

        await WithUnitOfWorkAsync(async () =>
        {
            var activation = await _dictionaryRepository.FindAsync(d => d.Code == "TenantActivationState");
            activation!.Items.Count.ShouldBeGreaterThan(0);

            var metas = await _metaRepository.GetListAsync(
                m => m.DictionaryCode == "TenantActivationState");
            metas.Select(m => m.ItemCode).OrderBy(x => x, StringComparer.Ordinal).ToList()
                .ShouldBe(activation.Items.Select(i => i.Code)
                    .OrderBy(x => x, StringComparer.Ordinal).ToList());
        });
    }

    [Fact]
    public async Task Should_Clean_Removed_Items_Orphan_Dictionaries_And_Orphan_Metas()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var activation = await _dictionaryRepository.FindAsync(d => d.Code == "TenantActivationState");
            activation!.AddOrUpdateItem("99", "已删除成员", "RemovedMember", isStatic: true);
            await _dictionaryRepository.UpdateAsync(activation);

            await _dictionaryRepository.InsertAsync(new DataDictionary(
                Guid.NewGuid(), null, "RemovedEnum", "已删除枚举", "AbpAdmin.Gone.RemovedEnum",
                [], isStatic: true));

            await _metaRepository.InsertAsync(new DataDictionaryItemMeta(
                Guid.NewGuid(), null, "TenantActivationState", "99", DataDictionaryTagTypes.Default, 99));
            await _metaRepository.InsertAsync(new DataDictionaryItemMeta(
                Guid.NewGuid(), null, "NoSuchDictionary", "0", DataDictionaryTagTypes.Default, 0));
            var manual = new DataDictionary(
                Guid.NewGuid(), null, "ManualDict", "手工字典", null,
                [], isStatic: false);
            manual.AddOrUpdateItem("A", "手工项", null, isStatic: false);
            await _dictionaryRepository.InsertAsync(manual);
            await _metaRepository.InsertAsync(new DataDictionaryItemMeta(
                Guid.NewGuid(), null, "ManualDict", "A", DataDictionaryTagTypes.Blue, 0));
        });

        await RunSeedContributorsAsync(null);

        await WithUnitOfWorkAsync(async () =>
        {
            var activation = await _dictionaryRepository.FindAsync(d => d.Code == "TenantActivationState");
            activation!.Items.Count.ShouldBe(3);
            activation.Items.ShouldNotContain(i => i.Code == "99");

            (await _dictionaryRepository.FindAsync(d => d.Code == "RemovedEnum")).ShouldBeNull();

            var metas = await _metaRepository.GetListAsync();
            metas.ShouldNotContain(m => m.ItemCode == "99" && m.DictionaryCode == "TenantActivationState");
            metas.ShouldNotContain(m => m.DictionaryCode == "NoSuchDictionary");
            metas.ShouldContain(m => m.DictionaryCode == "ManualDict" && m.ItemCode == "A");

            var manual = await _dictionaryRepository.FindAsync(d => d.Code == "ManualDict");
            manual!.Items.Count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task Should_Seed_Per_Tenant_Without_Touching_Host()    {
        var tenantId = Guid.NewGuid();

        var hostCount = await WithUnitOfWorkAsync(() => _dictionaryRepository.GetCountAsync());

        using (_currentTenant.Change(tenantId))
        {
            await RunSeedContributorsAsync(tenantId);

            var tenantDicts = await WithUnitOfWorkAsync(() => _dictionaryRepository.GetListAsync(includeDetails: true));
            tenantDicts.Count.ShouldBe(12);
            tenantDicts.ShouldContain(d => d.Code == "DataScopePurpose");
            tenantDicts.ShouldAllBe(d => d.TenantId == tenantId);
        }

        var hostCountAfter = await WithUnitOfWorkAsync(() => _dictionaryRepository.GetCountAsync());
        hostCountAfter.ShouldBe(hostCount);

        Guid hostActivationId, tenantActivationId;
        hostActivationId = await WithUnitOfWorkAsync(async () =>
            (await _dictionaryRepository.FindAsync(d => d.Code == "TenantActivationState"))!.Id);
        using (_currentTenant.Change(tenantId))
        {
            tenantActivationId = await WithUnitOfWorkAsync(async () =>
                (await _dictionaryRepository.FindAsync(d => d.Code == "TenantActivationState"))!.Id);
        }
        tenantActivationId.ShouldNotBe(hostActivationId);
    }

    [Fact]
    public async Task Should_Seed_When_Tenant_Created_Event_Published()
    {
        var tenantId = Guid.NewGuid();

        await _distributedEventBus.PublishAsync(
            new EntityCreatedEto<TenantEto>(new TenantEto { Id = tenantId, Name = "event-tenant" }));

        using (_currentTenant.Change(tenantId))
        {
            var dicts = await WithUnitOfWorkAsync(() => _dictionaryRepository.GetListAsync());
            dicts.Count.ShouldBe(12);
            dicts.ShouldContain(d => d.Code == "DataScopePurpose");
            dicts.ShouldAllBe(d => d.TenantId == tenantId);
        }
    }

    private async Task RunSeedContributorsAsync(Guid? tenantId)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _handWrittenContributor.SeedAsync(new DataSeedContext(tenantId));
            await _syncContributor.SeedAsync(new DataSeedContext(tenantId));
        });
    }

    private async Task<string> SnapshotAsync()
    {
        return await WithUnitOfWorkAsync(async () =>
        {
            var dicts = (await _dictionaryRepository.GetListAsync(includeDetails: true))
                .OrderBy(d => d.Code)
                .Select(d => $"{d.Id}|{d.Code}|{d.DisplayText}|{d.Description}|{d.IsStatic}|" +
                             string.Join(",", d.Items.OrderBy(i => i.Code).Select(i => $"{i.Code}:{i.DisplayText}:{i.Description}:{i.IsStatic}")))
                .ToList();
            var metas = (await _metaRepository.GetListAsync())
                .OrderBy(m => m.DictionaryCode).ThenBy(m => m.ItemCode)
                .Select(m => $"{m.DictionaryCode}|{m.ItemCode}|{m.TagType}|{m.Order}")
                .ToList();
            return string.Join("\n", dicts) + "\n==META==\n" + string.Join("\n", metas);
        });
    }
}

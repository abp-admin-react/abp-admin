using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EasyAbp.Abp.DataDictionary;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.DataDictionaries;

public abstract class DataDictionaryViewAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IDataDictionaryViewAppService _viewAppService;
    private readonly IDataDictionaryManager _dictionaryManager;
    private readonly IRepository<DataDictionaryItemMeta, Guid> _metaRepository;
    private readonly IGuidGenerator _guidGenerator;

    protected DataDictionaryViewAppServiceTests()
    {
        _viewAppService = GetRequiredService<IDataDictionaryViewAppService>();
        _dictionaryManager = GetRequiredService<IDataDictionaryManager>();
        _metaRepository = GetRequiredService<IRepository<DataDictionaryItemMeta, Guid>>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
    }

    [Fact]
    public async Task GetAsync_Should_Return_Merged_Items_With_IsStatic_And_TagType()
    {
        var view = await _viewAppService.GetAsync("TenantActivationState");

        view.ShouldNotBeNull();
        view!.Code.ShouldBe("TenantActivationState");
        view.IsStatic.ShouldBeTrue();
        view.Items.Count.ShouldBe(3);

        var passive = view.Items.Single(i => i.Code == "2");
        passive.IsStatic.ShouldBeTrue();
        passive.TagType.ShouldBe(DataDictionaryTagTypes.Red);
        passive.DisplayText.ShouldBe("已停用");

        view.Items.Select(i => i.Code).ShouldBe(["0", "1", "2"]);
    }

    [Fact]
    public async Task GetAsync_Should_Return_Null_For_Unknown_Code()
    {
        (await _viewAppService.GetAsync("NoSuchDictionary")).ShouldBeNull();
    }

    [Fact]
    public async Task GetListAsync_Should_Return_Paged_List_Sorted_By_Code()
    {
        var page = await _viewAppService.GetListAsync(new PagedResultRequestDto
        {
            SkipCount = 0,
            MaxResultCount = 5
        });

        page.TotalCount.ShouldBe(12);
        page.Items.Count.ShouldBe(5);
        page.Items.ShouldAllBe(i => i.Id != Guid.Empty);
        page.Items.Select(i => i.Code).ShouldBe(
            page.Items.Select(i => i.Code).OrderBy(x => x, StringComparer.Ordinal).ToList());

        var secondPage = await _viewAppService.GetListAsync(new PagedResultRequestDto
        {
            SkipCount = 5,
            MaxResultCount = 100
        });
        secondPage.Items.Count.ShouldBe(7);
        page.Items.Concat(secondPage.Items).Count(x => x.Code == "DataScopePurpose").ShouldBe(1);
        secondPage.Items.Select(i => i.Code).ShouldNotContain(page.Items.Select(i => i.Code).First());
    }

    [Fact]
    public async Task CreateAsync_Should_Create_NonStatic_Dictionary()
    {
        var view = await _viewAppService.CreateAsync(new CreateDataDictionaryInput
        {
            Code = "CreatedDict",
            DisplayText = "新建字典",
            Description = "created by test"
        });

        view.IsStatic.ShouldBeFalse();
        view.Code.ShouldBe("CreatedDict");
        view.Items.ShouldBeEmpty();

        (await _viewAppService.GetAsync("CreatedDict")).ShouldNotBeNull();
    }

    [Fact]
    public async Task CreateAsync_Should_Reject_Duplicate_Code()
    {
        var exception = await Should.ThrowAsync<BusinessException>(() =>
            _viewAppService.CreateAsync(new CreateDataDictionaryInput
            {
                Code = AbpAdminDictionaryCodes.Gender,
                DisplayText = "重复编码"
            }));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.DataDictionaries.DictionaryCodeAlreadyExists);
    }

    [Fact]
    public async Task DeleteAsync_Should_Reject_Static_Dictionary()
    {
        var exception = await Should.ThrowAsync<BusinessException>(() =>
            _viewAppService.DeleteAsync(AbpAdminDictionaryCodes.Gender));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.DataDictionaries.StaticStructureLocked);

        (await _viewAppService.GetAsync(AbpAdminDictionaryCodes.Gender)).ShouldNotBeNull();
    }

    [Fact]
    public async Task DeleteAsync_Should_Remove_NonStatic_Dictionary_And_Meta_Rows()
    {
        var dict = new DataDictionary(
            _guidGenerator.Create(), null, "DeleteMetaDict", "待删字典", null,
            new List<DataDictionaryItem>(), isStatic: false);
        dict.AddOrUpdateItem("A", "甲", null, isStatic: false);
        await _dictionaryManager.CreateAsync(dict);

        await _metaRepository.InsertAsync(new DataDictionaryItemMeta(
            _guidGenerator.Create(), null, "DeleteMetaDict", "A", DataDictionaryTagTypes.Cyan, 0));

        await _viewAppService.DeleteAsync("DeleteMetaDict");

        (await _viewAppService.GetAsync("DeleteMetaDict")).ShouldBeNull();
        (await _metaRepository.GetListAsync(x => x.DictionaryCode == "DeleteMetaDict")).ShouldBeEmpty();
    }

    [Fact]
    public async Task SaveItemsAsync_Should_Save_Texts_And_Meta_In_One_Call()
    {
        var view = (await _viewAppService.GetAsync(AbpAdminDictionaryCodes.Gender))!;

        await _viewAppService.SaveItemsAsync(AbpAdminDictionaryCodes.Gender, new SaveDataDictionaryItemsInput
        {
            DisplayText = view.DisplayText,
            Description = view.Description,
            Items = view.Items.Select(i => new SaveDataDictionaryItemInput
            {
                Code = i.Code,
                DisplayText = i.Code == "Male" ? "男性（原子保存改）" : i.DisplayText,
                Description = i.Description,
                TagType = i.Code == "Male" ? DataDictionaryTagTypes.Blue : i.TagType,
            }).ToList()
        });

        var after = (await _viewAppService.GetAsync(AbpAdminDictionaryCodes.Gender))!;
        var male = after.Items.Single(i => i.Code == "Male");
        male.DisplayText.ShouldBe("男性（原子保存改）");
        male.TagType.ShouldBe(DataDictionaryTagTypes.Blue);
        male.IsStatic.ShouldBeTrue();
    }

    [Fact]
    public async Task SaveItemsAsync_Should_Reject_Structure_Change_On_Static_Dictionary()
    {
        var view = (await _viewAppService.GetAsync(AbpAdminDictionaryCodes.Gender))!;

        await Should.ThrowAsync<BusinessException>(() =>
            _viewAppService.SaveItemsAsync(AbpAdminDictionaryCodes.Gender, new SaveDataDictionaryItemsInput
            {
                DisplayText = view.DisplayText,
                Description = view.Description,
                Items = view.Items.Take(2).Select(i => new SaveDataDictionaryItemInput
                {
                    Code = i.Code,
                    DisplayText = i.DisplayText,
                    Description = i.Description,
                }).ToList()
            }));

        var after = (await _viewAppService.GetAsync(AbpAdminDictionaryCodes.Gender))!;
        after.Items.Select(i => i.Code).ShouldBe(view.Items.Select(i => i.Code).ToList());
    }

    [Fact]
    public async Task SaveItemsAsync_Should_Reject_Adding_Or_Renaming_Items_On_Static_Dictionary()
    {
        var view = (await _viewAppService.GetAsync(AbpAdminDictionaryCodes.Gender))!;

        static SaveDataDictionaryItemInput Item(string code) => new() { Code = code, DisplayText = code };

        await Should.ThrowAsync<BusinessException>(() =>
            _viewAppService.SaveItemsAsync(AbpAdminDictionaryCodes.Gender, new SaveDataDictionaryItemsInput
            {
                DisplayText = view.DisplayText,
                Items = view.Items.Select(i => Item(i.Code)).Append(Item("Extra")).ToList(),
            }));

        await Should.ThrowAsync<BusinessException>(() =>
            _viewAppService.SaveItemsAsync(AbpAdminDictionaryCodes.Gender, new SaveDataDictionaryItemsInput
            {
                DisplayText = view.DisplayText,
                Items = view.Items
                    .Select(i => Item(i.Code == "Male" ? "Male2" : i.Code))
                    .ToList(),
            }));
    }

    [Fact]
    public async Task SaveItemsAsync_Should_Reject_Duplicate_Codes()
    {
        await Should.ThrowAsync<BusinessException>(() =>
            _viewAppService.SaveItemsAsync(AbpAdminDictionaryCodes.Gender, new SaveDataDictionaryItemsInput
            {
                DisplayText = "性别",
                Items =
                [
                    new SaveDataDictionaryItemInput { Code = "Male", DisplayText = "男" },
                    new SaveDataDictionaryItemInput { Code = "Male", DisplayText = "男2" },
                ]
            }));
    }

    [Fact]
    public async Task SaveItemsAsync_Should_Reject_Invalid_TagType()
    {
        var view = (await _viewAppService.GetAsync(AbpAdminDictionaryCodes.Gender))!;

        await Should.ThrowAsync<BusinessException>(() =>
            _viewAppService.SaveItemsAsync(AbpAdminDictionaryCodes.Gender, new SaveDataDictionaryItemsInput
            {
                DisplayText = view.DisplayText,
                Description = view.Description,
                Items = view.Items.Select(i => new SaveDataDictionaryItemInput
                {
                    Code = i.Code,
                    DisplayText = i.DisplayText,
                    Description = i.Description,
                    TagType = i.Code == "Male" ? "not-a-color" : i.TagType,
                }).ToList()
            }));

        var after = (await _viewAppService.GetAsync(AbpAdminDictionaryCodes.Gender))!;
        after.DisplayText.ShouldBe(view.DisplayText);
    }

    [Fact]
    public async Task SaveItemsAsync_Should_Reject_Unknown_Dictionary()
    {
        await Should.ThrowAsync<BusinessException>(() =>
            _viewAppService.SaveItemsAsync("NoSuchDictionary", new SaveDataDictionaryItemsInput
            {
                DisplayText = "不存在的字典",
                Items = [new SaveDataDictionaryItemInput { Code = "A", DisplayText = "甲" }],
            }));
    }

    [Fact]
    public async Task SaveItemsAsync_Should_Write_Order_By_Array_Position()
    {
        await _viewAppService.SaveItemsAsync(AbpAdminDictionaryCodes.Gender, new SaveDataDictionaryItemsInput
        {
            DisplayText = "性别",
            Items =
            [
                new SaveDataDictionaryItemInput { Code = "Female", DisplayText = "女" },
                new SaveDataDictionaryItemInput { Code = "Male", DisplayText = "男" },
                new SaveDataDictionaryItemInput { Code = "Unknown", DisplayText = "未知" },
            ]
        });

        var view = (await _viewAppService.GetAsync(AbpAdminDictionaryCodes.Gender))!;
        view.Items.Select(i => i.Code).ShouldBe(["Female", "Male", "Unknown"]);
        view.Items.Single(i => i.Code == "Female").Order.ShouldBe(0);
        view.Items.Single(i => i.Code == "Male").Order.ShouldBe(1);
        view.Items.Single(i => i.Code == "Unknown").Order.ShouldBe(2);
    }

    [Fact]
    public async Task SaveItemsAsync_Should_Replace_Items_And_Clean_Orphan_Metas_On_NonStatic_Dictionary()
    {
        var dict = new DataDictionary(
            _guidGenerator.Create(), null, "TestSaveDict", "原子保存测试字典", "desc",
            new List<DataDictionaryItem>(), isStatic: false);
        dict.AddOrUpdateItem("A", "甲", null, isStatic: false);
        dict.AddOrUpdateItem("B", "乙", null, isStatic: false);
        await _dictionaryManager.CreateAsync(dict);

        await _metaRepository.InsertAsync(new DataDictionaryItemMeta(
            _guidGenerator.Create(), null, "TestSaveDict", "A", DataDictionaryTagTypes.Cyan, 0));

        await _viewAppService.SaveItemsAsync("TestSaveDict", new SaveDataDictionaryItemsInput
        {
            DisplayText = "原子保存测试字典",
            Description = "desc",
            Items = [new SaveDataDictionaryItemInput { Code = "B", DisplayText = "乙（改）" }]
        });

        var after = (await _viewAppService.GetAsync("TestSaveDict"))!;
        after.Items.Select(i => i.Code).ShouldBe(["B"]);
        after.Items.Single().TagType.ShouldBeNull();

        var metas = await _metaRepository.GetListAsync(x => x.DictionaryCode == "TestSaveDict");
        metas.Any(m => m.ItemCode == "A").ShouldBeFalse();
    }
}

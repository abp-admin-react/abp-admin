using System;
using System.Collections.Generic;
using System.ComponentModel;
using AbpAdmin.DataDictionaries;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace AbpAdmin.Domain.Tests.DataDictionaries
{
    public class EnumDictionarySyncPlanBuilderTests
    {
        [Fact]
        public void Should_Skip_Public_Enum_Without_Enum_Suffix_With_Warning()
        {
            var warnings = new List<string>();

            var plans = EnumDictionarySyncPlanBuilder.BuildPlans(
                [typeof(PlainState)], warnings.Add);

            plans.ShouldBeEmpty();
            warnings.Count.ShouldBe(1);
            warnings[0].ShouldContain(typeof(PlainState).FullName!);
        }

        [Fact]
        public void Should_Throw_On_Duplicate_Dictionary_Code()
        {
            Should.Throw<AbpException>(() =>
                EnumDictionarySyncPlanBuilder.BuildPlans(
                    [typeof(DuplicateEnum), typeof(Ns2.DuplicateEnum)], _ => { }));
        }

        [Fact]
        public void Should_Build_Plan_From_Description_And_DictionaryTag()
        {
            var plans = EnumDictionarySyncPlanBuilder.BuildPlans([typeof(SampleStateEnum)], _ => { });

            var plan = plans.ShouldHaveSingleItem();
            plan.DictionaryCode.ShouldBe("SampleState");
            plan.DictionaryDisplayText.ShouldBe("示例状态");
            plan.Items.Count.ShouldBe(3);

            plan.Items[0].Code.ShouldBe("0");
            plan.Items[0].DisplayText.ShouldBe("待处理");
            plan.Items[0].Description.ShouldBe("Pending");
            plan.Items[0].TagType.ShouldBe(DataDictionaryTagTypes.Processing);
            plan.Items[0].Order.ShouldBe(0);

            plan.Items[1].Code.ShouldBe("1");
            plan.Items[1].Order.ShouldBe(1);

            plan.Items[2].Code.ShouldBe("10");
        }

        [Fact]
        public void Should_Fallback_To_Member_Name_When_Description_Missing()
        {
            var warnings = new List<string>();

            var plans = EnumDictionarySyncPlanBuilder.BuildPlans([typeof(NoDescriptionEnum)], warnings.Add);

            var plan = plans.ShouldHaveSingleItem();
            plan.Items[0].DisplayText.ShouldBe("Alpha");
            warnings.ShouldContain(w => w.Contains(nameof(NoDescriptionEnum.Alpha)));
        }

        [Fact]
        public void Should_Truncate_Long_Description_With_Warning()
        {
            var warnings = new List<string>();

            var plans = EnumDictionarySyncPlanBuilder.BuildPlans([typeof(LongTextEnum)], warnings.Add);

            plans[0].Items[0].DisplayText.Length.ShouldBe(64);
            warnings.ShouldContain(w => w.Contains("截断"));
        }

        [Fact]
        public void Should_Ignore_Invalid_TagType_With_Warning()
        {
            var warnings = new List<string>();

            var plans = EnumDictionarySyncPlanBuilder.BuildPlans([typeof(BadTagEnum)], warnings.Add);

            plans[0].Items[0].TagType.ShouldBeNull();
            warnings.ShouldContain(w => w.Contains("DictionaryTag"));
        }

        [Fact]
        public void Stable_Id_Should_Differ_Per_Tenant_And_Be_Deterministic()
        {
            var tenantId = Guid.NewGuid();

            EnumDictionarySyncPlanBuilder.CreateStableDictionaryId(null, "A.B")
                .ShouldBe(EnumDictionarySyncPlanBuilder.CreateStableDictionaryId(null, "A.B"));
            EnumDictionarySyncPlanBuilder.CreateStableDictionaryId(tenantId, "A.B")
                .ShouldBe(EnumDictionarySyncPlanBuilder.CreateStableDictionaryId(tenantId, "A.B"));

            EnumDictionarySyncPlanBuilder.CreateStableDictionaryId(null, "A.B")
                .ShouldNotBe(EnumDictionarySyncPlanBuilder.CreateStableDictionaryId(tenantId, "A.B"));
        }
    }

    public enum PlainState
    {
        On = 0,
        Off = 1
    }

    [Description("示例状态")]
    public enum SampleStateEnum : byte
    {
        [Description("待处理")]
        [DictionaryTag(DataDictionaryTagTypes.Processing)]
        Pending = 0,

        [Description("完成")]
        [DictionaryTag(DataDictionaryTagTypes.Success)]
        Done = 1,

        [Description("其他")]
        Other = 10
    }

    public enum NoDescriptionEnum
    {
        Alpha = 0
    }

    public enum LongTextEnum
    {
        [Description("这是一个非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常非常长的描述文本")]
        Long = 0
    }

    public enum BadTagEnum
    {
        [Description("坏标签")]
        [DictionaryTag("not-a-real-tag-type")]
        Bad = 0
    }

    public enum DuplicateEnum
    {
        B = 0
    }

    namespace Ns2
    {
        public enum DuplicateEnum
        {
            A = 0
        }
    }
}

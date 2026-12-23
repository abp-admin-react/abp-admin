using System;
using Shouldly;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Domains;

public class EfCoreLegacySchemaBaselinerDecideTests
{
    [Fact]
    public void History_Recorded_Always_Skips_Even_If_Sentinel_Missing()
    {
        EfCoreLegacySchemaBaseliner.Decide(initialRecorded: true, sentinelExists: true)
            .ShouldBe(BaselineDecision.SkipAlreadyRecorded);
        EfCoreLegacySchemaBaseliner.Decide(initialRecorded: true, sentinelExists: false)
            .ShouldBe(BaselineDecision.SkipAlreadyRecorded);
    }

    [Fact]
    public void Fresh_Database_No_Sentinel_No_Stamp()
    {
        EfCoreLegacySchemaBaseliner.Decide(initialRecorded: false, sentinelExists: false)
            .ShouldBe(BaselineDecision.FreshDatabase);
    }

    [Fact]
    public void Legacy_Database_Sentinel_Without_History_Stamps()
    {
        EfCoreLegacySchemaBaseliner.Decide(initialRecorded: false, sentinelExists: true)
            .ShouldBe(BaselineDecision.StampBaseline);
    }

    [Fact]
    public void Decision_Covers_All_Four_Combinations()
    {
        EfCoreLegacySchemaBaseliner.Decide(true, true)
            .ShouldBe(BaselineDecision.SkipAlreadyRecorded);
        EfCoreLegacySchemaBaseliner.Decide(false, true)
            .ShouldBe(BaselineDecision.StampBaseline);
        EfCoreLegacySchemaBaseliner.Decide(false, false)
            .ShouldBe(BaselineDecision.FreshDatabase);
        Enum.GetValues<BaselineDecision>().Length.ShouldBe(3);
    }
}

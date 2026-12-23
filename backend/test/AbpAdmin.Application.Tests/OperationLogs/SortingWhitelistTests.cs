using Shouldly;
using Xunit;

namespace AbpAdmin.OperationLogs;

public class SortingWhitelistTests
{
    private static readonly string[] Fields = ["ExecutionTime", "Duration", "Type"];

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ExecutionTime")]
    [InlineData("executionTime DESC")]
    [InlineData("ExecutionTime desc, Type")]
    [InlineData("Duration asc , Type")]
    public void Should_Accept_Valid_Sorting(string? sorting)
    {
        SortingWhitelist.IsValid(sorting, Fields).ShouldBeTrue();
    }

    [Theory]
    [InlineData("ExecutionTime desc; DROP TABLE AbpUsers")]
    [InlineData("new Func(() => 1)")]
    [InlineData("ExecutionTime;Duration")]
    [InlineData("Password")]
    [InlineData("ExecutionTime descending")]
    [InlineData("ExecutionTime desc,,Type")]
    [InlineData("ExecutionTime desc,")]
    [InlineData(" ExecutionTime desc;--")]
    public void Should_Reject_Invalid_Sorting(string sorting)
    {
        SortingWhitelist.IsValid(sorting, Fields).ShouldBeFalse();
    }
}

using System.Collections.Generic;
using Shouldly;
using Xunit;

namespace AbpAdmin.ClientErrors;

public class ClientErrorCodesTests
{
    [Fact]
    public void Base_PublicCodes_Should_Be_Complete()
    {
        var expectedCodes = new HashSet<string>
        {
            ClientErrorCodes.AuthenticationRequired,
            ClientErrorCodes.Forbidden,
            ClientErrorCodes.ValidationFailed,
            ClientErrorCodes.NotFound,
            ClientErrorCodes.RateLimited,
            ClientErrorCodes.Conflict,
            ClientErrorCodes.OperationFailed,
            ClientErrorCodes.Unexpected,
        };

        expectedCodes.Count.ShouldBe(8);

        foreach (var code in expectedCodes)
        {
            code.ShouldStartWith("Client:");
        }
    }

    [Fact]
    public void Base_Code_Kind_Mapping_Should_Be_Consistent()
    {
        ClientErrorKindMapping.Validate();

        ClientErrorKindMapping.GetKind(ClientErrorCodes.AuthenticationRequired)
            .ShouldBe(PublicErrorKind.Authentication);
        ClientErrorKindMapping.GetKind(ClientErrorCodes.Forbidden)
            .ShouldBe(PublicErrorKind.Forbidden);
        ClientErrorKindMapping.GetKind(ClientErrorCodes.ValidationFailed)
            .ShouldBe(PublicErrorKind.Validation);
        ClientErrorKindMapping.GetKind(ClientErrorCodes.NotFound)
            .ShouldBe(PublicErrorKind.NotFound);
        ClientErrorKindMapping.GetKind(ClientErrorCodes.RateLimited)
            .ShouldBe(PublicErrorKind.RateLimited);
        ClientErrorKindMapping.GetKind(ClientErrorCodes.Conflict)
            .ShouldBe(PublicErrorKind.Conflict);
        ClientErrorKindMapping.GetKind(ClientErrorCodes.OperationFailed)
            .ShouldBe(PublicErrorKind.Business);
        ClientErrorKindMapping.GetKind(ClientErrorCodes.Unexpected)
            .ShouldBe(PublicErrorKind.Server);
    }

    [Fact]
    public void Unknown_Code_Should_Default_To_Business()
    {
        ClientErrorKindMapping.GetKind("BizTemplate:Public:ProjectUnavailable")
            .ShouldBe(PublicErrorKind.Business);
    }

    [Fact]
    public void FieldNames_Should_Follow_LowerCamelCase()
    {
        ClientErrorFieldNames.CorrelationId.ShouldBe("correlationId");
        ClientErrorFieldNames.RetryAfterSeconds.ShouldBe("retryAfterSeconds");
        ClientErrorFieldNames.Code.ShouldBe("code");
        ClientErrorFieldNames.Message.ShouldBe("message");
        ClientErrorFieldNames.Details.ShouldBe("details");
        ClientErrorFieldNames.Data.ShouldBe("data");
        ClientErrorFieldNames.ValidationErrors.ShouldBe("validationErrors");
        ClientErrorFieldNames.Members.ShouldBe("members");
    }



    [Fact]
    public void Management_Whitelist_Should_Be_Defined()
    {
        ManagementCompatibilityDataWhitelist.RateLimiting.ApprovedFields
            .ShouldContain(ManagementCompatibilityDataWhitelist.RateLimiting.RetryAfterSeconds);

        ManagementCompatibilityDataWhitelist.ImageProcessingBusy.ApprovedFields.Count
            .ShouldBe(0);

        ManagementCompatibilityDataWhitelist.FileUploadRejection.ApprovedFields
            .ShouldContain(ManagementCompatibilityDataWhitelist.FileUploadRejection.FileName);
        ManagementCompatibilityDataWhitelist.FileUploadRejection.ApprovedFields
            .ShouldContain(ManagementCompatibilityDataWhitelist.FileUploadRejection.Reason);
    }

    [Fact]
    public void ValidationError_Structure_Should_Have_Members_Array()
    {
        var validationError = new ValidationErrorFixture
        {
            Message = "该字段是必需的。",
            Members = ["userName", "email"],
        };

        validationError.Message.ShouldNotBeNullOrEmpty();
        validationError.Members.Count.ShouldBe(2);
        validationError.Members.ShouldContain("userName");

    }



    [Fact]
    public void RetryAfter_Header_Should_Precede_Body()
    {
        RetryAfterResolver.Resolve(headerValue: 30, bodyValue: 25)
            .ShouldBe(30, "header 优先");

        RetryAfterResolver.Resolve(headerValue: null, bodyValue: 25)
            .ShouldBe(25, "header 为 null 时 body 兜底");

        RetryAfterResolver.Resolve(headerValue: null, bodyValue: null)
            .ShouldBeNull("两者都为 null 时返回 null");

        RetryAfterResolver.Resolve(headerValue: -1, bodyValue: 25)
            .ShouldBe(25, "header 无效时 body 兜底");
    }

    [Theory]
    [InlineData(-1, false, "负数应被判定为非法")]
    [InlineData(0, true, "0 是合法值")]
    [InlineData(86400, true, "86400 秒（24小时）是合法值")]
    [InlineData(86401, true, "超过 86400 秒也合法，只是不展示倒计时")]
    public void Invalid_RetryAfter_Should_Be_Discarded(int value, bool isValid, string reason)
    {
        RetryAfterResolver.IsValid(value).ShouldBe(isValid, reason);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(86400, true)]
    [InlineData(86401, false)]
    public void RetryAfter_Countdown_Display_Rules(int seconds, bool shouldShowCountdown)
    {
        RetryAfterResolver.ShouldShowCountdown(seconds).ShouldBe(shouldShowCountdown);
    }
}

public sealed record ValidationErrorFixture
{
    public required string Message { get; init; }
    public required IReadOnlyList<string> Members { get; init; }
}

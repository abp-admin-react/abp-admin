using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Domain.ClientErrors;
using AbpAdmin.Imaging;
using AbpAdmin.Ledger.Integration.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace AbpAdmin.ClientErrors;

public class ClientErrorCompatibilityTests
{
    [RequiresHostDatabaseFact]
    public async Task Manual_Adjustment_Self_Review_Denial_Projects_A_Public_403()
    {
        var app = await HostTestBed.HostTask;
        using var scope = app.Services.CreateScope();
        var projector = scope.ServiceProvider.GetRequiredService<IClientErrorHttpProjector>();
        var rejection = new BusinessException(FinanceErrorCodes.AdjustSelfApproveNotAllowed)
            .WithData("AdjustId", Guid.NewGuid());
        var projection = await projector.ProjectAsync(new ClientErrorHttpProjectionContext
        {
            HttpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider },
            EffectiveAudience = ClientErrorAudience.Public,
            Exception = rejection
        });

        projection.ShouldNotBeNull();
        projection.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
        projection.Body.Kind.ShouldBe(PublicErrorKind.Forbidden);
        projection.Body.PublicCode.ShouldBe(ClientErrorCodes.Forbidden);
        projection.Body.Data.ContainsKey("AdjustId").ShouldBeFalse();
    }

    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(60)]
    public void Image_Processing_Busy_Exception_Should_Store_RetryAfter(int retrySeconds)
    {
        var exception = new AbpAdminImageProcessingBusyException(retrySeconds);

        exception.RetryAfterSeconds.ShouldBe(retrySeconds);
        exception.HttpStatusCode.ShouldBe(503);
    }

    [Fact]
    public void Server_Kind_Can_Have_RetryAfter()
    {
        var kind = ClientErrorKindMapping.GetKind(ClientErrorCodes.Unexpected);
        kind.ShouldBe(PublicErrorKind.Server);

        ClientErrorKindMapping.GetKind(ClientErrorCodes.Unexpected)
            .ShouldBe(PublicErrorKind.Server);
    }

    [Fact]
    public void NotFound_Kind_For_404_Does_Not_Trigger_Global_Error()
    {
        var kind = ClientErrorKindMapping.GetKind(ClientErrorCodes.NotFound);
        kind.ShouldBe(PublicErrorKind.NotFound);

    }

    [Fact]
    public void Forbidden_Kind_For_403_Does_Not_Trigger_Recovery()
    {
        var kind = ClientErrorKindMapping.GetKind(ClientErrorCodes.Forbidden);
        kind.ShouldBe(PublicErrorKind.Forbidden);

        kind.ShouldNotBe(PublicErrorKind.Authentication);
    }

    [Fact]
    public void RateLimited_Kind_For_429_Is_Correct()
    {
        var kind = ClientErrorKindMapping.GetKind(ClientErrorCodes.RateLimited);
        kind.ShouldBe(PublicErrorKind.RateLimited);
    }

    [Fact]
    public void Management_Whitelist_Field_Names_Match_Contract()
    {
        ManagementCompatibilityDataWhitelist.RateLimiting.RetryAfterSeconds
            .ShouldBe("RetryAfterSeconds");

        ManagementCompatibilityDataWhitelist.FileUploadRejection.FileName
            .ShouldBe("fileName");
        ManagementCompatibilityDataWhitelist.FileUploadRejection.Reason
            .ShouldBe("reason");
    }

    [Fact]
    public void Management_DataKeys_Should_Be_Subset_Of_Approved()
    {
        var rateLimitedParameters = new PublicErrorParameterDefinition[]
        {
            new()
            {
                Name = ClientErrorFieldNames.RetryAfterSeconds,
                Source = PublicErrorParameterSource.RetryAfterSeconds,
                ValueType = PublicErrorParameterValueType.Int32,
                MinValue = 0,
                MaxValue = 86400,
                CanReturnToClient = true,
            },
        };
        var catalog = PublicErrorCatalog.FromDefinitions(
        [
            new PublicErrorDefinition
            {
                InternalCode = ClientErrorCodes.RateLimited,
                PublicCode = ClientErrorCodes.RateLimited,
                ResourceType = typeof(ClientErrorResource),
                MessageKey = "RateLimited",
                Kind = PublicErrorKind.RateLimited,
                AllowedParameters = rateLimitedParameters,
            },
        ]);
        var core = new ClientErrorProjectionCore(catalog);

        var publicProjection = core.Project(new PublicErrorProjectionInput
        {
            InternalCode = ClientErrorCodes.RateLimited,
            Audience = ClientErrorAudience.Public,
            RetryAfterSeconds = 7,
            CorrelationId = "corr-public",
            HttpStatusCode = 429,
        });
        var adminProjection = core.Project(new PublicErrorProjectionInput
        {
            InternalCode = ClientErrorCodes.RateLimited,
            Audience = ClientErrorAudience.AdminCompatibility,
            RetryAfterSeconds = 7,
            CorrelationId = "corr-admin",
            HttpStatusCode = 429,
        });

        var publicApproved = new HashSet<string>(StringComparer.Ordinal)
        {
            ClientErrorFieldNames.CorrelationId,
            ClientErrorFieldNames.RetryAfterSeconds,
        };
        var adminApproved = new HashSet<string>(publicApproved, StringComparer.Ordinal)
        {
            ManagementCompatibilityDataWhitelist.RateLimiting.RetryAfterSeconds,
        };

        foreach (var key in publicProjection.Data.Keys)
        {
            publicApproved.ShouldContain(key);
        }

        foreach (var key in adminProjection.Data.Keys)
        {
            adminApproved.ShouldContain(key);
        }

        adminProjection.Data.Keys.ShouldContain(
            ManagementCompatibilityDataWhitelist.RateLimiting.RetryAfterSeconds);
        publicProjection.Data.ContainsKey(
            ManagementCompatibilityDataWhitelist.RateLimiting.RetryAfterSeconds).ShouldBeFalse();
    }
}

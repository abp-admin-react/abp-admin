using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Domain.ClientErrors;
using AbpAdmin.HttpApi.ClientErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.ExceptionHandling;
using Volo.Abp.Tracing;
using Xunit;

namespace AbpAdmin.ClientErrors;

public class ClientErrorHttpProjectorTests
{
    private static readonly Type ClientErrorResourceType = typeof(ClientErrorResource);
    private readonly ClientErrorHttpProjector _projector;

    public ClientErrorHttpProjectorTests()
    {
        var definitions = new List<PublicErrorDefinition>
        {
            new() { InternalCode = "Test:Auth", PublicCode = ClientErrorCodes.AuthenticationRequired, ResourceType = ClientErrorResourceType, MessageKey = "AuthenticationRequired", Kind = PublicErrorKind.Authentication },
            new() { InternalCode = "Test:NotFound", PublicCode = ClientErrorCodes.NotFound, ResourceType = ClientErrorResourceType, MessageKey = "NotFound", Kind = PublicErrorKind.NotFound },
            new() { InternalCode = "Test:RateLimited", PublicCode = ClientErrorCodes.RateLimited, ResourceType = ClientErrorResourceType, MessageKey = "RateLimited", Kind = PublicErrorKind.RateLimited },
            new() { InternalCode = "Test:Server", PublicCode = ClientErrorCodes.Unexpected, ResourceType = ClientErrorResourceType, MessageKey = "Unexpected", Kind = PublicErrorKind.Server },
        };
        var catalog = PublicErrorCatalog.FromDefinitions(definitions);
        var projectionCore = new ClientErrorProjectionCore(catalog);
        var eligibilityResolver = new AdminErrorEligibilityResolver();
        _projector = new ClientErrorHttpProjector(projectionCore, eligibilityResolver);
    }

    [Fact]
    public void Project_Should_Reject_Null_Context()
    {
        Should.Throw<ArgumentNullException>(() => _projector.Project(null!));
    }

    [Fact]
    public void Project_Should_Extract_Exception_Code()
    {
        var result = ProjectPublicError(new DefaultHttpContext(), new TestBusinessException("Test:Auth", "Auth failed"));

        result.ShouldNotBeNull();
        result.Body.PublicCode.ShouldBe(ClientErrorCodes.AuthenticationRequired);
    }

    [Fact]
    public void Project_Should_Determine_Http_Status()
    {
        var result = ProjectPublicError(new DefaultHttpContext(), new TestBusinessException("Test:Auth", "Auth failed"));

        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe(401);
    }

    [Fact]
    public void Project_Should_Map_RateLimited_To_429()
    {
        var result = ProjectPublicError(new DefaultHttpContext(), new TestBusinessException("Test:RateLimited", "Rate limited"));

        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe(429);
    }

    [Fact]
    public void Project_Should_Prefer_Catalog_Kind_Over_Abp_BusinessException_Forbidden()
    {
        var httpContext = new DefaultHttpContext();
        var services = new ServiceCollection();
        var finder = Substitute.For<IHttpExceptionStatusCodeFinder>();
        finder.GetStatusCode(Arg.Any<HttpContext>(), Arg.Any<Exception>())
            .Returns(System.Net.HttpStatusCode.Forbidden);
        services.AddSingleton(finder);
        httpContext.RequestServices = services.BuildServiceProvider();

        var result = ProjectPublicError(httpContext, new TestBusinessException("Test:NotFound", "missing"));

        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe(404);
        result.Body.PublicCode.ShouldBe(ClientErrorCodes.NotFound);
        finder.DidNotReceive().GetStatusCode(Arg.Any<HttpContext>(), Arg.Any<Exception>());
    }

    [Fact]
    public void Project_Should_Keep_Existing_Status_When_400_Plus()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Response.StatusCode = 418;

        var result = ProjectPublicError(httpContext);

        result.ShouldNotBeNull();
        result.StatusCode.ShouldBe(418);
    }

    [Fact]
    public void Project_Should_Use_ICorrelationIdProvider()
    {
        var httpContext = new DefaultHttpContext();
        var services = new ServiceCollection();
        services.AddSingleton<ICorrelationIdProvider>(new StaticCorrelationIdProvider("corr-from-provider"));
        httpContext.RequestServices = services.BuildServiceProvider();

        var result = ProjectPublicError(httpContext);

        result.ShouldNotBeNull();
        result.Body.CorrelationId.ShouldBe("corr-from-provider");
    }

    [Fact]
    public void ToRemoteServiceErrorResponse_Should_Copy_Projection_Data()
    {
        var projection = new ClientErrorHttpProjection
        {
            StatusCode = 429,
            Body = new PublicErrorProjectionResult
            {
                PublicCode = ClientErrorCodes.RateLimited,
                Kind = PublicErrorKind.RateLimited,
                Message = "slow down",
                Data = new Dictionary<string, object?>
                {
                    [ClientErrorFieldNames.CorrelationId] = "corr-1",
                    ["retryAfterSeconds"] = 7,
                },
            },
            RetryAfterSeconds = 7,
        };

        var envelope = ClientErrorExceptionFilter.ToRemoteServiceErrorResponse(projection);

        envelope.Error.ShouldNotBeNull();
        envelope.Error.Data.ShouldNotBeNull();
        envelope.Error.Data[ClientErrorFieldNames.CorrelationId].ShouldBe("corr-1");
        envelope.Error.Data["retryAfterSeconds"].ShouldBe(7);
        envelope.Error.Details.ShouldBeNull();
    }

    private ClientErrorHttpProjection? ProjectPublicError(HttpContext httpContext, Exception? exception = null) =>
        _projector.Project(new ClientErrorHttpProjectionContext
        {
            HttpContext = httpContext,
            Exception = exception,
            EffectiveAudience = ClientErrorAudience.Public,
        });

    private sealed class StaticCorrelationIdProvider : ICorrelationIdProvider
    {
        private readonly string? _id;

        public StaticCorrelationIdProvider(string? id) => _id = id;

        public string? Get() => _id;

        public IDisposable Change(string? correlationId) => NullDisposable.Instance;
    }

    private sealed class NullDisposable : IDisposable
    {
        public static readonly NullDisposable Instance = new();

        public void Dispose()
        {
        }
    }

    private class TestBusinessException : Exception, IHasErrorCode
    {
        public string? Code { get; }

        public TestBusinessException(string code, string message) : base(message)
        {
            Code = code;
        }
    }
}

public class ClientErrorResponseWriterTests
{
    [Fact]
    public async Task WriteResponse_Should_Write_Status_And_Body()
    {
        var httpContext = new DefaultHttpContext();
        var writer = new ClientErrorResponseWriter();

        var projection = new ClientErrorHttpProjection
        {
            Body = new PublicErrorProjectionResult
            {
                PublicCode = ClientErrorCodes.Unexpected,
                Kind = PublicErrorKind.Server,
                Message = "Test error",
            },
            StatusCode = 500,
        };

        await writer.WriteAsync(httpContext, projection, default);

        httpContext.Response.StatusCode.ShouldBe(500);
    }

    [Fact]
    public async Task WriteResponse_Should_Include_ValidationErrors()
    {
        var httpContext = new DefaultHttpContext();
        var writer = new ClientErrorResponseWriter();

        var projection = new ClientErrorHttpProjection
        {
            Body = new PublicErrorProjectionResult
            {
                PublicCode = ClientErrorCodes.ValidationFailed,
                Kind = PublicErrorKind.Validation,
                Message = "Validation failed",
                ValidationErrors = new List<PublicValidationErrorItem>
                {
                    new() { Message = "Field is required", Members = new List<string> { "name" } },
                },
            },
            StatusCode = 400,
        };

        await writer.WriteAsync(httpContext, projection, default);

        httpContext.Response.StatusCode.ShouldBe(400);
    }

    [Fact]
    public async Task WriteResponse_Should_Include_RetryAfter_Header()
    {
        var httpContext = new DefaultHttpContext();
        var writer = new ClientErrorResponseWriter();

        var projection = new ClientErrorHttpProjection
        {
            Body = new PublicErrorProjectionResult
            {
                PublicCode = ClientErrorCodes.RateLimited,
                Kind = PublicErrorKind.RateLimited,
                Message = "Too many requests",
            },
            StatusCode = 429,
            RetryAfterSeconds = 60,
        };

        await writer.WriteAsync(httpContext, projection, default);

        httpContext.Response.StatusCode.ShouldBe(429);
        httpContext.Response.Headers.RetryAfter.ToString().ShouldBe("60");
    }
}

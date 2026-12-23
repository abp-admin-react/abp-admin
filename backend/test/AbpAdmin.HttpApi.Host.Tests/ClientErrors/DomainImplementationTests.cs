using System;
using System.Collections.Generic;
using System.Linq;
using AbpAdmin.Domain.ClientErrors;
using Shouldly;
using Xunit;

namespace AbpAdmin.ClientErrors;

public class PublicErrorDefinitionRegistryTests
{
    private static readonly Type ClientErrorResourceType = typeof(ClientErrorResource);

    [Fact]
    public void Constructor_Should_Register_Base_Definitions()
    {
        var registry = new PublicErrorDefinitionRegistry();
        var definitions = registry.GetDefinitions();
        var codes = definitions.Select(d => d.InternalCode).ToHashSet();

        codes.ShouldContain(ClientErrorCodes.AuthenticationRequired);
        codes.ShouldContain(ClientErrorCodes.Unexpected);
        codes.ShouldContain(AbpAdminDomainErrorCodes.Imaging.ImageProcessingBusy);
        codes.ShouldContain(AbpAdminDomainErrorCodes.RateLimiting.OperationRateLimitExceeded);
        codes.ShouldContain(AbpAdminDomainErrorCodes.Files.ContentMismatch);
        codes.ShouldContain("AbpAdmin:Export:SyncThresholdExceeded");
    }

    [Fact]
    public void Base_Definitions_Should_Have_Unique_InternalCodes()
    {
        var registry = new PublicErrorDefinitionRegistry();
        var definitions = registry.GetDefinitions();

        var internalCodes = new HashSet<string>();
        foreach (var def in definitions)
        {
            internalCodes.Add(def.InternalCode).ShouldBeTrue($"Duplicate internal code: {def.InternalCode}");
        }
    }

    [Fact]
    public void Base_Definition_Should_Map_AuthenticationRequired()
    {
        var registry = new PublicErrorDefinitionRegistry();
        var definitions = registry.GetDefinitions();

        var authDef = definitions.First(d => d.InternalCode == "Client:AuthenticationRequired");
        authDef.PublicCode.ShouldBe(ClientErrorCodes.AuthenticationRequired);
        authDef.Kind.ShouldBe(PublicErrorKind.Authentication);
    }

    [Fact]
    public void Register_Should_Add_New_Definition()
    {
        var registry = new PublicErrorDefinitionRegistry();
        var initialCount = registry.GetDefinitions().Count;

        var newDef = new PublicErrorDefinition
        {
            InternalCode = "Custom:MyError",
            PublicCode = "MyError",
            ResourceType = ClientErrorResourceType,
            MessageKey = "MyError",
            Kind = PublicErrorKind.Business,
        };

        registry.Register(newDef);

        registry.GetDefinitions().Count.ShouldBe(initialCount + 1);
        registry.GetDefinitions().ShouldContain(d => d.InternalCode == "Custom:MyError");
    }

    [Fact]
    public void Register_Should_Reject_Duplicate_InternalCode()
    {
        var registry = new PublicErrorDefinitionRegistry();

        var duplicateDef = new PublicErrorDefinition
        {
            InternalCode = "Client:AuthenticationRequired",
            PublicCode = "Duplicate",
            ResourceType = ClientErrorResourceType,
            MessageKey = "Duplicate",
            Kind = PublicErrorKind.Business,
        };

        Should.Throw<InvalidOperationException>(() => registry.Register(duplicateDef));
    }

    [Fact]
    public void Register_Should_Reject_Empty_InternalCode()
    {
        var registry = new PublicErrorDefinitionRegistry();

        var emptyDef = new PublicErrorDefinition
        {
            InternalCode = "",
            PublicCode = "Test",
            ResourceType = ClientErrorResourceType,
            MessageKey = "Test",
            Kind = PublicErrorKind.Business,
        };

        Should.Throw<ArgumentException>(() => registry.Register(emptyDef));
    }

    [Fact]
    public void Register_Should_Allow_Consistent_Duplicate_PublicCode()
    {
        var registry = new PublicErrorDefinitionRegistry();

        registry.Register(new PublicErrorDefinition
        {
            InternalCode = "Custom:AlsoUnexpected",
            PublicCode = ClientErrorCodes.Unexpected,
            ResourceType = ClientErrorResourceType,
            MessageKey = "Unexpected",
            Kind = PublicErrorKind.Server,
        });

        registry.GetDefinitions().ShouldContain(d => d.InternalCode == "Custom:AlsoUnexpected");
    }

    [Fact]
    public void Register_Should_Reject_Inconsistent_Duplicate_PublicCode()
    {
        var registry = new PublicErrorDefinitionRegistry();

        Should.Throw<InvalidOperationException>(() => registry.Register(new PublicErrorDefinition
        {
            InternalCode = "Custom:WrongKind",
            PublicCode = ClientErrorCodes.Unexpected,
            ResourceType = ClientErrorResourceType,
            MessageKey = "Unexpected",
            Kind = PublicErrorKind.Business,
        }));
    }

    [Fact]
    public void Provider_Interface_Should_Return_Definitions()
    {
        var registry = new PublicErrorDefinitionRegistry();
        var provider = (IPublicErrorDefinitionProvider)registry;

        var providerDefs = provider.GetDefinitions();
        providerDefs.ShouldNotBeNull();
        providerDefs.Count().ShouldBeGreaterThanOrEqualTo(13);
    }
}

public class PublicErrorCatalogTests
{
    private static readonly Type ClientErrorResourceType = typeof(ClientErrorResource);

    [Fact]
    public void Constructor_Should_Store_Definitions()
    {
        var definitions = new List<PublicErrorDefinition>
        {
            new() { InternalCode = "Test:1", PublicCode = "Test1", ResourceType = ClientErrorResourceType, MessageKey = "T1", Kind = PublicErrorKind.Business },
            new() { InternalCode = "Test:2", PublicCode = "Test2", ResourceType = ClientErrorResourceType, MessageKey = "T2", Kind = PublicErrorKind.Server },
        };

        var catalog = PublicErrorCatalog.FromDefinitions(definitions);

        catalog.Definitions.Count.ShouldBe(2);
    }

    [Fact]
    public void Constructor_Should_Reject_Null_Definitions()
    {
        Should.Throw<ArgumentNullException>(() => PublicErrorCatalog.FromDefinitions(null!));
    }

    [Fact]
    public void FindByInternalCode_Should_Find_Existing()
    {
        var definitions = new List<PublicErrorDefinition>
        {
            new() { InternalCode = "Test:FindMe", PublicCode = "Found", ResourceType = ClientErrorResourceType, MessageKey = "Find", Kind = PublicErrorKind.Business },
        };

        var catalog = PublicErrorCatalog.FromDefinitions(definitions);
        var result = catalog.FindByInternalCode("Test:FindMe");

        result.ShouldNotBeNull();
        result.PublicCode.ShouldBe("Found");
    }

    [Fact]
    public void FindByInternalCode_Should_Return_Null_For_Empty()
    {
        var catalog = PublicErrorCatalog.FromDefinitions(new List<PublicErrorDefinition>());

        var result = catalog.FindByInternalCode("");

        result.ShouldBeNull();
    }

    [Fact]
    public void FindByInternalCode_Should_Use_Ordinal_Comparison()
    {
        var definitions = new List<PublicErrorDefinition>
        {
            new() { InternalCode = "Test:Case", PublicCode = "Found", ResourceType = ClientErrorResourceType, MessageKey = "Case", Kind = PublicErrorKind.Business },
        };

        var catalog = PublicErrorCatalog.FromDefinitions(definitions);

        catalog.FindByInternalCode("Test:case").ShouldBeNull();
        catalog.FindByInternalCode("Test:Case").ShouldNotBeNull();
    }

    [Fact]
    public void FindByPublicCode_Should_Find_Existing()
    {
        var definitions = new List<PublicErrorDefinition>
        {
            new() { InternalCode = "Test:Code", PublicCode = "PublicCode", ResourceType = ClientErrorResourceType, MessageKey = "Code", Kind = PublicErrorKind.Business },
        };

        var catalog = PublicErrorCatalog.FromDefinitions(definitions);
        var result = catalog.FindByPublicCode("PublicCode");

        result.ShouldNotBeNull();
        result.InternalCode.ShouldBe("Test:Code");
    }

    [Fact]
    public void FindByPublicCode_Should_Return_Null_For_NonExisting()
    {
        var catalog = PublicErrorCatalog.FromDefinitions(new List<PublicErrorDefinition>());

        var result = catalog.FindByPublicCode("NonExistent");

        result.ShouldBeNull();
    }
}

public class ClientErrorProjectionCoreTests
{
    private static readonly Type ClientErrorResourceType = typeof(ClientErrorResource);
    private readonly PublicErrorCatalog _catalog;

    public ClientErrorProjectionCoreTests()
    {
        var definitions = new List<PublicErrorDefinition>
        {
            new() { InternalCode = "Test:Auth", PublicCode = ClientErrorCodes.AuthenticationRequired, ResourceType = ClientErrorResourceType, MessageKey = "AuthenticationRequired", Kind = PublicErrorKind.Authentication },
            new() { InternalCode = "Test:Forbidden", PublicCode = ClientErrorCodes.Forbidden, ResourceType = ClientErrorResourceType, MessageKey = "Forbidden", Kind = PublicErrorKind.Forbidden },
            new() { InternalCode = "Test:RateLimited", PublicCode = ClientErrorCodes.RateLimited, ResourceType = ClientErrorResourceType, MessageKey = "RateLimited", Kind = PublicErrorKind.RateLimited },
        };
        _catalog = PublicErrorCatalog.FromDefinitions(definitions);
    }

    [Fact]
    public void Project_Should_Map_Known_InternalCode()
    {
        var projection = new ClientErrorProjectionCore(_catalog);

        var input = new PublicErrorProjectionInput
        {
            InternalCode = "Test:Auth",
            CorrelationId = "corr-123",
        };

        var result = projection.Project(input);

        result.PublicCode.ShouldBe(ClientErrorCodes.AuthenticationRequired);
        result.Kind.ShouldBe(PublicErrorKind.Authentication);
        result.CorrelationId.ShouldBe("corr-123");
    }

    [Fact]
    public void Project_Should_Return_OperationFailed_For_Unknown()
    {
        var projection = new ClientErrorProjectionCore(_catalog);

        var input = new PublicErrorProjectionInput
        {
            InternalCode = "Unknown:Error",
        };

        var result = projection.Project(input);

        result.PublicCode.ShouldBe(ClientErrorCodes.OperationFailed);
        result.Kind.ShouldBe(PublicErrorKind.Business);
    }

    [Fact]
    public void Project_Should_Return_Unexpected_When_No_Code()
    {
        var projection = new ClientErrorProjectionCore(_catalog);

        var input = new PublicErrorProjectionInput();

        var result = projection.Project(input);

        result.PublicCode.ShouldBe(ClientErrorCodes.Unexpected);
        result.Kind.ShouldBe(PublicErrorKind.Server);
    }

    [Fact]
    public void Project_Should_Return_Fallback_Message()
    {
        var projection = new ClientErrorProjectionCore(_catalog);

        var input = new PublicErrorProjectionInput { InternalCode = "Test:Auth" };

        var result = projection.Project(input);

        result.Message.ShouldBe("Authentication required. Please log in.");
    }

    [Fact]
    public void Project_Should_Reject_Null_Input()
    {
        var projection = new ClientErrorProjectionCore(_catalog);

        Should.Throw<ArgumentNullException>(() => projection.Project(null!));
    }

    [Fact]
    public void Project_Should_Pass_Through_RetryAfterSeconds()
    {
        var projection = new ClientErrorProjectionCore(_catalog);

        var input = new PublicErrorProjectionInput
        {
            InternalCode = "Test:RateLimited",
            RetryAfterSeconds = 60,
        };

        var result = projection.Project(input);

        result.RetryAfterSeconds.ShouldBe(60);
    }

    [Fact]
    public void Project_Should_Filter_ExceptionData()
    {
        var projection = new ClientErrorProjectionCore(_catalog);

        var input = new PublicErrorProjectionInput
        {
            InternalCode = "Test:Auth",
            ExceptionData = new Dictionary<string, object?>
            {
                ["correlationId"] = "corr-123",
                ["secretData"] = "should-be-filtered",
            },
        };

        var result = projection.Project(input);

        result.Data.ShouldNotBeNull();
        result.Data.ContainsKey("secretData").ShouldBeFalse();
    }
}

public class BusinessDataFilterTests
{
    [Fact]
    public void FilterDefault_Should_Only_Return_CorrelationId()
    {
        var source = new Dictionary<string, object?>
        {
            ["correlationId"] = "corr-123",
            ["secretData"] = "filtered",
            ["other"] = "data",
        };

        var result = BusinessDataFilter.FilterDefault(source);

        result.Count.ShouldBe(1);
        result["correlationId"].ShouldBe("corr-123");
    }

    [Fact]
    public void FilterDefault_Should_Handle_Null_Source()
    {
        var result = BusinessDataFilter.FilterDefault(null);

        result.Count.ShouldBe(0);
    }

    [Fact]
    public void FilterWithApprovedFields_Should_Filter_By_Approved_Set()
    {
        var approvedFields = new ApprovedDataFieldSet(new[] { "fieldA", "fieldB" });

        var source = new Dictionary<string, object?>
        {
            ["fieldA"] = "valueA",
            ["fieldB"] = "valueB",
            ["fieldC"] = "filtered",
        };

        var result = BusinessDataFilter.FilterWithApprovedFields(source, approvedFields);

        result.Count.ShouldBe(2);
        result["fieldA"].ShouldBe("valueA");
        result.ContainsKey("fieldC").ShouldBeFalse();
    }

    [Fact]
    public void FilterWithApprovedFields_Should_Handle_Null_Source()
    {
        var approvedFields = new ApprovedDataFieldSet(new[] { "fieldA", "fieldB" });

        var result = BusinessDataFilter.FilterWithApprovedFields(null, approvedFields);

        result.Count.ShouldBe(0);
    }

    [Fact]
    public void FilterWithEndpointRegistration_Should_Use_Registration_Fields()
    {
        var registration = new AdminErrorEndpointRegistration
        {
            ExitId = "TestController.Test()",
            DeclaringType = "TestController",
            MethodName = "Test",
            ParameterSignature = "()",
            Audience = ClientErrorAudience.AdminCompatibility,
            Protocol = ErrorProtocol.AbpEnvelope,
            ApprovedDataFields = new List<string> { "allowed" },
        };

        var source = new Dictionary<string, object?>
        {
            ["allowed"] = "kept",
            ["disallowed"] = "filtered",
        };

        var result = BusinessDataFilter.FilterWithEndpointRegistration(source, registration);

        result.Count.ShouldBe(1);
        result["allowed"].ShouldBe("kept");
    }

    [Fact]
    public void FilterWithEndpointRegistration_Should_Handle_Null_Registration()
    {
        var source = new Dictionary<string, object?> { ["key"] = "value" };

        var result = BusinessDataFilter.FilterWithEndpointRegistration(source, null);

        result.Count.ShouldBe(0);
    }

    [Fact]
    public void FilterWithEndpointRegistration_Should_Handle_Empty_ApprovedFields()
    {
        var registration = new AdminErrorEndpointRegistration
        {
            ExitId = "TestController.Test()",
            DeclaringType = "TestController",
            MethodName = "Test",
            ParameterSignature = "()",
            Audience = ClientErrorAudience.AdminCompatibility,
            Protocol = ErrorProtocol.AbpEnvelope,
        };

        var source = new Dictionary<string, object?> { ["key"] = "value" };

        var result = BusinessDataFilter.FilterWithEndpointRegistration(source, registration);

        result.Count.ShouldBe(0);
    }
}
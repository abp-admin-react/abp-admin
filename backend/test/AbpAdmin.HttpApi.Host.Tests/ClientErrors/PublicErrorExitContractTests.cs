using System;
using Shouldly;
using Xunit;

namespace AbpAdmin.ClientErrors;

public class PublicErrorExitContractTests
{
    [Fact]
    public void Http401_Should_Only_Allow_Authentication_Kind()
    {
        var valid = new PublicErrorExitCombination
        {
            PublicCode = null,
            Kind = PublicErrorKind.Authentication,
            HttpStatus = 401,
        };
        PublicErrorExitContract.IsAllowed(valid).ShouldBeTrue();

        var validWithCode = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.AuthenticationRequired,
            Kind = PublicErrorKind.Authentication,
            HttpStatus = 401,
        };
        PublicErrorExitContract.IsAllowed(validWithCode).ShouldBeTrue();

        var invalid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.Forbidden,
            Kind = PublicErrorKind.Forbidden,
            HttpStatus = 401,
        };
        PublicErrorExitContract.IsAllowed(invalid).ShouldBeFalse();
    }

    [Fact]
    public void Http403_Should_Disallow_Authentication_Kind()
    {
        var validBusiness = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.OperationFailed,
            Kind = PublicErrorKind.Business,
            HttpStatus = 403,
        };
        PublicErrorExitContract.IsAllowed(validBusiness).ShouldBeTrue();

        var validForbidden = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.Forbidden,
            Kind = PublicErrorKind.Forbidden,
            HttpStatus = 403,
        };
        PublicErrorExitContract.IsAllowed(validForbidden).ShouldBeTrue();

        var invalid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.AuthenticationRequired,
            Kind = PublicErrorKind.Authentication,
            HttpStatus = 403,
        };
        PublicErrorExitContract.IsAllowed(invalid).ShouldBeFalse();
    }

    [Fact]
    public void Http429_Should_Only_Allow_RateLimited_Kind()
    {
        var valid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.RateLimited,
            Kind = PublicErrorKind.RateLimited,
            HttpStatus = 429,
        };
        PublicErrorExitContract.IsAllowed(valid).ShouldBeTrue();

        var invalid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.Forbidden,
            Kind = PublicErrorKind.Forbidden,
            HttpStatus = 429,
        };
        PublicErrorExitContract.IsAllowed(invalid).ShouldBeFalse();
    }

    [Fact]
    public void Base_PublicCode_Kind_Must_Be_Consistent()
    {
        var valid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.NotFound,
            Kind = PublicErrorKind.NotFound,
            HttpStatus = 404,
        };
        PublicErrorExitContract.IsAllowed(valid).ShouldBeTrue();

        var invalid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.NotFound,
            Kind = PublicErrorKind.Business,
            HttpStatus = 404,
        };
        PublicErrorExitContract.IsAllowed(invalid).ShouldBeFalse();
    }

    [Fact]
    public void Authentication_Kind_Requires_401()
    {
        var invalid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.AuthenticationRequired,
            Kind = PublicErrorKind.Authentication,
            HttpStatus = 500,
        };
        PublicErrorExitContract.IsAllowed(invalid).ShouldBeFalse();
    }

    [Fact]
    public void Validation_Kind_Requires_400()
    {
        var valid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.ValidationFailed,
            Kind = PublicErrorKind.Validation,
            HttpStatus = 400,
        };
        PublicErrorExitContract.IsAllowed(valid).ShouldBeTrue();

        var invalid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.ValidationFailed,
            Kind = PublicErrorKind.Validation,
            HttpStatus = 500,
        };
        PublicErrorExitContract.IsAllowed(invalid).ShouldBeFalse();
    }

    [Fact]
    public void NotFound_Kind_Requires_404()
    {
        var valid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.NotFound,
            Kind = PublicErrorKind.NotFound,
            HttpStatus = 404,
        };
        PublicErrorExitContract.IsAllowed(valid).ShouldBeTrue();

        var invalid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.NotFound,
            Kind = PublicErrorKind.NotFound,
            HttpStatus = 400,
        };
        PublicErrorExitContract.IsAllowed(invalid).ShouldBeFalse();
    }

    [Fact]
    public void Conflict_Kind_Requires_409()
    {
        var valid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.Conflict,
            Kind = PublicErrorKind.Conflict,
            HttpStatus = 409,
        };
        PublicErrorExitContract.IsAllowed(valid).ShouldBeTrue();

        var invalid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.Conflict,
            Kind = PublicErrorKind.Conflict,
            HttpStatus = 400,
        };
        PublicErrorExitContract.IsAllowed(invalid).ShouldBeFalse();
    }

    [Fact]
    public void Server_Kind_Requires_5xx()
    {
        var valid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.Unexpected,
            Kind = PublicErrorKind.Server,
            HttpStatus = 503,
        };
        PublicErrorExitContract.IsAllowed(valid).ShouldBeTrue();

        var invalid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.Unexpected,
            Kind = PublicErrorKind.Server,
            HttpStatus = 400,
        };
        PublicErrorExitContract.IsAllowed(invalid).ShouldBeFalse();
    }

    [Theory]
    [InlineData(400, true)]
    [InlineData(403, true)]
    [InlineData(500, true)]
    public void Business_Kind_Requires_4xx_Or_5xx(int status, bool expected)
    {
        var combo = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.OperationFailed,
            Kind = PublicErrorKind.Business,
            HttpStatus = status,
        };
        PublicErrorExitContract.IsAllowed(combo).ShouldBe(expected);
    }

    [Fact]
    public void HttpStatus_Below_400_Should_Throw_At_Construction()
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            new PublicErrorExitCombination
            {
                Kind = PublicErrorKind.Business,
                HttpStatus = 200,
            });
    }

    [Fact]
    public void Validate_Should_Throw_For_Invalid_Combo()
    {
        var invalid = new PublicErrorExitCombination
        {
            PublicCode = ClientErrorCodes.NotFound,
            Kind = PublicErrorKind.Business,
            HttpStatus = 404,
        };
        Should.Throw<ArgumentException>(() => PublicErrorExitContract.Validate(invalid));
    }
}

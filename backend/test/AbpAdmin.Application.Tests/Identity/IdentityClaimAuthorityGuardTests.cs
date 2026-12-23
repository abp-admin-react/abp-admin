using System.Collections.Generic;
using System.Security.Claims;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace AbpAdmin.Identity;

public class IdentityClaimAuthorityGuardTests
{
    private static IEnumerable<(string?, string?)> Claims(params (string?, string?)[] claims) => claims;

    [Fact]
    public void Canonical_Role_Claim_Type_Is_Rejected()
    {
        IdentityClaimAuthorityGuard.ContainsAuthoritativeClaimType(
            Claims((ClaimTypes.Role, "admin"))).ShouldBeTrue();
    }

    [Theory]
    [InlineData("role")]
    [InlineData("Role")]
    [InlineData("ROLES")]
    [InlineData("roles")]
    public void Short_Aliases_Are_Rejected_Case_Insensitively(string type)
    {
        IdentityClaimAuthorityGuard.ContainsAuthoritativeClaimType(
            Claims((type, "admin"))).ShouldBeTrue();
    }

    [Fact]
    public void Non_Authoritative_Types_Pass()
    {
        IdentityClaimAuthorityGuard.ContainsAuthoritativeClaimType(
            Claims(("department", "rd"), ("tenant_id", "t1"), ("x", "y"))).ShouldBeFalse();
    }

    [Fact]
    public void Blank_Types_Pass_Guard()
    {
        IdentityClaimAuthorityGuard.ContainsAuthoritativeClaimType(
            Claims((null, "v"), ("", "v"), ("  ", "v"))).ShouldBeFalse();
    }

    [Fact]
    public void Mixed_List_Is_Rejected_When_Any_Authoritative_Type_Present()
    {
        IdentityClaimAuthorityGuard.ContainsAuthoritativeClaimType(
            Claims(("department", "rd"), ("role", "admin"), ("x", "y"))).ShouldBeTrue();
    }

    [Fact]
    public void Ensure_Throws_Business_Exception_With_Claim_Error_Code()
    {
        var ex = Should.Throw<BusinessException>(() =>
            IdentityClaimAuthorityGuard.EnsureNoAuthoritativeClaimTypes(
                Claims((ClaimTypes.Role, "admin"))));
        ex.Code.ShouldBe(AbpAdminIdentityClaimsErrorCodes.CannotCarryRole);
    }

    [Fact]
    public void Ensure_Passes_For_Allowed_Types()
    {
        IdentityClaimAuthorityGuard.EnsureNoAuthoritativeClaimTypes(
            Claims(("department", "rd")));
    }
}

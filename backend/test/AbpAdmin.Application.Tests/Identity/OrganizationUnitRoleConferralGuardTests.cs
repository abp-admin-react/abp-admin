using AbpAdmin.ClientErrors;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace AbpAdmin.Identity;

public class OrganizationUnitRoleConferralGuardTests
{
    [Fact]
    public void Admin_Operator_Can_Attach_Any_Role()
    {
        OrganizationUnitRoleConferralGuard.IsRoleAttachable("finance-boss", ["admin"])
            .ShouldBeTrue();
        OrganizationUnitRoleConferralGuard.EnsureRoleAttachable("finance-boss", ["admin"]);
    }

    [Fact]
    public void Non_Admin_All_Data_Role_Is_Not_Privileged()
    {
        OrganizationUnitRoleConferralGuard.IsRoleAttachable("finance-boss", ["operator", "all-data"])
            .ShouldBeFalse();
    }

    [Fact]
    public void Restricted_Operator_Can_Attach_Own_Role()
    {
        OrganizationUnitRoleConferralGuard.IsRoleAttachable("operator", ["Operator"])
            .ShouldBeTrue();
        OrganizationUnitRoleConferralGuard.EnsureRoleAttachable("operator", ["Operator"]);
    }

    [Fact]
    public void Restricted_Operator_Cannot_Attach_Role_Beyond_Own_Authority()
    {
        OrganizationUnitRoleConferralGuard.IsRoleAttachable("admin", ["operator"])
            .ShouldBeFalse();

        var ex = Should.Throw<BusinessException>(() =>
            OrganizationUnitRoleConferralGuard.EnsureRoleAttachable("admin", ["operator"]));
        ex.Code.ShouldBe(ClientErrorCodes.Forbidden);
        ex.Data["RoleName"].ShouldBe("admin");
    }

    [Fact]
    public void Null_Or_Whitespace_Target_Is_Not_Attachable_For_Restricted_Operator()
    {
        OrganizationUnitRoleConferralGuard.IsRoleAttachable(null, ["operator"])
            .ShouldBeFalse();
        OrganizationUnitRoleConferralGuard.IsRoleAttachable("  ", ["operator"])
            .ShouldBeFalse();
    }

    [Fact]
    public void IsPrivilegedOperator_Only_Allows_Admin()
    {
        OrganizationUnitRoleConferralGuard.IsPrivilegedOperator(["admin"])
            .ShouldBeTrue();
        OrganizationUnitRoleConferralGuard.IsPrivilegedOperator(["helpdesk", "all-data"])
            .ShouldBeFalse();
    }

    [Fact]
    public void Role_Name_Comparison_Is_Case_Insensitive()
    {
        OrganizationUnitRoleConferralGuard.IsRoleAttachable("Finance-Boss", ["operator"])
            .ShouldBeFalse();
        Should.Throw<BusinessException>(() =>
            OrganizationUnitRoleConferralGuard.EnsureRoleAttachable("Finance-Boss", ["operator"]));
        OrganizationUnitRoleConferralGuard.IsRoleAttachable("Finance-Boss", ["FINANCE-BOSS"])
            .ShouldBeTrue();
        OrganizationUnitRoleConferralGuard.EnsureRoleAttachable("Finance-Boss", ["FINANCE-BOSS"]);
    }
}

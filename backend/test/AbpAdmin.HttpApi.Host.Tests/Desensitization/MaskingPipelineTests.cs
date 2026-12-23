using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Volo.Abp.Authorization.Permissions;
using Shouldly;
using Xunit;

namespace AbpAdmin.Desensitization;

public class MaskingPipelineTests
{
    private class SampleDto
    {
        public string Name { get; set; } = "张三";

        [Masked(MaskKindEnum.Mobile)]
        public string? Phone { get; set; }

        [Masked(MaskKindEnum.Custom, PrefixKeep = 1, SuffixKeep = 1)]
        public string? Token { get; set; }

        public int Age { get; set; } = 20;

        [Masked(MaskKindEnum.Email)]
        public int WrongTypedMask { get; set; } = 7;
    }

    private sealed class DerivedDto : SampleDto;

    private static JsonSerializerOptions BuildOptions(MaskingRuleRegistry? registry = null, IHttpContextAccessor? accessor = null)
    {
        var options = new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        var gate = new MaskingPermissionGate(accessor ?? new StubAccessor(), NullLogger<MaskingPermissionGate>.Instance);
        MaskingJsonSetup.Configure(options, registry ?? new MaskingRuleRegistry(), gate);
        return options;
    }

    [Fact]
    public void Attribute_Rules_Mask_String_Properties()
    {
        var json = JsonSerializer.Serialize(new SampleDto { Phone = "13248765917", Token = "abcdef" }, BuildOptions());

        json.ShouldContain("\"Phone\":\"132****5917\"");
        json.ShouldContain("\"Token\":\"a****f\"");
        json.ShouldContain("\"Name\":\"张三\"");
    }

    [Fact]
    public void Non_String_Masked_Property_Is_Skipped_Without_Crash()
    {
        var json = JsonSerializer.Serialize(new SampleDto(), BuildOptions());

        json.ShouldContain("\"WrongTypedMask\":7");
    }

    [Fact]
    public void Registry_Rule_Applies_To_Derived_Dto()
    {
        var registry = new MaskingRuleRegistry()
            .Add<SampleDto>(x => x.Name, new MaskedAttribute(MaskKindEnum.ChineseName));

        var json = JsonSerializer.Serialize(new DerivedDto { Phone = "13248765917" }, BuildOptions(registry));

        json.ShouldContain("\"Name\":\"张*\"");
        json.ShouldContain("\"Phone\":\"132****5917\"");
    }

    [Fact]
    public void Registry_Add_Rejects_NonMember_Selector()
    {
        var registry = new MaskingRuleRegistry();

        Should.Throw<ArgumentException>(() =>
            registry.Add<SampleDto>(x => x.Age.ToString(), new MaskedAttribute(MaskKindEnum.Password)));
    }

    [Fact]
    public void Null_String_Still_Serializes_As_Null()
    {
        var json = JsonSerializer.Serialize(new SampleDto { Phone = null }, BuildOptions());

        json.ShouldContain("\"Phone\":null");
    }

    [Fact]
    public void Granted_Plaintext_Permission_Writes_Plaintext_And_Caches_Per_Request()
    {
        var checker = new CountingPermissionChecker(granted: true);
        using var services = new ServiceCollection().AddSingleton<IPermissionChecker>(checker).BuildServiceProvider();
        var accessor = new StubAccessor { HttpContext = new DefaultHttpContext { RequestServices = services } };
        var options = BuildOptions(NameRules(), accessor);
        for (var i = 0; i < 5; i++)
        {
            JsonSerializer.Serialize(new SampleDto(), options).ShouldContain("\"Name\":\"张三\"");
        }

        checker.CallCount.ShouldBe(1);
    }

    private static MaskingRuleRegistry NameRules() =>
        new MaskingRuleRegistry().Add<SampleDto>(x => x.Name,
            new MaskedAttribute(MaskKindEnum.ChineseName) { PlaintextPermission = "Test.Perm" });

    [Fact]
    public void Host_options_do_not_share_a_gate_or_reuse_a_previous_requests_grant()
    {
        var approved = new CountingPermissionChecker(granted: true);
        var denied = new CountingPermissionChecker(granted: false);
        using var allowedServices = new ServiceCollection()
            .AddSingleton<IPermissionChecker>(approved).BuildServiceProvider();
        using var deniedServices = new ServiceCollection()
            .AddSingleton<IPermissionChecker>(denied).BuildServiceProvider();
        var accessor = new StubAccessor { HttpContext = new DefaultHttpContext { RequestServices = allowedServices } };
        var rules = NameRules();
        var first = BuildOptions(rules, accessor);
        var second = BuildOptions(rules);

        JsonSerializer.Serialize(new SampleDto(), first).ShouldContain("\"Name\":\"张三\"");
        JsonSerializer.Serialize(new SampleDto(), second).ShouldContain("\"Name\":\"张*\"");
        accessor.HttpContext = new DefaultHttpContext { RequestServices = deniedServices };
        JsonSerializer.Serialize(new SampleDto(), first).ShouldContain("\"Name\":\"张*\"");
        approved.CallCount.ShouldBe(1);
        denied.CallCount.ShouldBe(1);
    }

    private sealed class StubAccessor : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
    }

    private sealed class CountingPermissionChecker(bool granted) : IPermissionChecker
    {
        public int CallCount { get; private set; }

        public Task<bool> IsGrantedAsync(string name) => Count();

        public Task<bool> IsGrantedAsync(System.Security.Claims.ClaimsPrincipal? claimsPrincipal, string name) => Count();

        public Task<Volo.Abp.Authorization.Permissions.MultiplePermissionGrantResult> IsGrantedAsync(params string[] names)
            => throw new NotSupportedException("数组重载不在本测试范围");

        public Task<Volo.Abp.Authorization.Permissions.MultiplePermissionGrantResult> IsGrantedAsync(System.Security.Claims.ClaimsPrincipal? claimsPrincipal, params string[] names)
            => throw new NotSupportedException("数组重载不在本测试范围");

        private Task<bool> Count()
        {
            CallCount++;
            return Task.FromResult(granted);
        }
    }
}

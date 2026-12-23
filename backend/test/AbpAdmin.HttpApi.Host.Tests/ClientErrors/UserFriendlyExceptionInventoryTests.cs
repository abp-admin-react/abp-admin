using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using AbpAdmin.Domain.ClientErrors;
using AbpAdmin.HttpApi.ClientErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace AbpAdmin.ClientErrors;

public class UserFriendlyExceptionInventoryTests
{
    private static readonly Lazy<ObjectCreationExpressionSyntax[]> Constructors = new(() => ScanConstructors().ToArray());

    [Fact]
    public void UserFriendlyException_Constructors_Summary()
    {
        var inventory = Constructors.Value
            .GroupBy(site => Path.GetFileNameWithoutExtension(site.SyntaxTree.FilePath))
            .Select(group => (File: group.Key, Count: group.Count(), WithCode: group.Count(HasCode)))
            .OrderBy(row => row.File, StringComparer.Ordinal)
            .ToArray();

        inventory.ShouldBe([
            ("AbpAdminRoleAppService", 1, 0),
            ("AuditLogAppService", 11, 11),
            ("BizDataScopeDemoAppService", 2, 0),
            ("BizProjectAppService", 1, 0),
            ("CacheMonitorAppService", 5, 0),
            ("ClaimTypeAppService", 2, 0),
            ("GdprRequestAppService", 1, 1),
            ("IdentityUserAdminAppService", 1, 0),
            ("IdentityUserSearchAppService", 3, 0),
            ("OrganizationUnitAppService", 1, 0),
            ("WebhookAppServices", 3, 0),
        ]);
    }

    private static bool HasCode(ObjectCreationExpressionSyntax site) =>
        site.ArgumentList!.Arguments.Select((arg, index) => (arg, index))
            .Any(item => item.arg.NameColon?.Name.Identifier.ValueText == "code"
                         || (item.index == 1 && item.arg.NameColon == null));

    private static IEnumerable<ObjectCreationExpressionSyntax> ScanConstructors()
    {
        foreach (var folder in new[] { "framework", "framework-app", "modules" })
        {
            var root = Path.Combine(HostTestSources.Backend, folder);
            foreach (var path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar)
                    .Any(part => part is "bin" or "obj" or "Migrations"))
                    continue;

                var source = File.ReadAllText(path);
                if (!source.Contains(nameof(UserFriendlyException), StringComparison.Ordinal))
                    continue;

                var tree = CSharpSyntaxTree.ParseText(source, path: path);
                foreach (var site in tree.GetRoot().DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
                {
                    if (site.Type.GetLastToken().ValueText == nameof(UserFriendlyException))
                        yield return site;
                }
            }
        }
    }

    [Fact]
    public void PreInterpolated_ExceptionMessage_Should_Be_Identified()
    {
        var consumers = Constructors.Value
            .Where(site => site.ArgumentList!.Arguments[0].DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                .Any(member => member.Name.Identifier.ValueText == nameof(Exception.Message)))
            .Select(site => Path.GetFileNameWithoutExtension(site.SyntaxTree.FilePath))
            .Order(StringComparer.Ordinal)
            .ToArray();

        consumers.ShouldBe(["AuditLogAppService", "AuditLogAppService", "IdentityUserSearchAppService"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Data_Transmission_Paths_Should_Be_Identified(bool fromException)
    {
        var catalog = new PublicErrorCatalog([new PublicErrorDefinitionRegistry()]);
        var projector = new ClientErrorHttpProjector(new ClientErrorProjectionCore(catalog), new AdminErrorEligibilityResolver());
        const string detail = "internal-only";
        var error = new UserFriendlyException(detail, code: ClientErrorCodes.Forbidden);
        error.Data["private"] = detail;
        var projection = await projector.ProjectAsync(new ClientErrorHttpProjectionContext
        {
            HttpContext = new DefaultHttpContext(),
            Exception = fromException ? error : null,
            InternalCode = fromException ? null : ClientErrorCodes.Forbidden,
            ExceptionData = fromException ? null : new Dictionary<string, object?> { ["private"] = detail },
        });

        projection.ShouldNotBeNull();
        projection.Body.PublicCode.ShouldBe(ClientErrorCodes.Forbidden);
        projection.Body.Data.ContainsKey("private").ShouldBeFalse();
        projection.Body.Message.ShouldNotContain(detail);
    }

    [Fact]
    public void Management_Language_Consumers_Should_Be_Identified()
    {
        var consumers = Constructors.Value
            .SelectMany(site => site.ArgumentList!.Arguments[0].DescendantNodes().OfType<ElementAccessExpressionSyntax>()
                .Where(access => access.Expression is IdentifierNameSyntax { Identifier.ValueText: "L" })
                .Select(access => (Path.GetFileNameWithoutExtension(site.SyntaxTree.FilePath),
                    access.ArgumentList.Arguments[0].Expression.GetFirstToken().ValueText)))
            .ToArray();
        var required = new[]
        {
            ("AuditLogAppService", "AbpAdmin:EntityRestoreUpdateFailed"),
            ("ClaimTypeAppService", "ClaimTypeIsStatic"),
            ("GdprRequestAppService", "AbpAdmin:Gdpr:IncorrectPassword"),
        };

        foreach (var consumer in required)
            consumers.ShouldContain(consumer);

        foreach (var culture in new[] { "en", "zh-Hans" })
        {
            var path = Path.Combine(HostTestSources.Backend, "framework-app", "AbpAdmin.Domain.Shared",
                "Localization", "AbpAdmin", culture + ".json");
            using var resource = JsonDocument.Parse(File.ReadAllText(path));
            var texts = resource.RootElement.EnumerateObject()
                .Single(property => property.Name.Equals("texts", StringComparison.OrdinalIgnoreCase)).Value;
            foreach (var (_, key) in required)
                texts.GetProperty(key).GetString().ShouldNotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public void Anonymous_Login_Required_Resources_Should_Be_Identified()
    {
        var host = Path.Combine(HostTestSources.Backend, "framework-app", "AbpAdmin.HttpApi.Host");
        var login = File.ReadAllText(Path.Combine(host, "Pages", "Account", "Login.cshtml"));
        login.ShouldContain("@L[\"Login\"]");
        login.ShouldContain("@L[\"ForgotPassword\"]");

        var layout = File.ReadAllText(Path.Combine(host, "Themes", "LeptonXLite", "Layouts", "Account.cshtml"));
        layout.ShouldContain("~/Abp/ApplicationConfigurationScript");
        layout.ShouldContain("~/Abp/ApplicationLocalizationScript");
        layout.ShouldNotContain("TenantSwitchViewComponent");
    }
}

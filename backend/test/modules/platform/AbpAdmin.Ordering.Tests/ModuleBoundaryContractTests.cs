using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Shouldly;
using Volo.Abp.Data;
using Xunit;

namespace AbpAdmin.Ordering;

public class ModuleBoundaryContractTests
{
    [Fact]
    public void Collection_Contracts_Transitive_Closure_Is_Clean()
    {
        var contractsAssembly = typeof(AbpAdmin.Collection.Contracts.ICollectionIntegrationService).Assembly;
        var closure = TransitiveReferences(contractsAssembly).ToHashSet();

        closure.ShouldNotContain(name => name.StartsWith("EasyAbp"));
        closure.ShouldNotContain(name => name.StartsWith("Nethereum"));
        closure.ShouldNotContain(name => name == "AbpAdmin.Collection" || name.StartsWith("AbpAdmin.Collection."));
        closure.ShouldNotContain(name => name.StartsWith("AbpAdmin.EntityFrameworkCore"));
        closure.ShouldNotContain(name => name.StartsWith("AbpAdmin.Ordering"));
    }

    [Fact]
    public void Ordering_Direct_References_Contain_No_Collection_Implementation()
    {
        var document = XDocument.Load(FindCsproj("AbpAdmin.Ordering", "modules/platform"));

        var projectRefs = document.Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value.Replace('\\', '/')))
            .ToList();
        var packageRefs = document.Descendants("PackageReference")
            .Select(e => e.Attribute("Include")!.Value)
            .ToList();

        projectRefs.ShouldNotContain("AbpAdmin.Collection");
        projectRefs.ShouldNotContain(name => name.StartsWith("AbpAdmin.Collection.") && name != "AbpAdmin.Collection.Contracts");
        packageRefs.ShouldNotContain(name => name.StartsWith("EasyAbp"), $"Ordering 的 PackageReference 里出现了 EasyAbp 包：{string.Join(",", packageRefs.Where(n => n.StartsWith("EasyAbp")))}");
        packageRefs.ShouldNotContain(name => name.StartsWith("Nethereum"));
        projectRefs.ShouldContain("AbpAdmin.EntityFrameworkCore");
        projectRefs.ShouldContain("AbpAdmin.Collection.Contracts");
    }

    [Fact]
    public void Collection_References_Only_Ledger_Contracts_Not_Implementation()
    {
        var collectionProject = FindCsproj("AbpAdmin.Collection", "modules/platform");
        var collectionRefs = System.Xml.Linq.XDocument.Load(collectionProject)
            .Descendants("ProjectReference")
            .Select(e => (string)e.Attribute("Include")!)
            .Select(x => x.Replace('\\', '/'))
            .ToList();
        collectionRefs.ShouldContain(x => x.EndsWith("AbpAdmin.Ledger.Integration.Contracts.csproj"));
        collectionRefs.ShouldNotContain(x => x.EndsWith("AbpAdmin.Ledger/AbpAdmin.Ledger.csproj"));
    }

    [Fact]
    public void Both_Module_DbContexts_Declare_Default_Connection_String()
    {
        AssertDefaultConnectionString(typeof(Data.OrderingDbContext));
        AssertDefaultConnectionString(typeof(Collection.Data.CollectionDbContext));
    }

    private static void AssertDefaultConnectionString(Type dbContextType)
    {
        var attr = dbContextType.GetCustomAttribute<ConnectionStringNameAttribute>();
        attr.ShouldNotBeNull($"{dbContextType.Name} 必须显式声明 [ConnectionStringName]");
        attr.Name.ShouldBe("Default");
    }

    private static string FindCsproj(string projectName, string zone)
    {
        var repoRoot = FindRepoRoot(Path.GetDirectoryName(typeof(ModuleBoundaryContractTests).Assembly.Location)!);
        var projectDir = Path.Combine(repoRoot, zone, projectName);
        Directory.Exists(projectDir).ShouldBeTrue($"{projectName} 应位于 {zone}/（分区契约被移动或删除）");
        var hits = Directory.GetFiles(projectDir, "*.csproj");
        hits.Length.ShouldBe(1);
        return hits[0];
    }

    private static string FindRepoRoot(string startDirectory)
    {
        var dir = new DirectoryInfo(startDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AbpAdmin.slnx")))
        {
            dir = dir.Parent!;
        }

        dir.ShouldNotBeNull("未能从测试程序集位置定位仓库根（AbpAdmin.slnx）");
        return dir.FullName;
    }

    private static IEnumerable<string> TransitiveReferences(Assembly assembly)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<Assembly>();
        queue.Enqueue(assembly);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var referenced in current.GetReferencedAssemblies())
            {
                if (referenced.Name == null) continue;
                if (referenced.Name.StartsWith("System", StringComparison.OrdinalIgnoreCase)
                    || referenced.Name.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)
                    || referenced.Name == "netstandard"
                    || referenced.Name == "mscorlib")
                {
                    continue;
                }

                if (seen.Add(referenced.Name))
                {
                    yield return referenced.Name;

                    var loaded = Array.Find(AppDomain.CurrentDomain.GetAssemblies(), a => a.GetName().Name == referenced.Name);
                    if (loaded != null)
                    {
                        queue.Enqueue(loaded);
                    }
                }
            }
        }
    }
}

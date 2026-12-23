using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using Microsoft.Extensions.FileProviders;
using NSubstitute;
using Shouldly;
using Volo.Abp.VirtualFileSystem;
using Xunit;

namespace AbpAdmin.VirtualFileExplorer;

public class VirtualFileExplorerQueryTests
{
    [Fact]
    public async Task Query_pages_directories_first_and_respects_explicit_sorting()
    {
        var provider = Substitute.For<IVirtualFileProvider>();
        var contents = Substitute.For<IDirectoryContents>();
        IEnumerable<IFileInfo> items = [Item("a.txt"), Item("z", true), Item("b", true), Item("c.txt")];
        contents.GetEnumerator().Returns(_ => items.GetEnumerator());
        provider.GetDirectoryContents("/assets").Returns(contents);
        var service = new VirtualFileExplorerAppService(provider);

        var page = await service.QueryAsync("assets//", new GridQueryInput { SkipCount = 1, MaxResultCount = 2 });
        page.TotalCount.ShouldBe(4);
        page.Items.Select(item => item.Path).ShouldBe(["/assets/z", "/assets/a.txt"]);

        var files = await service.QueryAsync("/assets", new GridQueryInput
        {
            Keyword = "txt",
            Sort = [new() { Field = "name", Direction = "desc" }]
        });
        files.TotalCount.ShouldBe(2);
        files.Items.Select(item => item.Name).ShouldBe(["c.txt", "a.txt"]);
    }

    private static IFileInfo Item(string name, bool directory = false)
    {
        var item = Substitute.For<IFileInfo>();
        item.Name.Returns(name);
        item.IsDirectory.Returns(directory);
        return item;
    }
}

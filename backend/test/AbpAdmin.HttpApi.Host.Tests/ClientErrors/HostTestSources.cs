using System;
using System.IO;

namespace AbpAdmin.ClientErrors;

internal static class HostTestSources
{
    internal static readonly string Root = FindRepositoryRoot();
    internal static readonly string Backend = Path.Combine(Root, "backend");

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "backend", "AbpAdmin.slnx"))
                && File.Exists(Path.Combine(directory.FullName, "web", "package.json")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Cannot find repository root with dual anchors.");
    }
}

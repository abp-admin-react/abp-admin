using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Imaging;
using Microsoft.Extensions.Options;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using File = EasyAbp.FileManagement.Files.File;
using FileType = EasyAbp.FileManagement.Files.FileType;

namespace AbpAdmin.Files;

public class FileThumbnailBackfillManager : DomainService
{
    private const int PageSize = 500;

    private const int MaxEnqueuedPerRun = PageSize * 10;

    private readonly IRepository<FileThumbnail, Guid> _thumbnailRepository;
    private readonly EasyAbp.FileManagement.Files.IFileRepository _fileRepository;
    private readonly IBackgroundJobManager _backgroundJobManager;
    private readonly IDataFilter _dataFilter;
    private readonly IAsyncQueryableExecuter _asyncExecuter;
    private readonly AbpAdminImagingOptions _options;

    public FileThumbnailBackfillManager(
        IRepository<FileThumbnail, Guid> thumbnailRepository,
        EasyAbp.FileManagement.Files.IFileRepository fileRepository,
        IBackgroundJobManager backgroundJobManager,
        IDataFilter dataFilter,
        IAsyncQueryableExecuter asyncExecuter,
        IOptions<AbpAdminImagingOptions> options)
    {
        _thumbnailRepository = thumbnailRepository;
        _fileRepository = fileRepository;
        _backgroundJobManager = backgroundJobManager;
        _dataFilter = dataFilter;
        _asyncExecuter = asyncExecuter;
        _options = options.Value;
    }

    public virtual async Task<int> EnqueuePendingAndMissingAsync(CancellationToken cancellationToken = default)
    {
        using (_dataFilter.Disable<IMultiTenant>())
        {
            var enqueued = 0;

            var pendingQueryable = await _thumbnailRepository.GetQueryableAsync();
            var pending = await _asyncExecuter.ToListAsync(
                pendingQueryable
                    .Where(x => x.State == FileThumbnailStateEnum.Pending)
                    .OrderBy(x => x.Id)
                    .Take(MaxEnqueuedPerRun),
                cancellationToken);
            foreach (var row in pending)
            {
                await EnqueueAsync(row.TenantId, row.FileId, cancellationToken);
                enqueued++;
            }

            if (enqueued < MaxEnqueuedPerRun)
            {
                var sourceExtensionPredicate = BuildSourceExtensionPredicate(_options.ThumbnailSourceExtensions);
                var seenFileIds = new System.Collections.Generic.HashSet<Guid>();
                DateTime? cursor = null;

                while (enqueued < MaxEnqueuedPerRun)
                {
                    var filesQueryable = await _fileRepository.GetQueryableAsync();
                    var pageQuery = filesQueryable
                        .Where(f => f.FileType == FileType.RegularFile)
                        .Where(sourceExtensionPredicate);
                    if (cursor != null)
                    {
                        pageQuery = pageQuery.Where(f => f.CreationTime >= cursor);
                    }

                    var page = await _asyncExecuter.ToListAsync(
                        pageQuery
                            .OrderBy(f => f.CreationTime)
                            .ThenBy(f => f.Id)
                            .Take(PageSize)
                            .Select(f => new { f.Id, f.TenantId, f.CreationTime }),
                        cancellationToken);
                    if (page.Count == 0)
                    {
                        break;
                    }

                    cursor = page[^1].CreationTime;

                    var pageFileIds = page.Where(x => seenFileIds.Add(x.Id)).Select(x => x.Id).ToList();
                    if (pageFileIds.Count == 0)
                    {
                        break;
                    }

                    var existingFileIds = (await _thumbnailRepository.GetListAsync(
                            x => pageFileIds.Contains(x.FileId),
                            includeDetails: false,
                            cancellationToken))
                        .Select(t => t.FileId)
                        .ToHashSet();

                    foreach (var file in page.Where(x => pageFileIds.Contains(x.Id) && !existingFileIds.Contains(x.Id)))
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        if (enqueued >= MaxEnqueuedPerRun)
                        {
                            break;
                        }

                        await _thumbnailRepository.InsertAsync(
                            new FileThumbnail(GuidGenerator.Create(), file.TenantId, file.Id),
                            cancellationToken: cancellationToken);
                        await EnqueueAsync(file.TenantId, file.Id, cancellationToken);
                        enqueued++;
                    }
                }
            }

            return enqueued;
        }
    }

    private static Expression<Func<File, bool>> BuildSourceExtensionPredicate(
        System.Collections.Generic.IReadOnlyList<string> extensions)
    {
        var parameter = Expression.Parameter(typeof(File), "f");
        var fileName = Expression.Property(parameter, nameof(File.FileName));
        var toLower = Expression.Call(
            fileName, typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!);
        var endsWith = typeof(string).GetMethod(nameof(string.EndsWith), new[] { typeof(string) })!;

        Expression? body = null;
        foreach (var extension in extensions)
        {
            var ends = Expression.Call(toLower, endsWith, Expression.Constant(extension));
            body = body == null ? ends : Expression.OrElse(ends, body);
        }

        body ??= Expression.Constant(false);
        return Expression.Lambda<Func<File, bool>>(body, parameter);
    }

    private Task EnqueueAsync(Guid? tenantId, Guid fileId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _backgroundJobManager.EnqueueAsync(
            new ThumbnailGenerationJobArgs
            {
                TenantId = tenantId,
                FileId = fileId,
                FileName = string.Empty
            });
    }
}

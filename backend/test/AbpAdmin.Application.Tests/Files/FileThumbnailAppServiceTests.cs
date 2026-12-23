using AbpAdmin.Grids;
using System;
using System.IO;
using System.Threading.Tasks;
using AbpAdmin.Imaging;
using EasyAbp.FileManagement.Files;
using EasyAbp.FileManagement.Files.Dtos;
using Shouldly;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.BlobStoring;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.Files;

public abstract class FileThumbnailAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private const string ContainerName = "admin";

    private readonly IFileAppService _fileAppService;
    private readonly IFileThumbnailAppService _fileThumbnailAppService;
    private readonly IRepository<FileThumbnail, Guid> _thumbnailRepository;
    private readonly IRepository<BackgroundJobRecord, Guid> _backgroundJobRepository;
    private readonly IBlobContainer<FileThumbnailContainer> _thumbnailContainer;

    protected FileThumbnailAppServiceTests()
    {
        _fileAppService = GetRequiredService<IFileAppService>();
        _fileThumbnailAppService = GetRequiredService<IFileThumbnailAppService>();
        _thumbnailRepository = GetRequiredService<IRepository<FileThumbnail, Guid>>();
        _backgroundJobRepository = GetRequiredService<IRepository<BackgroundJobRecord, Guid>>();
        _thumbnailContainer = GetRequiredService<IBlobContainer<FileThumbnailContainer>>();
    }

    [Fact]
    public async Task Should_Enqueue_On_Upload_And_Generate_Thumbnail()
    {
        var fileId = await UploadAsync(TestImages.CreatePng(800, 600), "photo.png", "image/png");

        var thumbnail = await GetThumbnailAsync(fileId);
        thumbnail.State.ShouldBe(FileThumbnailStateEnum.Pending);

        await ExecuteJobAsync(fileId, "photo.png");

        thumbnail = await GetThumbnailAsync(fileId);
        thumbnail.State.ShouldBe(FileThumbnailStateEnum.Done);
        thumbnail.BlobName.ShouldNotBeNullOrWhiteSpace();
        thumbnail.Width.ShouldBeLessThanOrEqualTo(256);
        thumbnail.Height.ShouldBeLessThanOrEqualTo(256);

        var blobBytes = await _thumbnailContainer.GetAllBytesAsync(thumbnail.BlobName!);
        SkiaImageHeaderReader.TryReadInfo(new MemoryStream(blobBytes), out var width, out var height, out _)
            .ShouldBeTrue();
        width.ShouldBe(thumbnail.Width);
        height.ShouldBe(thumbnail.Height);

        await ExecuteJobAsync(fileId, "photo.png");
        (await GetThumbnailAsync(fileId)).State.ShouldBe(FileThumbnailStateEnum.Done);

        var list = await _fileThumbnailAppService.GetListWithThumbnailsAsync(new GetFileListInput
        {
            FileContainerName = ContainerName
        });
        list.ThumbnailUrls.ShouldContainKey(fileId);
        list.ThumbnailUrls[fileId].ShouldBe($"/api/app/file-thumbnail/{fileId}");

        var grid = await _fileThumbnailAppService.QueryAsync(new FileGridInput
        {
            FileContainerName = ContainerName,
            Grid = new GridQueryInput
            {
                Keyword = "PHOTO",
                Filters = [new() { Field = "fileName", Conditions = [new() { Op = "eq", Value = "photo.png" }] }]
            }
        });
        grid.Items.ShouldContain(file => file.Id == fileId && file.FileName == "photo.png");
        grid.ThumbnailUrls[fileId].ShouldBe(list.ThumbnailUrls[fileId]);

        var content = await _fileThumbnailAppService.GetAsync(fileId);
        content.ShouldNotBeNull();
        using var stream = content.GetStream();
        SkiaImageHeaderReader.TryReadInfo(stream, out _, out _, out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Should_Mark_Unsupported_For_Txt_Without_Entering_Retry_Loop()
    {
        var fileId = await UploadAsync("hello, not an image"u8.ToArray(), "note.txt", "text/plain");

        await ExecuteJobAsync(fileId, "note.txt");

        var thumbnail = await GetThumbnailAsync(fileId);
        thumbnail.State.ShouldBe(FileThumbnailStateEnum.Unsupported);

        await WithUnitOfWorkAsync(async () =>
        {
            var jobs = await _backgroundJobRepository.GetListAsync(
                x => x.JobName == typeof(ThumbnailGenerationJob).FullName);
            jobs.ShouldAllBe(job => job.TryCount <= 1);
        });
    }

    [Fact]
    public async Task Backfill_Should_Reenqueue_Pending_And_Missing_Rows()
    {
        var fileId = await UploadAsync(TestImages.CreatePng(400, 400), "backfill.png", "image/png");
        await ExecuteJobAsync(fileId, "backfill.png");
        (await GetThumbnailAsync(fileId)).State.ShouldBe(FileThumbnailStateEnum.Done);

        var backfillManager = GetRequiredService<FileThumbnailBackfillManager>();

        await WithUnitOfWorkAsync(async () =>
        {
            var row = await _thumbnailRepository.GetAsync(x => x.FileId == fileId);
            row.ResetToPending();
            await _thumbnailRepository.UpdateAsync(row);
        });

        (await WithUnitOfWorkAsync(() => backfillManager.EnqueuePendingAndMissingAsync()))
            .ShouldBeGreaterThanOrEqualTo(1);
        await ExecuteJobAsync(fileId, "backfill.png");
        (await GetThumbnailAsync(fileId)).State.ShouldBe(FileThumbnailStateEnum.Done);

        var missingFileId = await UploadAsync(TestImages.CreatePng(200, 200), "missing.png", "image/png");
        await WithUnitOfWorkAsync(async () =>
        {
            var row = await _thumbnailRepository.GetAsync(x => x.FileId == missingFileId);
            await _thumbnailRepository.DeleteAsync(row);
        });

        (await WithUnitOfWorkAsync(() => backfillManager.EnqueuePendingAndMissingAsync()))
            .ShouldBeGreaterThanOrEqualTo(1);

        var recreated = await GetThumbnailAsync(missingFileId);
        recreated.State.ShouldBe(FileThumbnailStateEnum.Pending);

        await ExecuteJobAsync(missingFileId, "missing.png");
        (await GetThumbnailAsync(missingFileId)).State.ShouldBe(FileThumbnailStateEnum.Done);
    }

    private async Task<Guid> UploadAsync(byte[] content, string fileName, string mimeType)
    {
        var created = await _fileAppService.CreateAsync(new CreateFileInput
        {
            FileContainerName = ContainerName,
            FileName = fileName,
            MimeType = mimeType,
            FileType = FileType.RegularFile,
            Content = content
        });
        return created.FileInfo.Id;
    }

    private async Task<FileThumbnail> GetThumbnailAsync(Guid fileId)
    {
        return await WithUnitOfWorkAsync(async () =>
        {
            var row = await _thumbnailRepository.FindAsync(x => x.FileId == fileId);
            row.ShouldNotBeNull($"FileThumbnail row for {fileId} should exist");
            return row!;
        });
    }

    private async Task ExecuteJobAsync(Guid fileId, string fileName)
    {
        var job = GetRequiredService<ThumbnailGenerationJob>();
        await job.ExecuteAsync(new ThumbnailGenerationJobArgs
        {
            TenantId = null,
            FileId = fileId,
            FileName = fileName
        });
    }
}

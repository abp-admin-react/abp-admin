using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Imaging;
using EasyAbp.FileManagement.Options.Containers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.BlobStoring;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Imaging;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Threading;
using Volo.Abp.Uow;
using File = EasyAbp.FileManagement.Files.File;
using FileType = EasyAbp.FileManagement.Files.FileType;

namespace AbpAdmin.Files;

public class ThumbnailGenerationJob : AsyncBackgroundJob<ThumbnailGenerationJobArgs>, ITransientDependency
{
    private readonly IRepository<FileThumbnail, Guid> _thumbnailRepository;
    private readonly EasyAbp.FileManagement.Files.IFileRepository _fileRepository;
    private readonly IFileContainerConfigurationProvider _fileContainerConfigurationProvider;
    private readonly IBlobContainerFactory _blobContainerFactory;
    private readonly IBlobContainer<FileThumbnailContainer> _thumbnailContainer;
    private readonly IImageResizer _imageResizer;
    private readonly IImageCompressor _imageCompressor;
    private readonly IImageProcessingThrottle _throttle;
    private readonly AbpAdminImagingOptions _options;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly ICurrentTenant _currentTenant;
    private readonly IGuidGenerator _guidGenerator;
    private readonly ICancellationTokenProvider _cancellationTokenProvider;
    private readonly ILogger<ThumbnailGenerationJob> _logger;

    protected CancellationToken CancellationToken => _cancellationTokenProvider.Token;

    public ThumbnailGenerationJob(
        IRepository<FileThumbnail, Guid> thumbnailRepository,
        EasyAbp.FileManagement.Files.IFileRepository fileRepository,
        IFileContainerConfigurationProvider fileContainerConfigurationProvider,
        IBlobContainerFactory blobContainerFactory,
        IBlobContainer<FileThumbnailContainer> thumbnailContainer,
        IImageResizer imageResizer,
        IImageCompressor imageCompressor,
        IImageProcessingThrottle throttle,
        IOptions<AbpAdminImagingOptions> options,
        IUnitOfWorkManager unitOfWorkManager,
        ICurrentTenant currentTenant,
        IGuidGenerator guidGenerator,
        ICancellationTokenProvider cancellationTokenProvider,
        ILogger<ThumbnailGenerationJob> logger)
    {
        _thumbnailRepository = thumbnailRepository;
        _fileRepository = fileRepository;
        _fileContainerConfigurationProvider = fileContainerConfigurationProvider;
        _blobContainerFactory = blobContainerFactory;
        _thumbnailContainer = thumbnailContainer;
        _imageResizer = imageResizer;
        _imageCompressor = imageCompressor;
        _throttle = throttle;
        _options = options.Value;
        _unitOfWorkManager = unitOfWorkManager;
        _currentTenant = currentTenant;
        _guidGenerator = guidGenerator;
        _cancellationTokenProvider = cancellationTokenProvider;
        _logger = logger;
    }

    public override async Task ExecuteAsync(ThumbnailGenerationJobArgs args)
    {
        using (_currentTenant.Change(args.TenantId))
        {
            var (thumbnail, file) = await EnsureThumbnailRowAsync(args);

            if (thumbnail.State == FileThumbnailStateEnum.Done)
            {
                return;
            }

            if (file is null)
            {
                await DeleteThumbnailAsync(thumbnail.Id, thumbnail.BlobName);
                return;
            }

            var source = await TryOpenValidSourceAsync(file, thumbnail.Id);
            if (source is null)
            {
                return;
            }

            await using (source)
            {
                var processed = await ProcessAsync(source, file, thumbnail.Id);
                if (processed is null)
                {
                    return;
                }

                await using (processed)
                {
                    var blobName = await PersistThumbnailAsync(thumbnail.Id, processed, args.FileId);
                    if (blobName is not null)
                    {
                        _logger.LogDebug("Generated thumbnail {BlobName} for file {FileId}", blobName, args.FileId);
                    }
                }
            }
        }
    }

    private async Task<(FileThumbnail Thumbnail, File? File)> EnsureThumbnailRowAsync(ThumbnailGenerationJobArgs args)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var thumbnail = await _thumbnailRepository.FindAsync(x => x.FileId == args.FileId, cancellationToken: CancellationToken);
        if (thumbnail is null)
        {
            thumbnail = new FileThumbnail(_guidGenerator.Create(), args.TenantId, args.FileId);
            await _thumbnailRepository.InsertAsync(thumbnail, cancellationToken: CancellationToken);
        }

        var file = await _fileRepository.FindAsync(args.FileId, cancellationToken: CancellationToken);
        await uow.CompleteAsync();
        return (thumbnail, file);
    }

    private async Task<Stream?> TryOpenValidSourceAsync(File file, Guid thumbnailId)
    {
        if (file.FileType != FileType.RegularFile)
        {
            await UpdateStateAsync(thumbnailId, row => row.MarkUnsupported("Not a regular file"));
            return null;
        }

        var extension = Path.GetExtension(file.FileName)?.ToLowerInvariant() ?? string.Empty;
        if (!_options.ThumbnailSourceExtensions.Contains(extension))
        {
            await UpdateStateAsync(thumbnailId, row => row.MarkUnsupported($"Extension '{extension}' is not in ThumbnailSourceExtensions"));
            return null;
        }

        var containerConfiguration = _fileContainerConfigurationProvider.Get<FileContainerConfiguration>(file.FileContainerName);
        var sourceContainer = _blobContainerFactory.Create(containerConfiguration.AbpBlobContainerName);
        var sourceStream = await sourceContainer.GetAsync(file.BlobName!, CancellationToken);

        if (!SkiaImageHeaderReader.TryReadInfo(sourceStream, out var sourceWidth, out var sourceHeight, out _) ||
            (long)sourceWidth * sourceHeight > _options.MaxPixelCount)
        {
            await sourceStream.DisposeAsync();
            await UpdateStateAsync(thumbnailId, row => row.MarkFailed(
                $"Pixel count {sourceWidth}x{sourceHeight} exceeds the limit or the header is unreadable"));
            return null;
        }

        return sourceStream;
    }

    private async Task<Stream?> ProcessAsync(Stream sourceStream, File file, Guid thumbnailId)
    {
        var extension = Path.GetExtension(file.FileName)?.ToLowerInvariant() ?? string.Empty;
        var mimeType = ImageMimeTypes.GetMimeType(extension);

        var (state, processed) = await _throttle.ExecuteAsync(async ct =>
        {
            var resized = await _imageResizer.ResizeAsync(
                sourceStream,
                new ImageResizeArgs(_options.ThumbnailMaxWidth, _options.ThumbnailMaxHeight, ImageResizeMode.Max),
                mimeType,
                ct);

            if (resized.State == ImageProcessState.Unsupported)
            {
                return (ImageProcessState.Unsupported, (Stream?)null);
            }

            var compressed = await _imageCompressor.CompressAsync(resized.Result, mimeType, ct);
            if (compressed.State == ImageProcessState.Unsupported)
            {
                await resized.Result.DisposeAsync();
                return (ImageProcessState.Unsupported, (Stream?)null);
            }

            if (compressed.State == ImageProcessState.Done && !ReferenceEquals(compressed.Result, resized.Result))
            {
                await resized.Result.DisposeAsync();
            }

            return (ImageProcessState.Done, (Stream?)compressed.Result);
        }, CancellationToken);

        if (state != ImageProcessState.Done || processed is null)
        {
            await UpdateStateAsync(thumbnailId, row => row.MarkUnsupported("Image provider does not support this format"));
            return null;
        }

        return processed;
    }

    private async Task<string?> PersistThumbnailAsync(Guid thumbnailId, Stream processed, Guid fileId)
    {
        if (!SkiaImageHeaderReader.TryReadInfo(processed, out var width, out var height, out var processedExtension) ||
            processedExtension is null)
        {
            await UpdateStateAsync(thumbnailId, row => row.MarkFailed("Processed thumbnail header is unreadable"));
            return null;
        }

        var blobName = $"{fileId:N}{processedExtension}";
        await _thumbnailContainer.SaveAsync(blobName, processed, overrideExisting: true, CancellationToken);

        await UpdateStateAsync(thumbnailId, row => row.MarkDone(blobName, width, height));
        return blobName;
    }

    private async Task UpdateStateAsync(Guid thumbnailId, Action<FileThumbnail> change)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var row = await _thumbnailRepository.GetAsync(thumbnailId, cancellationToken: CancellationToken);
        change(row);
        await _thumbnailRepository.UpdateAsync(row, cancellationToken: CancellationToken);
        await uow.CompleteAsync();
    }

    private async Task DeleteThumbnailAsync(Guid thumbnailId, string? blobName)
    {
        if (!blobName.IsNullOrWhiteSpace())
        {
            try
            {
                await _thumbnailContainer.DeleteAsync(blobName!, CancellationToken);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Failed to delete thumbnail blob {BlobName}, continuing with row deletion", blobName);
            }
        }

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        await _thumbnailRepository.DeleteAsync(thumbnailId, cancellationToken: CancellationToken);
        await uow.CompleteAsync();
    }
}

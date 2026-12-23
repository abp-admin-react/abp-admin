using System;
using System.Threading.Tasks;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus;
using Volo.Abp.Guids;
using File = EasyAbp.FileManagement.Files.File;
using FileType = EasyAbp.FileManagement.Files.FileType;

namespace AbpAdmin.Files;

public class FileThumbnailEnqueueEventHandler : ILocalEventHandler<EntityCreatedEventData<File>>, ITransientDependency
{
    private readonly IRepository<FileThumbnail, Guid> _thumbnailRepository;
    private readonly IBackgroundJobManager _backgroundJobManager;
    private readonly IGuidGenerator _guidGenerator;

    public FileThumbnailEnqueueEventHandler(
        IRepository<FileThumbnail, Guid> thumbnailRepository,
        IBackgroundJobManager backgroundJobManager,
        IGuidGenerator guidGenerator)
    {
        _thumbnailRepository = thumbnailRepository;
        _backgroundJobManager = backgroundJobManager;
        _guidGenerator = guidGenerator;
    }

    public virtual async Task HandleEventAsync(EntityCreatedEventData<File> eventData)
    {
        var file = eventData.Entity;
        if (file.FileType != FileType.RegularFile)
        {
            return;
        }

        if (await _thumbnailRepository.AnyAsync(x => x.FileId == file.Id))
        {
            return;
        }

        await _thumbnailRepository.InsertAsync(new FileThumbnail(_guidGenerator.Create(), file.TenantId, file.Id));

        await _backgroundJobManager.EnqueueAsync(new ThumbnailGenerationJobArgs
        {
            TenantId = file.TenantId,
            FileId = file.Id,
            FileName = file.FileName
        });
    }
}

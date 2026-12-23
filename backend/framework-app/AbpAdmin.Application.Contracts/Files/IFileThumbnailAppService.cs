using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using EasyAbp.FileManagement.Files.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace AbpAdmin.Files;

/// <summary>
/// 文件缩略图。缩略图 blob 的命名与存取规则全部封装在后端，
/// 前端只消费本服务下发的 URL，不要自己拼规则。
/// </summary>
public interface IFileThumbnailAppService : IApplicationService
{
    Task<GetFileListWithThumbnailsOutput> QueryAsync(FileGridInput input);

    /// <summary>读取文件缩略图。文件不存在、无权限或缩略图未就绪时均返回未找到。</summary>
    Task<IRemoteStreamContent> GetAsync(Guid id);

    /// <summary>返回文件列表和当前页已生成的缩略图地址。</summary>
    Task<GetFileListWithThumbnailsOutput> GetListWithThumbnailsAsync(GetFileListInput input);
}

public class GetFileListWithThumbnailsOutput : PagedResultDto<FileInfoDto>
{
    /// <summary>FileId → 缩略图 URL（/api/app/file-thumbnail/{fileId}）。</summary>
    public Dictionary<Guid, string> ThumbnailUrls { get; set; } = new();

    public GetFileListWithThumbnailsOutput()
    {
    }

    public GetFileListWithThumbnailsOutput(long totalCount, IReadOnlyList<FileInfoDto> items)
        : base(totalCount, items)
    {
    }
}

public class FileGridInput
{
    public string FileContainerName { get; set; } = default!;
    public Guid? ParentId { get; set; }
    public Guid? OwnerUserId { get; set; }
    public GridQueryInput Grid { get; set; } = new();
}

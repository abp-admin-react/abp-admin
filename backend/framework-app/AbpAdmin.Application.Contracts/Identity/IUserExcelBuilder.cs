using System;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Grids;

namespace AbpAdmin.Identity;

public interface IUserExcelBuilder
{
    Task<long> CountGridAsync(GridQueryInput query, EmployeeFields fields, DateTimeOffset asOf, CancellationToken cancellationToken = default);

    Task<UserExportContent> BuildGridAsync(GridQueryInput query, int maxResultCount, EmployeeFields fields,
        DateTimeOffset asOf, CancellationToken cancellationToken = default);
}

public sealed record UserExportContent(byte[] Bytes, UserExportAccess Access);

public sealed record UserExportAccess(Guid[] Rows, Guid[] Contacts, Guid[] Security);

public sealed record UserExportFileDto(Guid Id, string FileName, DateTime CreationTime);

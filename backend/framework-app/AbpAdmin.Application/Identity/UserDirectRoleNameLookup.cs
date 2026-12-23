using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace AbpAdmin.Identity;

public interface IUserDirectRoleNameLookup
{
    Task<IReadOnlyList<string>> GetAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetManyAsync(
        IReadOnlyList<Guid> userIds,
        CancellationToken cancellationToken = default);
}

public class UserDirectRoleNameLookup : IUserDirectRoleNameLookup, ITransientDependency
{
    private const int UserIdBatchSize = 1000;

    private readonly IRepository<IdentityUserRole> _userRoleRepository;
    private readonly IIdentityRoleRepository _roleRepository;

    public UserDirectRoleNameLookup(
        IRepository<IdentityUserRole> userRoleRepository,
        IIdentityRoleRepository roleRepository)
    {
        _userRoleRepository = userRoleRepository;
        _roleRepository = roleRepository;
    }

    public async Task<IReadOnlyList<string>> GetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var map = await GetManyAsync([userId], cancellationToken);
        return map[userId];
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetManyAsync(
        IReadOnlyList<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<string>>();
        }

        var roleIdsByUserId = new Dictionary<Guid, List<Guid>>();
        var allDirectRoleIds = new HashSet<Guid>();
        foreach (var userIdChunk in userIds.Chunk(UserIdBatchSize))
        {
            var chunkIds = userIdChunk.ToList();
            var roleLinks = await _userRoleRepository.GetListAsync(
                x => chunkIds.Contains(x.UserId),
                includeDetails: false,
                cancellationToken);
            foreach (var link in roleLinks)
            {
                if (!roleIdsByUserId.TryGetValue(link.UserId, out var roleIds))
                {
                    roleIdsByUserId[link.UserId] = roleIds = [];
                }

                roleIds.Add(link.RoleId);
                allDirectRoleIds.Add(link.RoleId);
            }
        }

        var roleNameById = allDirectRoleIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await _roleRepository.GetListAsync(allDirectRoleIds.ToList(), cancellationToken: cancellationToken))
                .ToDictionary(role => role.Id, role => role.Name);

        return userIds.ToDictionary(
            id => id,
            id => (IReadOnlyList<string>)(roleIdsByUserId.GetValueOrDefault(id) ?? [])
                .Select(roleId => roleNameById.GetValueOrDefault(roleId))
                .Where(name => name != null)
                .Select(name => name!)
                .ToList());
    }
}

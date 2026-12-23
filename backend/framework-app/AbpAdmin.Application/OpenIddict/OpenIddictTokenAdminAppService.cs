using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.OperationLogs;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using OpenIddict.Abstractions;
using Volo.Abp.Application.Dtos;
using Volo.Abp.OpenIddict.Authorizations;
using Volo.Abp.OpenIddict.Tokens;
using Volo.Abp;

namespace AbpAdmin.OpenIddict;

/// <summary>宿主管理令牌和授权。吊销后，自包含访问令牌仍可能在到期前有效。</summary>
[Authorize(AbpAdminPermissions.OpenIddict.Tokens.Default)]
public class OpenIddictTokenAdminAppService : AbpAdminAppService, IOpenIddictTokenAdminAppService
{
    private static readonly TimeSpan PruneRetention = TimeSpan.FromDays(14);

    private readonly IAdminGridProjections _projections;
    private readonly IOpenIddictTokenRepository _tokenRepository;
    private readonly IOpenIddictAuthorizationRepository _authorizationRepository;

    public OpenIddictTokenAdminAppService(
        IAdminGridProjections projections,
        IOpenIddictTokenRepository tokenRepository,
        IOpenIddictAuthorizationRepository authorizationRepository)
    {
        _projections = projections;
        _tokenRepository = tokenRepository;
        _authorizationRepository = authorizationRepository;
    }

    private async Task<IQueryable<OpenIddictAuthorizationDto>> AuthorizationsAsync()
    {
        return from item in await _projections.AuthorizationsAsync()
               let row = item.Row
               select new OpenIddictAuthorizationDto
               {
                   ApplicationClientId = item.ApplicationClientId,
                   Id = row.Id,
                   ApplicationId = row.ApplicationId,
                   Type = row.Type,
                   Subject = row.Subject,
                   UserDisplayName = item.UserDisplayName,
                   Status = row.Status,
                   CreationDate = row.CreationDate,
                   Scopes = row.Scopes,
               };
    }

    public virtual async Task<PagedResultDto<OpenIddictAuthorizationDto>> QueryAuthorizationsAsync(GridQueryInput input)
    {
        var rows = await AuthorizationsAsync();
        var grid = new GridQueryDefinition<OpenIddictAuthorizationDto>()
            .SearchableField("applicationClientId", x => x.ApplicationClientId)
            .SearchableField("subject", x => x.Subject)
            .SearchableField("userDisplayName", x => x.UserDisplayName)
            .SearchableField("type", x => x.Type)
            .SearchableField("status", x => x.Status)
            .SearchableField("scopes", x => x.Scopes)
            .Field("creationDate", x => x.CreationDate)
            .Field("applicationId", x => x.ApplicationId);
        var page = await grid.ReadPageAsync(rows, input, AsyncExecuter, "creationDate", true, x => x.Id, x => x);
        return new(page.TotalCount, page.Items);
    }

    private async Task<IQueryable<OpenIddictTokenDto>> TokensAsync()
    {
        return from item in await _projections.TokensAsync()
               let row = item.Row
               select new OpenIddictTokenDto
               {
                   ApplicationClientId = item.ApplicationClientId,
                   Id = row.Id,
                   ApplicationId = row.ApplicationId,
                   Type = row.Type,
                   Subject = row.Subject,
                   UserDisplayName = item.UserDisplayName,
                   Status = row.Status,
                   CreationDate = row.CreationDate,
                   AuthorizationId = row.AuthorizationId,
                   ReferenceId = row.ReferenceId,
                   ExpirationDate = row.ExpirationDate,
                   RedemptionDate = row.RedemptionDate,
               };
    }

    public virtual async Task<PagedResultDto<OpenIddictTokenDto>> QueryTokensAsync(GridQueryInput input)
    {
        var rows = await TokensAsync();
        var grid = new GridQueryDefinition<OpenIddictTokenDto>()
            .SearchableField("applicationClientId", x => x.ApplicationClientId)
            .SearchableField("subject", x => x.Subject)
            .SearchableField("userDisplayName", x => x.UserDisplayName)
            .SearchableField("type", x => x.Type)
            .SearchableField("status", x => x.Status)
            .Field("creationDate", x => x.CreationDate)
            .Field("expirationDate", x => x.ExpirationDate)
            .Field("applicationId", x => x.ApplicationId);
        var page = await grid.ReadPageAsync(rows, input, AsyncExecuter, "creationDate", true, x => x.Id, x => x);
        return new(page.TotalCount, page.Items);
    }

    public virtual async Task<PagedResultDto<OpenIddictTokenDto>> GetTokensAsync(OpenIddictTokenListInput input)
    {
        var query = await TokensAsync();

        if (!string.IsNullOrWhiteSpace(input.Subject))
        {
            query = query.Where(x => x.Subject == input.Subject);
        }

        if (input.ApplicationId != null)
        {
            query = query.Where(x => x.ApplicationId == input.ApplicationId);
        }

        if (!string.IsNullOrWhiteSpace(input.Type))
        {
            query = query.Where(x => x.Type == input.Type);
        }

        if (!string.IsNullOrWhiteSpace(input.Status))
        {
            query = query.Where(x => x.Status == input.Status);
        }

        return await QueryPagedResultAsync(
            query.OrderByDescending(x => x.CreationDate).ThenBy(x => x.Id), input);
    }

    public virtual async Task<PagedResultDto<OpenIddictAuthorizationDto>> GetAuthorizationsAsync(OpenIddictAuthorizationListInput input)
    {
        var query = await AuthorizationsAsync();

        if (!string.IsNullOrWhiteSpace(input.Subject))
        {
            query = query.Where(x => x.Subject == input.Subject);
        }

        if (input.ApplicationId != null)
        {
            query = query.Where(x => x.ApplicationId == input.ApplicationId);
        }

        if (!string.IsNullOrWhiteSpace(input.Status))
        {
            query = query.Where(x => x.Status == input.Status);
        }

        return await QueryPagedResultAsync(
            query.OrderByDescending(x => x.CreationDate).ThenBy(x => x.Id), input);
    }

    [Authorize(AbpAdminPermissions.OpenIddict.Tokens.Revoke)]
    [OperationLog("令牌管理", "吊销令牌", BizNo = "{{id}}", Success = "吊销了令牌 {{id}}")]
    public virtual async Task RevokeTokenAsync(Guid id)
    {
        var token = await _tokenRepository.GetAsync(id);
        if (token.Status != OpenIddictConstants.Statuses.Revoked)
        {
            token.Status = OpenIddictConstants.Statuses.Revoked;
            await _tokenRepository.UpdateAsync(token, autoSave: true);
        }
    }

    [Authorize(AbpAdminPermissions.OpenIddict.Tokens.Revoke)]
    [OperationLog("令牌管理", "吊销授权", BizNo = "{{id}}", Success = "吊销了授权 {{id}}")]
    public virtual async Task RevokeAuthorizationAsync(Guid id)
    {
        var authorization = await _authorizationRepository.GetAsync(id);
        if (authorization.Status != OpenIddictConstants.Statuses.Revoked)
        {
            authorization.Status = OpenIddictConstants.Statuses.Revoked;
            await _authorizationRepository.UpdateAsync(authorization, autoSave: true);
        }

        await _tokenRepository.RevokeByAuthorizationIdAsync(id);
    }

    /// <summary>吊销某用户全部令牌与授权（等效强制其在所有客户端重新登录并重新授权）。</summary>
    [Authorize(AbpAdminPermissions.OpenIddict.Tokens.Revoke)]
    [OperationLog("令牌管理", "按用户吊销", Success = "吊销了用户 {{user(subject)}} 的全部令牌与授权")]
    public virtual async Task<int> RevokeBySubjectAsync(string subject)
    {
        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.SubjectRequired);
        }

        var tokenCount = (int)await _tokenRepository.RevokeBySubjectAsync(subject);

        await _authorizationRepository.RevokeBySubjectAsync(subject);

        return tokenCount;
    }

    /// <summary>清理过期令牌和授权，保留最近 14 天的记录供重放检测。</summary>
    [Authorize(AbpAdminPermissions.OpenIddict.Tokens.Prune)]
    public virtual Task<OpenIddictPruneResultDto> PruneAsync()
    {
        var threshold = DateTime.UtcNow - PruneRetention;
        return PruneAsync(threshold);
    }

    protected virtual async Task<OpenIddictPruneResultDto> PruneAsync(DateTime threshold)
    {
        return new OpenIddictPruneResultDto
        {
            PrunedTokens = await _tokenRepository.PruneAsync(threshold),
            PrunedAuthorizations = await _authorizationRepository.PruneAsync(threshold)
        };
    }

    private async Task<PagedResultDto<TDto>> QueryPagedResultAsync<TDto>(
        IQueryable<TDto> orderedQuery, PagedResultRequestDto input)
    {
        var total = await AsyncExecuter.CountAsync(orderedQuery);
        var page = await AsyncExecuter.ToListAsync(orderedQuery.Skip(input.SkipCount).Take(input.MaxResultCount));
        return new PagedResultDto<TDto>(total, page);
    }
}

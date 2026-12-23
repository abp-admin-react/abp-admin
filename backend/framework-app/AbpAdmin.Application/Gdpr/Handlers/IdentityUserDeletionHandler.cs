using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using AbpAdmin.Imaging;
using AbpAdmin.Profile;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.BlobStoring;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.Identity;
using Volo.Abp.Uow;

namespace AbpAdmin.Gdpr.Handlers;

public class IdentityUserDeletionHandler :
    IDistributedEventHandler<GdprUserDataDeletionRequestedEto>,
    ITransientDependency
{
    private readonly IdentityUserManager _userManager;
    private readonly EmployeeRegistry _employees;
    private readonly IRepository<GdprRequest, Guid> _gdprRequestRepository;
    private readonly IRepository<GdprInfo, Guid> _gdprInfoRepository;
    private readonly IBlobContainer<AvatarContainer> _avatarContainer;
    private readonly AbpAdminImagingOptions _imagingOptions;

    public IdentityUserDeletionHandler(
        IdentityUserManager userManager,
        EmployeeRegistry employees,
        IRepository<GdprRequest, Guid> gdprRequestRepository,
        IRepository<GdprInfo, Guid> gdprInfoRepository,
        IBlobContainer<AvatarContainer> avatarContainer,
        IOptions<AbpAdminImagingOptions> imagingOptions)
    {
        _userManager = userManager;
        _employees = employees;
        _gdprRequestRepository = gdprRequestRepository;
        _gdprInfoRepository = gdprInfoRepository;
        _avatarContainer = avatarContainer;
        _imagingOptions = imagingOptions.Value;
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task HandleEventAsync(GdprUserDataDeletionRequestedEto eventData)
    {
        var user = await _userManager.FindByIdAsync(eventData.UserId.ToString());
        if (user == null)
        {
            return;
        }

        await _employees.RemoveForDeletionAsync(user.Id);

        var anonymized = $"deleted-{user.Id:N}";
        if (user.HasProperty(UserNickname.PropertyName))
        {
            user.SetProperty(UserNickname.PropertyName, null);
        }
        CheckIdentityResult(await _userManager.SetUserNameAsync(user, anonymized));
        CheckIdentityResult(await _userManager.SetEmailAsync(user, $"{anonymized}@invalid.local"));
        user.Name = null;
        user.Surname = null;
        CheckIdentityResult(await _userManager.SetPhoneNumberAsync(user, null));
        user.SetIsActive(false);

        CheckIdentityResult(await _userManager.UpdateAsync(user));

        CheckIdentityResult(await _userManager.DeleteAsync(user));

        var requests = await _gdprRequestRepository.GetListAsync(x => x.UserId == eventData.UserId);
        foreach (var request in requests)
        {
            await _gdprInfoRepository.DeleteAsync(x => x.RequestId == request.Id);
        }

        await _gdprRequestRepository.DeleteManyAsync(requests);

        var storedExtension = user.GetProperty<string?>(AbpAdminConsts.AvatarBlobExtensionPropertyName, null);
        var extensionsToDelete = new List<string>();
        if (!storedExtension.IsNullOrWhiteSpace())
        {
            extensionsToDelete.Add(storedExtension);
        }
        extensionsToDelete.AddRange(AvatarBlobNames.CandidateExtensions(_imagingOptions)
            .Where(e => e != storedExtension));

        foreach (var extension in extensionsToDelete)
        {
            await _avatarContainer.DeleteAsync(AvatarBlobNames.ForUser(eventData.UserId, extension));
        }
    }

    private static void CheckIdentityResult(Microsoft.AspNetCore.Identity.IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Gdpr.UserDeletionFailed)
                .WithData("Errors", string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }
}

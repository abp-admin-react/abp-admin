using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using AbpAdmin.Gdpr.Providers;
using AbpAdmin.Identity;
using AbpAdmin.RateLimiting;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.Security.Claims;
using Xunit;

namespace AbpAdmin.Gdpr;

public abstract class GdprRequestAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private static readonly Guid AdminUserId = Guid.Parse("2e701e62-0953-4dd3-910b-dc6cc93ccb0d");

    private readonly IGdprRequestAppService _gdprRequestAppService;
    private readonly IRepository<GdprRequest, Guid> _gdprRequestRepository;
    private readonly IRepository<GdprInfo, Guid> _gdprInfoRepository;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;
    private readonly IdentityUserManager _userManager;
    private readonly Volo.Abp.BlobStoring.IBlobContainer<AbpAdmin.Profile.AvatarContainer> _avatarContainer;

    protected GdprRequestAppServiceTests()
    {
        _gdprRequestAppService = GetRequiredService<IGdprRequestAppService>();
        _gdprRequestRepository = GetRequiredService<IRepository<GdprRequest, Guid>>();
        _gdprInfoRepository = GetRequiredService<IRepository<GdprInfo, Guid>>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
        _userManager = GetRequiredService<IdentityUserManager>();
        GetRequiredService<IdentityUserStore>();
        _avatarContainer = GetRequiredService<Volo.Abp.BlobStoring.IBlobContainer<AbpAdmin.Profile.AvatarContainer>>();
    }

    private async Task CleanupGdprRequestsAsync(Guid userId)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var queryable = await _gdprRequestRepository.GetQueryableAsync();
            var requests = queryable.Where(x => x.UserId == userId).ToList();
            foreach (var request in requests)
            {
                await _gdprInfoRepository.DeleteAsync(x => x.RequestId == request.Id);
            }
            await _gdprRequestRepository.DeleteManyAsync(requests);
        });
    }

    [Fact]
    public async Task CreateAsync_Should_Create_Request_With_Correct_ReadyTime()
    {
        await CleanupGdprRequestsAsync(AdminUserId);

        var result = await _gdprRequestAppService.CreateAsync();

        result.Id.ShouldNotBe(Guid.Empty);
        result.CreationTime.ShouldNotBe(default);
        result.ReadyTime.ShouldBe(result.CreationTime.AddMinutes(60));

        var request = await _gdprRequestRepository.GetAsync(result.Id);
        request.UserId.ShouldBe(AdminUserId);
    }

    [Fact]
    public async Task CreateAsync_Should_Reject_Second_Request_Within_Interval()
    {
        await CleanupGdprRequestsAsync(AdminUserId);

        await _gdprRequestAppService.CreateAsync();

        var exception = await Should.ThrowAsync<BusinessException>(
            _gdprRequestAppService.CreateAsync());

        exception.Code.ShouldBe("AbpAdmin:Gdpr:RequestIntervalNotElapsed");
    }

    [Fact]
    public async Task IsNewRequestAllowedAsync_Should_Return_False_After_Create()
    {
        await CleanupGdprRequestsAsync(AdminUserId);

        var allowedBefore = await _gdprRequestAppService.IsNewRequestAllowedAsync();
        allowedBefore.ShouldBeTrue();

        await _gdprRequestAppService.CreateAsync();
        var allowedAfter = await _gdprRequestAppService.IsNewRequestAllowedAsync();
        allowedAfter.ShouldBeFalse();
    }

    [Fact]
    public async Task GetDownloadTokenAsync_Should_Return_404_For_Other_User_Request()
    {
        await CleanupGdprRequestsAsync(AdminUserId);

        var request = await _gdprRequestAppService.CreateAsync();

        var otherUserId = await CreateIdentityUserAsync(_userManager, "gdpr-test-other", "gdpr-other@test.com", "Test@123456");

        using (ChangeTestUser(_currentPrincipalAccessor, otherUserId, "gdpr-test-other", "gdpr-other@test.com"))
        {
            var exception = await Should.ThrowAsync<EntityNotFoundException>(
                _gdprRequestAppService.GetDownloadTokenAsync(request.Id));

            exception.EntityType.ShouldBe(typeof(GdprRequest));
        }

        await CleanupGdprRequestsAsync(AdminUserId);
        await WithUnitOfWorkAsync(async () =>
        {
            var user = await _userManager.FindByIdAsync(otherUserId.ToString());
            if (user != null)
            {
                await _userManager.DeleteAsync(user);
            }
        });
    }

    [Fact]
    public async Task GetListAsync_Should_Only_Return_Current_User_Requests()
    {
        await CleanupGdprRequestsAsync(AdminUserId);

        await _gdprRequestAppService.CreateAsync();

        var otherUserId = await CreateIdentityUserAsync(_userManager, "gdpr-test-list", "gdpr-list@test.com", "Test@123456");

        using (ChangeTestUser(_currentPrincipalAccessor, otherUserId, "gdpr-test-list", "gdpr-list@test.com"))
        {
            var result = await _gdprRequestAppService.GetListAsync(
                new PagedAndSortedResultRequestDto { MaxResultCount = 10 });

            result.TotalCount.ShouldBe(0);
            result.Items.ShouldBeEmpty();
        }

        var adminResult = await _gdprRequestAppService.GetListAsync(
            new PagedAndSortedResultRequestDto { MaxResultCount = 10 });
        adminResult.TotalCount.ShouldBe(1);

        await CleanupGdprRequestsAsync(AdminUserId);
        await WithUnitOfWorkAsync(async () =>
        {
            var user = await _userManager.FindByIdAsync(otherUserId.ToString());
            if (user != null)
            {
                await _userManager.DeleteAsync(user);
            }
        });
    }

    [Fact]
    public async Task GetDownloadTokenAsync_Should_Return_Strong_Random_Token()
    {
        await CleanupGdprRequestsAsync(AdminUserId);

        var request = await _gdprRequestAppService.CreateAsync();

        var token1 = await _gdprRequestAppService.GetDownloadTokenAsync(request.Id);
        var token2 = await _gdprRequestAppService.GetDownloadTokenAsync(request.Id);

        token1.ShouldNotBe(token2);
        token1.Length.ShouldBeGreaterThanOrEqualTo(64);
        token1.ShouldMatch("^[0-9A-F]+$");

        await CleanupGdprRequestsAsync(AdminUserId);
    }

    [Fact]
    public async Task DownloadAsync_Should_Fail_With_Wrong_RequestId_But_Not_Consume_Token()
    {
        await CleanupGdprRequestsAsync(AdminUserId);

        var request = await _gdprRequestAppService.CreateAsync();
        var token = await _gdprRequestAppService.GetDownloadTokenAsync(request.Id);

        var wrongRequestId = Guid.NewGuid();
        await Should.ThrowAsync<BusinessException>(
            _gdprRequestAppService.DownloadAsync(wrongRequestId, token));

        var exception = await Should.ThrowAsync<BusinessException>(
            _gdprRequestAppService.DownloadAsync(request.Id, token));

        exception.Code.ShouldBe("AbpAdmin:Gdpr:DataNotReady");

        await CleanupGdprRequestsAsync(AdminUserId);
    }

    [Fact]
    public async Task DownloadAsync_Should_Not_Consume_Token_When_Data_Not_Ready()
    {
        await CleanupGdprRequestsAsync(AdminUserId);

        var request = await _gdprRequestAppService.CreateAsync();
        var token = await _gdprRequestAppService.GetDownloadTokenAsync(request.Id);

        var firstException = await Should.ThrowAsync<BusinessException>(
            _gdprRequestAppService.DownloadAsync(request.Id, token));
        firstException.Code.ShouldBe("AbpAdmin:Gdpr:DataNotReady");

        var secondException = await Should.ThrowAsync<BusinessException>(
            _gdprRequestAppService.DownloadAsync(request.Id, token));
        secondException.Code.ShouldBe("AbpAdmin:Gdpr:DataNotReady");

        await CleanupGdprRequestsAsync(AdminUserId);
    }

    [Fact]
    public async Task DownloadAsync_Should_Fail_With_Invalid_Token()
    {
        await CleanupGdprRequestsAsync(AdminUserId);

        var request = await _gdprRequestAppService.CreateAsync();

        var exception = await Should.ThrowAsync<BusinessException>(
            _gdprRequestAppService.DownloadAsync(request.Id, "nonexistent-token"));

        exception.Code.ShouldBe("AbpAdmin:Gdpr:InvalidDownloadToken");

        await CleanupGdprRequestsAsync(AdminUserId);
    }

    [Fact]
    public async Task DeleteAccount_Should_Remove_GdprData_And_User()
    {
        var testUserId = await CreateIdentityUserAsync(_userManager, "gdpr-test-delete", "gdpr-delete@test.com", "Test@123456");

        using (ChangeTestUser(_currentPrincipalAccessor, testUserId, "gdpr-test-delete", "gdpr-delete@test.com"))
        {
            await _gdprRequestAppService.CreateAsync();

            var listResult = await _gdprRequestAppService.GetListAsync(
                new PagedAndSortedResultRequestDto { MaxResultCount = 10 });
            listResult.TotalCount.ShouldBe(1);

            await _gdprRequestAppService.DeleteCurrentUserAccountAsync(
                new DeleteAccountInput { Password = "Test@123456" });
        }

        await WithUnitOfWorkAsync(async () =>
        {
            var queryable = await _gdprRequestRepository.GetQueryableAsync();
            var requests = queryable.Where(x => x.UserId == testUserId).ToList();
            requests.ShouldBeEmpty();
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var user = await _userManager.FindByIdAsync(testUserId.ToString());
            user.ShouldBeNull();
        });
    }

    [Fact]
    public async Task Identity_nickname_is_exported_and_cleared_from_the_soft_deleted_user()
    {
        const string nickname = "Display name for GDPR";
        const string userName = "gdpr-test-nickname";
        const string email = "gdpr-nickname@test.com";
        const string password = "Test@123456";
        var userId = await CreateIdentityUserAsync(_userManager, userName, email, password);

        await WithUnitOfWorkAsync(async () =>
        {
            var user = await _userManager.GetByIdAsync(userId);
            user.SetProperty(UserNickname.PropertyName, nickname);
            (await _userManager.UpdateAsync(user)).Succeeded.ShouldBeTrue();
        });

        await AssertPersistedNicknameAsync(userId, nickname);

        using (ChangeTestUser(_currentPrincipalAccessor, userId, userName, email))
        {
            var request = await _gdprRequestAppService.CreateAsync();
            var data = await WithUnitOfWorkAsync(() => _gdprInfoRepository.GetAsync(
                info => info.RequestId == request.Id && info.Provider == IdentityGdprDataProvider.ProviderName));
            using var json = JsonDocument.Parse(data.Data);
            json.RootElement.GetProperty("nickname").GetString().ShouldBe(nickname);

            await _gdprRequestAppService.DeleteCurrentUserAccountAsync(new DeleteAccountInput { Password = password });
        }

        using var includeDeleted = GetRequiredService<IDataFilter<ISoftDelete>>().Disable();
        await WithUnitOfWorkAsync(async () =>
        {
            var deletedUser = await _userManager.GetByIdAsync(userId);
            deletedUser.IsDeleted.ShouldBeTrue();
            deletedUser.GetProperty<string>(UserNickname.PropertyName).ShouldBeNull();
        });
        await AssertPersistedNicknameAsync(userId, null);
    }

    protected virtual Task AssertPersistedNicknameAsync(Guid userId, string? expected)
        => Task.CompletedTask;

    [Fact]
    public async Task DeleteAccount_Should_Reject_Wrong_Password()
    {
        var testUserId = await CreateIdentityUserAsync(_userManager, "gdpr-test-wrongpw", "gdpr-wrongpw@test.com", "Test@123456");

        using (ChangeTestUser(_currentPrincipalAccessor, testUserId, "gdpr-test-wrongpw", "gdpr-wrongpw@test.com"))
        {
            var exception = await Should.ThrowAsync<BusinessException>(
                _gdprRequestAppService.DeleteCurrentUserAccountAsync(
                    new DeleteAccountInput { Password = "WrongPassword!" }));

            exception.Code.ShouldBe("AbpAdmin:Gdpr:IncorrectPassword");
        }

        await WithUnitOfWorkAsync(async () =>
        {
            var user = await _userManager.FindByIdAsync(testUserId.ToString());
            user.ShouldNotBeNull();

            await _userManager.DeleteAsync(user);
        });
    }

    [Fact]
    public void GdprDownload_Rate_Limiting_Policy_Should_Be_Registered()
    {
        var options = GetRequiredService<IOptions<AbpAdminOperationRateLimitingOptions>>().Value;

        options.Policies.ContainsKey("GdprDownload").ShouldBeTrue();
        options.IsEnabled.ShouldBeTrue();
    }

    [Fact]
    public async Task DownloadAsync_Concurrent_Replay_Should_Consume_Token_Only_Once()
    {
        await CleanupGdprRequestsAsync(AdminUserId);

        var requestId = Guid.Empty;
        await WithUnitOfWorkAsync(async () =>
        {
            var request = new GdprRequest(
                Guid.NewGuid(), null, AdminUserId, DateTime.UtcNow, TimeSpan.FromMinutes(-1));
            await _gdprRequestRepository.InsertAsync(request, autoSave: true);
            requestId = request.Id;

            await _gdprInfoRepository.InsertAsync(new GdprInfo(
                Guid.NewGuid(), null, requestId, "Identity", "{\"userName\":\"admin\"}"));
        });

        var token = await _gdprRequestAppService.GetDownloadTokenAsync(requestId);

        var first = CaptureBusinessExceptionAsync(_gdprRequestAppService.DownloadAsync(requestId, token));
        var second = CaptureBusinessExceptionAsync(_gdprRequestAppService.DownloadAsync(requestId, token));
        await Task.WhenAll(first, second);

        var codes = new[] { (await first)?.Code, (await second)?.Code }
            .Where(c => c != null).OrderBy(c => c).ToList();

        codes.ShouldContain("AbpAdmin:Gdpr:InvalidDownloadToken");
        codes.Count.ShouldBe(1);

        await CleanupGdprRequestsAsync(AdminUserId);
    }

    private static async Task<BusinessException?> CaptureBusinessExceptionAsync(Task task)
    {
        try
        {
            await task;
            return null;
        }
        catch (BusinessException ex)
        {
            return ex;
        }
    }

    [Fact]
    public async Task DownloadAsync_Should_Reject_When_No_GdprInfo_Contributed()
    {
        await CleanupGdprRequestsAsync(AdminUserId);

        var requestId = Guid.Empty;
        await WithUnitOfWorkAsync(async () =>
        {
            var request = new GdprRequest(
                Guid.NewGuid(), null, AdminUserId, DateTime.UtcNow, TimeSpan.FromMinutes(-1));
            await _gdprRequestRepository.InsertAsync(request, autoSave: true);
            requestId = request.Id;
        });

        var token = await _gdprRequestAppService.GetDownloadTokenAsync(requestId);

        var exception = await Should.ThrowAsync<BusinessException>(
            _gdprRequestAppService.DownloadAsync(requestId, token));
        exception.Code.ShouldBe("AbpAdmin:Gdpr:DataNotReady");

        await CleanupGdprRequestsAsync(AdminUserId);
    }

    [Fact]
    public async Task DownloadAsync_Should_Return_Zip_When_GdprInfo_Exists()
    {
        await CleanupGdprRequestsAsync(AdminUserId);

        var requestId = Guid.Empty;
        await WithUnitOfWorkAsync(async () =>
        {
            var request = new GdprRequest(
                Guid.NewGuid(), null, AdminUserId, DateTime.UtcNow, TimeSpan.FromMinutes(-1));
            await _gdprRequestRepository.InsertAsync(request, autoSave: true);
            requestId = request.Id;

            await _gdprInfoRepository.InsertAsync(new GdprInfo(
                Guid.NewGuid(), null, requestId, "Identity", "{\"userName\":\"admin\"}"));
        });

        var token = await _gdprRequestAppService.GetDownloadTokenAsync(requestId);

        var content = await _gdprRequestAppService.DownloadAsync(requestId, token);
        content.ShouldNotBeNull();
        content.FileName.ShouldBe($"personal-data-{requestId:N}.zip");

        await CleanupGdprRequestsAsync(AdminUserId);
    }

    [Fact]
    public async Task DeleteAccount_Password_Should_Not_Appear_In_Audit_Action_Parameters()
    {
        var password = "Audit!Secret#42";
        var testUserId = await CreateIdentityUserAsync(_userManager, "gdpr-test-audit", "gdpr-audit@test.com", password);
        var auditingManager = GetRequiredService<IAuditingManager>();

        using (ChangeTestUser(_currentPrincipalAccessor, testUserId, "gdpr-test-audit", "gdpr-audit@test.com"))
        using (auditingManager.BeginScope())
        {
            await _gdprRequestAppService.DeleteCurrentUserAccountAsync(
                new DeleteAccountInput { Password = password });

            auditingManager.Current.ShouldNotBeNull();
            var deleteAction = auditingManager.Current!.Log.Actions
                .SingleOrDefault(a => a.MethodName.Contains("DeleteCurrentUserAccountAsync"));
            deleteAction.ShouldNotBeNull();
            deleteAction!.Parameters.ShouldNotBeNull();
            deleteAction.Parameters.ShouldNotContain(password);
        }
    }

    [Fact]
    public async Task Avatar_Provider_Contributes_Prepared_Entry_Without_Avatar()
    {
        var testUserId = await CreateIdentityUserAsync(_userManager, "gdpr-avatar-b", $"avatar-b-{Guid.NewGuid():N}@test.com", "Test@123456");
        GdprRequestDto request;
        using (ChangeTestUser(_currentPrincipalAccessor, testUserId, "gdpr-avatar-b", "avatar-b@test.com"))
        {
            request = await _gdprRequestAppService.CreateAsync();
        }

        var infos = await WithUnitOfWorkAsync(async () =>
        {
            var queryable = await _gdprInfoRepository.GetQueryableAsync();
            return queryable.Where(x => x.RequestId == request.Id && x.Provider == "ProfileAvatar").ToList();
        });

        infos.ShouldNotBeEmpty("无头像也必须贡献 ProfileAvatar 条目");
        infos[0].Data.ShouldContain("\"hasAvatar\":false");
    }

    [Fact]
    public async Task Avatar_Provider_Exports_Blob_As_Base64()
    {
        var testUserId = await CreateIdentityUserAsync(_userManager, "gdpr-avatar-c", $"avatar-c-{Guid.NewGuid():N}@test.com", "Test@123456");
        await CleanupGdprRequestsAsync(testUserId);

        var bytes = new byte[] { 1, 2, 3, 4, 5 };
        await _avatarContainer.SaveAsync(
            AbpAdmin.Imaging.AvatarBlobNames.ForUser(testUserId, ".jpg"),
            new System.IO.MemoryStream(bytes), overrideExisting: true);

        GdprRequestDto request;
        using (ChangeTestUser(_currentPrincipalAccessor, testUserId, "gdpr-avatar-c", "avatar-c@test.com"))
        {
            request = await _gdprRequestAppService.CreateAsync();
        }

        var infos = await WithUnitOfWorkAsync(async () =>
        {
            var queryable = await _gdprInfoRepository.GetQueryableAsync();
            return queryable.Where(x => x.RequestId == request.Id && x.Provider == "ProfileAvatar").ToList();
        });

        infos.ShouldNotBeEmpty();
        infos[0].Data.ShouldContain("\"hasAvatar\":true");
        infos[0].Data.ShouldContain(Convert.ToBase64String(bytes));

        await _avatarContainer.DeleteAsync(AbpAdmin.Imaging.AvatarBlobNames.ForUser(testUserId, ".jpg"));
        await CleanupGdprRequestsAsync(testUserId);
    }

    [Fact]
    public async Task DeleteAccount_Removes_Avatar_Blobs_Across_Candidates()
    {
        var testUserId = await CreateIdentityUserAsync(_userManager, "gdpr-avatar", $"avatar-{Guid.NewGuid():N}@test.com", "Test@123456");

        await _avatarContainer.SaveAsync(
            AbpAdmin.Imaging.AvatarBlobNames.ForUser(testUserId, ".jpg"),
            new System.IO.MemoryStream(new byte[] { 9 }), overrideExisting: true);
        await _avatarContainer.SaveAsync(
            AbpAdmin.Imaging.AvatarBlobNames.ForUser(testUserId, ".png"),
            new System.IO.MemoryStream(new byte[] { 8 }), overrideExisting: true);

        using (ChangeTestUser(_currentPrincipalAccessor, testUserId, "gdpr-avatar", "avatar@test.com"))
        {
            await _gdprRequestAppService.DeleteCurrentUserAccountAsync(
                new DeleteAccountInput { Password = "Test@123456" });
        }

        (await _avatarContainer.ExistsAsync(
            AbpAdmin.Imaging.AvatarBlobNames.ForUser(testUserId, ".jpg"))).ShouldBeFalse();
        (await _avatarContainer.ExistsAsync(
            AbpAdmin.Imaging.AvatarBlobNames.ForUser(testUserId, ".png"))).ShouldBeFalse();
    }
}

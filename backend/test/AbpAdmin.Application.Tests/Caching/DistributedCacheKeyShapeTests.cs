using System;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp.Caching;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace AbpAdmin.Caching;

public class DistributedCacheKeyShapeTests
{
    private sealed class StubCurrentTenant : ICurrentTenant
    {
        public Guid? Id { get; private set; }
        public string? Name { get; private set; }
        public bool IsAvailable => Id.HasValue;

        public IDisposable Change(Guid? id, string? name = null)
        {
            var previous = (Id, Name);
            Id = id;
            Name = name;
            return new Revert(this, previous);
        }

        private sealed class Revert(StubCurrentTenant owner, (Guid? Id, string? Name) previous) : IDisposable
        {
            public void Dispose()
            {
                owner.Id = previous.Id;
                owner.Name = previous.Name;
            }
        }
    }

    private readonly StubCurrentTenant _currentTenant = new();
    private readonly IDistributedCacheKeyNormalizer _normalizer;

    public DistributedCacheKeyShapeTests()
    {
        _normalizer = new DistributedCacheKeyNormalizer(
            _currentTenant,
            Options.Create(new AbpDistributedCacheOptions()));
    }

    private IDistributedCacheKeyNormalizer NormalizerWithPrefix(string prefix) =>
        new DistributedCacheKeyNormalizer(
            _currentTenant,
            Options.Create(new AbpDistributedCacheOptions { KeyPrefix = prefix }));

    private string Normalize(IDistributedCacheKeyNormalizer normalizer) =>
        normalizer.NormalizeKey(new DistributedCacheKeyNormalizeArgs("k1", "MyCache", ignoreMultiTenancy: false));

    [Fact]
    public void Host_Keys_Use_The_Structural_c_Prefix()
    {
        Normalize(_normalizer).ShouldBe("c:MyCache,k:k1");
    }

    [Fact]
    public void Tenant_Keys_Nest_The_Host_Shape_Under_t_Prefix()
    {
        var tenantId = Guid.Parse("3a23d8e4-1122-3344-5566-778899aabbcc");
        using (_currentTenant.Change(tenantId))
        {
            Normalize(_normalizer).ShouldBe($"t:{tenantId},c:MyCache,k:k1");
        }
    }

    [Fact]
    public void Isolation_Prefix_Sits_Inside_The_k_Segment_Not_At_The_Key_Head()
    {
        Normalize(NormalizerWithPrefix("AbpAdmin:")).ShouldBe("c:MyCache,k:AbpAdmin:k1");
    }

    [Fact]
    public void Tenant_Prefixed_Keys_Keep_Both_Invariants()
    {
        var tenantId = Guid.Parse("3a23d8e4-1122-3344-5566-778899aabbcc");
        using (_currentTenant.Change(tenantId))
        {
            Normalize(NormalizerWithPrefix("AbpAdmin:")).ShouldBe($"t:{tenantId},c:MyCache,k:AbpAdmin:k1");
        }
    }
}

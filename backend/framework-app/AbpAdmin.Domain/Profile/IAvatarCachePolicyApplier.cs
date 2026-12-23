namespace AbpAdmin.Profile;

public interface IAvatarCachePolicyApplier
{
    void Apply(string? etagVersion);
}

using System.Threading.Tasks;

namespace AbpAdmin.Data;

public interface ITenantDatabaseCreator
{
    Task CreateIfNotExistsAsync(string connectionString);
}

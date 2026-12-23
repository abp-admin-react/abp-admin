using System.Collections.Generic;
using System.Threading.Tasks;

namespace AbpAdmin.DataScopes;

public interface ICurrentDataScopeProvider
{
    Task<DataScopeSnapshot> GetAsync();

    Task<DataScopeSnapshot> GetEmployeeAsync();

    Task<IReadOnlyDictionary<string, DataScopeSnapshot>> GetEmployeeScopesAsync();

    Task<IReadOnlyList<DataScopeSnapshot>> GetEmployeeGrantLimitsAsync(
        string roleName, IReadOnlyDictionary<string, bool>? changes = null);
}

using System.Threading.Tasks;

namespace AbpAdmin.Menus;

public interface IMenuTreeWriteLock
{
    Task AcquireAsync();
}

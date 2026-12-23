namespace AbpAdmin.Identity;

public enum PreventConcurrentLoginMode
{
    Disabled = 0,

    LogoutFromSameTypeDevices = 1,

    LogoutFromAllDevices = 2
}

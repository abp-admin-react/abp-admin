using System;
using Volo.Abp.Identity;

namespace AbpAdmin.Identity;

public static class IdentitySessionDeviceResolver
{
    public const string DeviceParameterName = "device";

    public static string Resolve(string? deviceParameter)
    {
        if (string.IsNullOrWhiteSpace(deviceParameter))
        {
            return IdentitySessionDevices.Web;
        }

        return deviceParameter.Trim().Equals(IdentitySessionDevices.Mobile, StringComparison.OrdinalIgnoreCase)
            ? IdentitySessionDevices.Mobile
            : IdentitySessionDevices.Web;
    }
}

using System;
using System.Threading.Tasks;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace AbpAdmin.OpenIddict;

public class RequireS256CodeChallengeHandler : IOpenIddictServerHandler<ValidateAuthorizationRequestContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } =
        OpenIddictServerHandlerDescriptor.CreateBuilder<ValidateAuthorizationRequestContext>()
            .UseSingletonHandler<RequireS256CodeChallengeHandler>()
            .SetOrder(int.MinValue + 100_000)
            .SetType(OpenIddictServerHandlerType.Custom)
            .Build();

    public ValueTask HandleAsync(ValidateAuthorizationRequestContext context)
    {
        var responseTypes = context.Request.GetResponseTypes();
        var usesCode = responseTypes.Contains(ResponseTypes.Code);
        var challenge = context.Request.CodeChallenge;
        if (!usesCode || string.IsNullOrEmpty(challenge))
        {
            return default;
        }

        var method = context.Request.CodeChallengeMethod;
        if (string.IsNullOrEmpty(method))
        {
            context.Reject(
                error: Errors.InvalidRequest,
                description: "The code_challenge_method parameter is required and must be set to S256.");
            return default;
        }

        if (!string.Equals(method, "S256", StringComparison.Ordinal))
        {
            context.Reject(
                error: Errors.InvalidRequest,
                description: "Only the S256 code_challenge_method is accepted.");
            return default;
        }

        return default;
    }
}

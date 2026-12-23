FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY NuGet.Config common.props Directory.Build.props Directory.Packages.props ./
COPY framework-app/AbpAdmin.Domain.Shared/AbpAdmin.Domain.Shared.csproj framework-app/AbpAdmin.Domain.Shared/
COPY framework-app/AbpAdmin.Domain/AbpAdmin.Domain.csproj framework-app/AbpAdmin.Domain/
COPY framework/AbpAdmin.DynamicQueryable/AbpAdmin.DynamicQueryable.csproj framework/AbpAdmin.DynamicQueryable/
COPY framework-app/AbpAdmin.EntityFrameworkCore/AbpAdmin.EntityFrameworkCore.csproj framework-app/AbpAdmin.EntityFrameworkCore/
COPY framework-app/AbpAdmin.Application.Contracts/AbpAdmin.Application.Contracts.csproj framework-app/AbpAdmin.Application.Contracts/
COPY modules/platform/AbpAdmin.Webhooks/AbpAdmin.Webhooks.csproj modules/platform/AbpAdmin.Webhooks/
COPY modules/biz/AbpAdmin.Biz.Template/AbpAdmin.Biz.Template.csproj modules/biz/AbpAdmin.Biz.Template/
COPY modules/platform/AbpAdmin.Collection.Contracts/AbpAdmin.Collection.Contracts.csproj modules/platform/AbpAdmin.Collection.Contracts/
COPY modules/platform/AbpAdmin.Collection/AbpAdmin.Collection.csproj modules/platform/AbpAdmin.Collection/
COPY modules/platform/AbpAdmin.Ordering/AbpAdmin.Ordering.csproj modules/platform/AbpAdmin.Ordering/
COPY modules/platform/AbpAdmin.Ledger.Integration.Contracts/AbpAdmin.Ledger.Integration.Contracts.csproj modules/platform/AbpAdmin.Ledger.Integration.Contracts/
COPY modules/platform/AbpAdmin.Ledger/AbpAdmin.Ledger.csproj modules/platform/AbpAdmin.Ledger/
COPY modules/platform/AbpAdmin.TokenGateway/AbpAdmin.TokenGateway.csproj modules/platform/AbpAdmin.TokenGateway/
COPY framework-app/AbpAdmin.DbMigrator/AbpAdmin.DbMigrator.csproj framework-app/AbpAdmin.DbMigrator/
RUN dotnet restore framework-app/AbpAdmin.DbMigrator/AbpAdmin.DbMigrator.csproj

COPY .editorconfig ./
COPY framework/ framework/
COPY framework-app/ framework-app/
COPY modules/ modules/
RUN dotnet publish framework-app/AbpAdmin.DbMigrator/AbpAdmin.DbMigrator.csproj \
    -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
COPY --from=build /app/publish .


COPY framework-app/AbpAdmin.HttpApi.Host/Configuration/App.json /AbpAdmin.HttpApi.Host/Configuration/App.json
COPY framework-app/AbpAdmin.HttpApi.Host/Configuration/Cache.json /AbpAdmin.HttpApi.Host/Configuration/Cache.json
COPY framework-app/AbpAdmin.HttpApi.Host/Configuration/Cors.json /AbpAdmin.HttpApi.Host/Configuration/Cors.json
COPY framework-app/AbpAdmin.HttpApi.Host/Configuration/OpenIddict.json /AbpAdmin.HttpApi.Host/Configuration/OpenIddict.json
COPY framework-app/AbpAdmin.HttpApi.Host/Configuration/Quartz.json /AbpAdmin.HttpApi.Host/Configuration/Quartz.json

COPY framework-app/AbpAdmin.HttpApi.Host/appsettings.json /AbpAdmin.HttpApi.Host/appsettings.json
COPY framework-app/AbpAdmin.HttpApi.Host/appsettings.Development.json /AbpAdmin.HttpApi.Host/appsettings.Development.json

RUN mkdir -p /app/Logs && chown $APP_UID /app/Logs

USER $APP_UID
ENTRYPOINT ["dotnet", "AbpAdmin.DbMigrator.dll"]

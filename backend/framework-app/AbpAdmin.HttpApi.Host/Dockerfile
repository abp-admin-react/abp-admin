FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY NuGet.Config common.props Directory.Build.props Directory.Packages.props ./
COPY framework-app/AbpAdmin.Domain.Shared/AbpAdmin.Domain.Shared.csproj framework-app/AbpAdmin.Domain.Shared/
COPY framework-app/AbpAdmin.Domain/AbpAdmin.Domain.csproj framework-app/AbpAdmin.Domain/
COPY framework/AbpAdmin.DynamicQueryable/AbpAdmin.DynamicQueryable.csproj framework/AbpAdmin.DynamicQueryable/
COPY framework/AbpAdmin.Elasticsearch/AbpAdmin.Elasticsearch.csproj framework/AbpAdmin.Elasticsearch/
COPY framework-app/AbpAdmin.EntityFrameworkCore/AbpAdmin.EntityFrameworkCore.csproj framework-app/AbpAdmin.EntityFrameworkCore/
COPY framework-app/AbpAdmin.Application.Contracts/AbpAdmin.Application.Contracts.csproj framework-app/AbpAdmin.Application.Contracts/
COPY framework-app/AbpAdmin.Application/AbpAdmin.Application.csproj framework-app/AbpAdmin.Application/
COPY framework-app/AbpAdmin.HttpApi/AbpAdmin.HttpApi.csproj framework-app/AbpAdmin.HttpApi/
COPY modules/platform/AbpAdmin.Webhooks/AbpAdmin.Webhooks.csproj modules/platform/AbpAdmin.Webhooks/
COPY modules/biz/AbpAdmin.Biz.Template/AbpAdmin.Biz.Template.csproj modules/biz/AbpAdmin.Biz.Template/
COPY modules/platform/AbpAdmin.Collection.Contracts/AbpAdmin.Collection.Contracts.csproj modules/platform/AbpAdmin.Collection.Contracts/
COPY modules/platform/AbpAdmin.Collection/AbpAdmin.Collection.csproj modules/platform/AbpAdmin.Collection/
COPY modules/platform/AbpAdmin.Ordering/AbpAdmin.Ordering.csproj modules/platform/AbpAdmin.Ordering/
COPY modules/platform/AbpAdmin.Ledger.Integration.Contracts/AbpAdmin.Ledger.Integration.Contracts.csproj modules/platform/AbpAdmin.Ledger.Integration.Contracts/
COPY modules/platform/AbpAdmin.Ledger/AbpAdmin.Ledger.csproj modules/platform/AbpAdmin.Ledger/
COPY modules/platform/AbpAdmin.TokenGateway/AbpAdmin.TokenGateway.csproj modules/platform/AbpAdmin.TokenGateway/
COPY framework-app/AbpAdmin.HttpApi.Host/AbpAdmin.HttpApi.Host.csproj framework-app/AbpAdmin.HttpApi.Host/
RUN dotnet restore framework-app/AbpAdmin.HttpApi.Host/AbpAdmin.HttpApi.Host.csproj

COPY .editorconfig ./
COPY framework/ framework/
COPY framework-app/ framework-app/
COPY modules/ modules/

COPY --from=node:22-bookworm-slim /usr/local/bin/node /usr/local/bin/node
COPY --from=node:22-bookworm-slim /usr/local/lib/node_modules /usr/local/lib/node_modules
COPY --from=node:22-bookworm-slim /opt/yarn-v1.22.22 /opt/yarn-v1.22.22
RUN ln -s /usr/local/lib/node_modules/npm/bin/npm-cli.js /usr/local/bin/npm \
    && ln -s /usr/local/lib/node_modules/npm/bin/npx-cli.js /usr/local/bin/npx \
    && ln -s /opt/yarn-v1.22.22/bin/yarn /usr/local/bin/yarn
ENV PATH="${PATH}:/root/.dotnet/tools"
RUN dotnet tool install --global Volo.Abp.Studio.Cli --version 4.0.0
RUN abp install-libs -wd framework-app/AbpAdmin.HttpApi.Host

RUN dotnet publish framework-app/AbpAdmin.HttpApi.Host/AbpAdmin.HttpApi.Host.csproj \
    -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS certificate
WORKDIR /cert
ARG CERT_REVISION=local
ARG CERT_SOURCE
RUN --mount=type=secret,id=host_cert_passphrase \
    set -eu; \
    if [ -s /run/secrets/host_cert_passphrase ]; then \
        passphrase="$(cat /run/secrets/host_cert_passphrase)"; \
    elif [ -n "${CERT_SOURCE:-}" ]; then \
        echo "Missing host_cert_passphrase build secret" >&2; exit 1; \
    else \
        passphrase=dev-only-change-me; \
    fi; \
    dotnet dev-certs https -ep /cert/openiddict.pfx -p "$passphrase" && chmod 600 /cert/openiddict.pfx

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
COPY --from=certificate /cert/openiddict.pfx .
COPY etc/ip2region/ etc/ip2region/

RUN mkdir -p /app/Logs && chown $APP_UID /app/Logs /app/openiddict.pfx

ENV ASPNETCORE_URLS=https://+:44395;http://+:8080 \
    ASPNETCORE_Kestrel__Certificates__Default__Path=/app/openiddict.pfx

EXPOSE 44395 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "AbpAdmin.HttpApi.Host.dll"]

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY NuGet.Config common.props Directory.Build.props Directory.Packages.props ./
COPY framework-app/AbpAdmin.Member.Host/AbpAdmin.Member.Host.csproj framework-app/AbpAdmin.Member.Host/
RUN dotnet restore framework-app/AbpAdmin.Member.Host/AbpAdmin.Member.Host.csproj
COPY .editorconfig ./
COPY framework-app/AbpAdmin.Member.Host/ framework-app/AbpAdmin.Member.Host/
RUN dotnet publish framework-app/AbpAdmin.Member.Host/AbpAdmin.Member.Host.csproj -c Release --no-restore -o /out

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /out/ ./
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "AbpAdmin.Member.Host.dll"]

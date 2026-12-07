FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/FeeLedger.Api/FeeLedger.Api.csproj src/FeeLedger.Api/
RUN dotnet restore src/FeeLedger.Api/FeeLedger.Api.csproj
COPY src/ src/
# Analyzers and code-style checks run in CI with the repo-wide .editorconfig,
# which is outside this build context, so the image build skips them.
RUN dotnet publish src/FeeLedger.Api/FeeLedger.Api.csproj -c Release -o /app --no-restore \
    /p:UseAppHost=false /p:RunAnalyzers=false /p:EnforceCodeStyleInBuild=false /p:TreatWarningsAsErrors=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_EnableDiagnostics=0
# Runs as the image's built-in non-root user.
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=4s --start-period=20s --retries=5 \
    CMD ["dotnet", "FeeLedger.Api.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "FeeLedger.Api.dll"]

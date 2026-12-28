# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS build
WORKDIR /src

# Same SDK as local builds (pinned in global.json; keep the image tag in sync)
COPY global.json ./
COPY Directory.Build.props ./

# Restore first so the NuGet layer is cached between code changes
COPY src/ClippyJobs.Api/ClippyJobs.Api.csproj src/ClippyJobs.Api/
COPY src/ClippyJobs.SyntheticData/ClippyJobs.SyntheticData.csproj src/ClippyJobs.SyntheticData/
COPY src/ClippyJobs.Core.Infrastructure/ClippyJobs.Core.Infrastructure.csproj src/ClippyJobs.Core.Infrastructure/
COPY src/ClippyJobs.Core.Application/ClippyJobs.Core.Application.csproj src/ClippyJobs.Core.Application/
COPY src/ClippyJobs.Core.Domain/ClippyJobs.Core.Domain.csproj src/ClippyJobs.Core.Domain/
COPY src/ClippyJobs.Common.Abstractions/ClippyJobs.Common.Abstractions.csproj src/ClippyJobs.Common.Abstractions/
COPY src/ClippyJobs.Common/ClippyJobs.Common.csproj src/ClippyJobs.Common/
RUN dotnet restore src/ClippyJobs.Api/ClippyJobs.Api.csproj

COPY .editorconfig ./
COPY src/ src/
RUN dotnet publish src/ClippyJobs.Api/ClippyJobs.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ---- runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

# Writable log directory for the non-root user (also the mount point of the logs volume)
RUN mkdir logs && chown $APP_UID logs

# Non-root user provided by the official image; listens on 8080 by default
USER $APP_UID
EXPOSE 8443
ENTRYPOINT ["dotnet", "ClippyJobs.Api.dll"]

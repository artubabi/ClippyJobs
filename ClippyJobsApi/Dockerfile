# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS build
WORKDIR /src

# Same SDK as local builds (pinned in global.json; keep the image tag in sync)
COPY global.json ./

# Restore first so the NuGet layer is cached between code changes
COPY ClippyJobsApi/ClippyJobsApi.csproj ClippyJobsApi/
RUN dotnet restore ClippyJobsApi/ClippyJobsApi.csproj

COPY ClippyJobsApi/ ClippyJobsApi/
RUN dotnet publish ClippyJobsApi/ClippyJobsApi.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ---- runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

# Non-root user provided by the official image; listens on 8080 by default
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "ClippyJobsApi.dll"]

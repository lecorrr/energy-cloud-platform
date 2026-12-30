FROM mcr.microsoft.com/dotnet/sdk:10.0.405-noble@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS packages
WORKDIR /source
# An instance that has just started gets its share of the rush at once. It has no time to compile its code only then.
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 PublishReadyToRun=true
COPY .editorconfig global.json Directory.Build.props Directory.Packages.props ./
COPY src/Common/Common.csproj src/Common/packages.lock.json src/Common/
COPY src/Api/Api.csproj src/Api/packages.lock.json src/Api/
COPY src/Notifier/Notifier.csproj src/Notifier/packages.lock.json src/Notifier/
COPY src/Schema/Schema.csproj src/Schema/packages.lock.json src/Schema/
COPY local/Outside/Outside.csproj local/Outside/packages.lock.json local/Outside/
RUN for project in src/Api src/Notifier src/Schema local/Outside; do dotnet restore "$project" --locked-mode || exit 1; done

FROM packages AS build
COPY src src
COPY local/Outside local/Outside
RUN for project in src/Api src/Notifier src/Schema local/Outside; do \
      dotnet publish "$project" --no-restore --use-current-runtime --self-contained false --configuration Release \
        --output "/app/$(basename "$project")" || exit 1; \
    done

# For ci/check.sh. Whatever is wrong with the format, a warning or a package already stops this build.
FROM packages AS tests
COPY . .
RUN dotnet restore --locked-mode
RUN dotnet format --no-restore --verify-no-changes
RUN dotnet build --no-restore
CMD ["dotnet", "test", "--no-build"]

# No shell and no package manager. The "extra" variant has the time zones, which tell us when a day in Kyiv begins.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-noble-chiseled-extra@sha256:d423e62cc92855b5bfcd0ddde7d03d11731d5e689ec82f7e93a1756302a400a8 AS runtime
WORKDIR /app
# Diagnostics would write to a file system that is read-only in the cluster.
ENV DOTNET_EnableDiagnostics=0

FROM runtime AS api
COPY --from=build /app/Api .
ENTRYPOINT ["dotnet", "EnergyCloud.Api.dll"]

FROM runtime AS notifier
COPY --from=build /app/Notifier .
ENTRYPOINT ["dotnet", "EnergyCloud.Notifier.dll"]

FROM runtime AS schema
COPY --from=build /app/Schema .
ENTRYPOINT ["dotnet", "EnergyCloud.Schema.dll"]

FROM runtime AS outside
COPY --from=build /app/Outside .
ENTRYPOINT ["dotnet", "EnergyCloud.Outside.dll"]

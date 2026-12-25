# syntax=docker/dockerfile:1
# Multi-stage build for the Weir host. Build the whole app (including the Blazor WASM admin, which
# the host serves as static assets) on the .NET 11 SDK image, then run on the aspnet:11.0 runtime.
# Build context is the repository root:  docker build -f build/Dockerfile -t weir .

# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Copy the build configuration first so restore can be cached across source-only changes.
COPY Directory.Build.props Directory.Packages.props global.json Weir.slnx ./
COPY src ./src

RUN dotnet restore src/Weir.Host/Weir.Host.csproj
# The build context has no .git, so MinVer and SourceLink would warn (and warnings are errors here).
# The host image is not a NuGet package, so skip both; its assembly version is irrelevant to the image.
RUN dotnet publish src/Weir.Host/Weir.Host.csproj -c Release -o /app --no-restore \
    -p:MinVerSkip=true -p:EnableSourceLink=false -p:IncludeSymbols=false

# ---- runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app ./

# Run as the non-root user the aspnet image defines ($APP_UID, the "app" account). The application
# directory is owned by root, so give the app its own /app/logs: the default rolling file log stays
# writable without a mounted volume, while Kubernetes manifests switch logging to stdout.
RUN mkdir -p /app/logs && chown "$APP_UID" /app/logs
USER $APP_UID

EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
# Avoid huge pages for sparse pthread stacks and excessive retained free native arenas.
# GC heap paging stays under the runtime's control; installations can override this environment value.
ENV GLIBC_TUNABLES=glibc.pthread.stack_hugetlb=0:glibc.malloc.arena_max=4

# Configure at runtime via environment, e.g.:
#   -e Weir__DataConnections__default__ConnectionString="Server=...;Database=...;"
#   -e Weir__Admin__Username=admin -e Weir__Admin__Password=... -e Weir__Jwt__SigningKey=...
ENTRYPOINT ["dotnet", "Weir.Host.dll"]

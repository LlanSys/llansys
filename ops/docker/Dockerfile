# Multi-stage build for the LlanSys web app and its EF Core migration bundle.
#   target "web":     the ASP.NET Core runtime image (non-root, port 8080)
#   target "migrate": a self-contained EF migration bundle; the only thing that changes the database schema

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props .editorconfig LlanSys.slnx ./
COPY src/LlanSys.Web/LlanSys.Web.csproj src/LlanSys.Web/
RUN dotnet restore src/LlanSys.Web/LlanSys.Web.csproj
COPY src/ src/
# No --no-restore: the SDK only adds the package that ships blazor.web.js once it can see the .razor files,
# which the early (cache-only) restore above cannot. Without it the image has no Blazor script at all.
RUN dotnet publish src/LlanSys.Web/LlanSys.Web.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM build AS bundle
RUN dotnet tool install --global dotnet-ef --version 10.0.13
ENV PATH="$PATH:/root/.dotnet/tools"
RUN dotnet ef migrations bundle --project src/LlanSys.Web --configuration Release \
        --self-contained -r linux-x64 -o /app/efbundle --force

FROM mcr.microsoft.com/dotnet/runtime-deps:10.0 AS migrate
# Npgsql probes for Kerberos (GSSAPI) on connect and logs an error if the library is missing.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=bundle /app/efbundle .
USER $APP_UID
ENTRYPOINT ["/bin/sh", "-c", "./efbundle --connection \"$ConnectionStrings__Default\""]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS web
# Npgsql probes for Kerberos (GSSAPI) on connect and logs an error if the library is missing.
RUN apt-get update     && apt-get install -y --no-install-recommends libgssapi-krb5-2     && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
# A new named volume copies this folder's ownership, so the non-root app user can write its keys.
RUN mkdir -p /keys /media && chown $APP_UID /keys /media
USER $APP_UID
ENTRYPOINT ["dotnet", "LlanSys.Web.dll"]

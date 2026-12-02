FROM mcr.microsoft.com/dotnet/sdk:9.0-bookworm-slim AS build
WORKDIR /src
COPY global.json ./
COPY UniLibrary.Api/UniLibrary.Api.csproj UniLibrary.Api/
COPY UniLibrary.Blazor/UniLibrary.Blazor.csproj UniLibrary.Blazor/
RUN dotnet restore UniLibrary.Api/UniLibrary.Api.csproj && dotnet restore UniLibrary.Blazor/UniLibrary.Blazor.csproj
COPY UniLibrary.Api/ UniLibrary.Api/
COPY UniLibrary.Blazor/ UniLibrary.Blazor/
RUN dotnet publish UniLibrary.Api/UniLibrary.Api.csproj -c Release --no-restore -p:UseAppHost=false -o /out/api && \
    dotnet publish UniLibrary.Blazor/UniLibrary.Blazor.csproj -c Release --no-restore -p:PublishTrimmed=false -o /out/client

FROM mcr.microsoft.com/dotnet/aspnet:9.0-bookworm-slim
RUN apt-get update && apt-get install -y --no-install-recommends libreoffice-writer fonts-dejavu-core fonts-liberation && \
    rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /out/api/ ./
COPY --from=build /out/client/wwwroot/ ./wwwroot/
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "UniLibrary.Api.dll"]

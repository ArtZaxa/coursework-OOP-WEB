# Этап сборки backend: SDK нужен только для восстановления пакетов и публикации приложения.
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src

COPY LocalServiceDesk.Api.csproj ./
RUN dotnet restore ./LocalServiceDesk.Api.csproj

COPY . ./
RUN dotnet publish ./LocalServiceDesk.Api.csproj \
    --configuration Release \
    --output /app/publish \
    --no-restore \
    /p:UseAppHost=false

# Runtime-образ содержит только ASP.NET Core Runtime и опубликованные файлы приложения.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS final
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

# Изменение системных пакетов и владельца каталога выполняется от root.
USER root

# Каталог ключей создаётся с правами пользователя приложения и подключается к Docker volume.
RUN mkdir -p /var/aspnet-keys \
    && chown -R 1654:1654 /var/aspnet-keys \
    && apk add --no-cache wget krb5-libs

COPY --from=build --chown=1654:1654 /app/publish ./
USER 1654

ENTRYPOINT ["dotnet", "LocalServiceDesk.Api.dll"]

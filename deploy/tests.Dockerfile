# SDK-образ собирает и запускает интеграционные тесты внутри отдельного контейнера.
# Контейнер подключается только к test-network и не видит основную БД приложения.
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine
WORKDIR /src

# Сначала копируются project-файлы для повторного использования Docker cache при restore.
COPY LocalServiceDesk.slnx ./
COPY LocalServiceDesk.Api/LocalServiceDesk.Api.csproj LocalServiceDesk.Api/
COPY LocalServiceDesk.IntegrationTests/LocalServiceDesk.IntegrationTests.csproj LocalServiceDesk.IntegrationTests/
RUN dotnet restore ./LocalServiceDesk.slnx

# Исходный код копируется после восстановления NuGet-пакетов.
COPY LocalServiceDesk.Api/ LocalServiceDesk.Api/
COPY LocalServiceDesk.IntegrationTests/ LocalServiceDesk.IntegrationTests/

# dotnet test возвращает ненулевой код контейнера, если хотя бы один тест упал.
ENTRYPOINT ["dotnet", "test", "./LocalServiceDesk.IntegrationTests/LocalServiceDesk.IntegrationTests.csproj", "--configuration", "Release", "--no-restore", "--logger", "console;verbosity=normal"]

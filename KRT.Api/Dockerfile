# Build context: the repository root.
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Project files first, so the restore layer is reused while only the code changes.
COPY global.json KRT.sln ./
COPY KRT.Domain/KRT.Domain.csproj KRT.Domain/
COPY KRT.Application/KRT.Application.csproj KRT.Application/
COPY KRT.Infrastructure/KRT.Infrastructure.csproj KRT.Infrastructure/
COPY KRT.Api/KRT.Api.csproj KRT.Api/
RUN dotnet restore KRT.Api/KRT.Api.csproj

COPY . .
RUN dotnet publish KRT.Api/KRT.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "KRT.Api.dll"]

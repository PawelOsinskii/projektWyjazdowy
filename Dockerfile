# Obraz produkcyjny: API (ASP.NET Core) + zbudowany frontend w wwwroot, jeden kontener (Google Cloud Run).
# Sekrety (ConnectionStrings__Db, Encryption__Key, Geoapify__ApiKey) tylko jako zmienne środowiskowe przy uruchomieniu.

FROM node:22-bookworm-slim AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY src/Domain/Domain.csproj src/Domain/
COPY src/Api/Api.csproj src/Api/
RUN dotnet restore src/Api/Api.csproj
COPY src/ src/
RUN dotnet publish src/Api/Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /web/dist ./wwwroot
# Cloud Run: port 8080, prawdziwy adres klienta w X-Forwarded-For (limity zapytań na IP).
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Proxy__Forwarded=true \
    TZ=Europe/Warsaw
USER $APP_UID
ENTRYPOINT ["dotnet", "Api.dll"]

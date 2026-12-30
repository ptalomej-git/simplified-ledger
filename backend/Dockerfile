FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Ledger.Api/Ledger.Api.csproj Ledger.Api/
RUN dotnet restore Ledger.Api
COPY Ledger.Api/ Ledger.Api/
RUN dotnet publish Ledger.Api -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS tests
WORKDIR /src
COPY Ledger.Api/Ledger.Api.csproj Ledger.Api/
COPY Ledger.Tests/Ledger.Tests.csproj Ledger.Tests/
RUN dotnet restore Ledger.Tests
COPY . .
RUN dotnet build Ledger.Tests -c Release --no-restore
ENTRYPOINT ["dotnet", "test", "Ledger.Tests", "-c", "Release", "--no-build", "--logger", "trx;LogFileName=ledger-tests.trx", "--logger", "console;verbosity=normal", "--results-directory", "/results"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "Ledger.Api.dll"]

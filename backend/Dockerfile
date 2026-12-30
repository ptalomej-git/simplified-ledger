FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Host/Host.csproj Host/
COPY Ledger/Ledger.csproj Ledger/
RUN dotnet restore Host
COPY Host/ Host/
COPY Ledger/ Ledger/
RUN dotnet publish Host -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS tests
WORKDIR /src
COPY Host/Host.csproj Host/
COPY Ledger/Ledger.csproj Ledger/
COPY Ledger.Tests/Ledger.Tests.csproj Ledger.Tests/
RUN dotnet restore Ledger.Tests
COPY . .
RUN dotnet build Ledger.Tests -c Release --no-restore
ENTRYPOINT ["dotnet", "test", "Ledger.Tests", "-c", "Release", "--no-build", "--logger", "trx;LogFileName=ledger-tests.trx", "--logger", "console;verbosity=normal", "--results-directory", "/results"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "Host.dll"]

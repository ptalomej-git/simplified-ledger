FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /backend
COPY src/Host/Host.csproj src/Host/
COPY src/Modules/Ledger/Ledger.csproj src/Modules/Ledger/
RUN dotnet restore src/Host
COPY src/ src/
RUN dotnet publish src/Host -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS tests
WORKDIR /backend
COPY src/Host/Host.csproj src/Host/
COPY src/Modules/Ledger/Ledger.csproj src/Modules/Ledger/
COPY tests/Ledger.Tests/Ledger.Tests.csproj tests/Ledger.Tests/
RUN dotnet restore tests/Ledger.Tests
COPY . .
RUN dotnet build tests/Ledger.Tests -c Release --no-restore
ENTRYPOINT ["dotnet", "test", "tests/Ledger.Tests", "-c", "Release", "--no-build", "--logger", "trx;LogFileName=ledger-tests.trx", "--logger", "console;verbosity=normal", "--results-directory", "/results"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "Host.dll"]

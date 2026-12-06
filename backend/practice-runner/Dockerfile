FROM mcr.microsoft.com/dotnet/sdk:10.0.100 AS build
WORKDIR /src
COPY Contracts/ Contracts/
COPY Harness/ Harness/
COPY NuGet.Config .
RUN dotnet publish Harness/Harness.csproj -c Release -o /app --nologo
FROM mcr.microsoft.com/dotnet/sdk:10.0.100
COPY --from=build /app /app
COPY Submission.csproj /template/Submission.csproj
COPY NuGet.Config /template/NuGet.Config
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 DOTNET_NOLOGO=1 DOTNET_CLI_HOME=/work/home NUGET_PACKAGES=/work/nuget
USER 1654:1654
WORKDIR /work

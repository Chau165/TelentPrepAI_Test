# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY TalentPrepAI.sln ./
COPY Directory.Build.props ./
COPY migrations/ ./migrations/
COPY src/TPAI.SharedKernel/TPAI.SharedKernel.csproj ./src/TPAI.SharedKernel/
COPY src/TPAI.Module.Learning/TPAI.Module.Learning.csproj ./src/TPAI.Module.Learning/
COPY src/TPAI.Module.ExamReadiness/TPAI.Module.ExamReadiness.csproj ./src/TPAI.Module.ExamReadiness/
COPY src/TPAI.Module.CommerceScheduling/TPAI.Module.CommerceScheduling.csproj ./src/TPAI.Module.CommerceScheduling/
COPY src/TPAI.Module.PlatformWorkspaces/TPAI.Module.PlatformWorkspaces.csproj ./src/TPAI.Module.PlatformWorkspaces/
COPY src/TPAI.Api/TPAI.Api.csproj ./src/TPAI.Api/
COPY src/TPAI.Tests/TPAI.Tests.csproj ./src/TPAI.Tests/

RUN dotnet restore TalentPrepAI.sln

COPY src/ ./src/
RUN dotnet publish src/TPAI.Api/TPAI.Api.csproj -c Release -o /app/publish --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0-alpine AS runtime
WORKDIR /app

RUN apk add --no-cache wget icu-libs
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
ENV ASPNETCORE_URLS=http://+:8080

COPY --from=build /app/publish ./

EXPOSE 8080
ENTRYPOINT ["dotnet", "TPAI.Api.dll"]

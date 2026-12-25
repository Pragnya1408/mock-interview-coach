# Mock Interview Coach API — container image.
# Build from the REPO ROOT (ServiceDefaults is a project reference):
#   docker build -f Api/Dockerfile -t mock-interview-coach-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Api/MockInterviewCoach.Api.csproj Api/
COPY ServiceDefaults/MockInterviewCoach.ServiceDefaults.csproj ServiceDefaults/
RUN dotnet restore Api/MockInterviewCoach.Api.csproj
COPY Api/ Api/
COPY ServiceDefaults/ ServiceDefaults/
RUN dotnet publish Api/MockInterviewCoach.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
# Container Apps sends traffic to this port (set targetPort 8080).
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "MockInterviewCoach.Api.dll"]

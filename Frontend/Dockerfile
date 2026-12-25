# Mock Interview Coach frontend (Blazor Server) — container image.
# Blazor Server needs a real server (SignalR over websockets), so it
# cannot go on Static Web Apps like SkinCheck's React frontend did.
# It runs as its own Container App next to the API.
# Build from the REPO ROOT:
#   docker build -f Frontend/Dockerfile -t mock-interview-coach-web .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Frontend/MockInterviewCoach.Web.csproj Frontend/
COPY ServiceDefaults/MockInterviewCoach.ServiceDefaults.csproj ServiceDefaults/
RUN dotnet restore Frontend/MockInterviewCoach.Web.csproj
COPY Frontend/ Frontend/
COPY ServiceDefaults/ ServiceDefaults/
RUN dotnet publish Frontend/MockInterviewCoach.Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "MockInterviewCoach.Web.dll"]

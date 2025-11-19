FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG PROJECT=src/services/IdentityService/Charisma.IdentityService.csproj
WORKDIR /src
COPY . .
RUN dotnet restore $PROJECT
RUN dotnet publish $PROJECT -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Charisma.IdentityService.dll"]



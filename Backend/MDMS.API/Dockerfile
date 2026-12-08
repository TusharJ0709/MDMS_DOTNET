FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Backend/MDMS.Domain/MDMS.Domain.csproj Backend/MDMS.Domain/
COPY Backend/MDMS.Application/MDMS.Application.csproj Backend/MDMS.Application/
COPY Backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj Backend/MDMS.Infrastructure/
COPY Backend/MDMS.API/MDMS.API.csproj Backend/MDMS.API/
RUN dotnet restore Backend/MDMS.API/MDMS.API.csproj

COPY Backend/ Backend/
RUN dotnet publish Backend/MDMS.API/MDMS.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "MDMS.API.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_HTTP_PORTS=8080
USER $APP_UID

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["src/SIMS.Web/SIMS.Web.csproj", "src/SIMS.Web/"]
RUN dotnet restore "src/SIMS.Web/SIMS.Web.csproj"
COPY . .
WORKDIR /src/src/SIMS.Web
RUN dotnet publish "SIMS.Web.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "SIMS.Web.dll"]

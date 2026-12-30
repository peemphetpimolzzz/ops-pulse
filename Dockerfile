FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/OpsPulse.Api/OpsPulse.Api.csproj src/OpsPulse.Api/
RUN dotnet restore src/OpsPulse.Api/OpsPulse.Api.csproj
COPY src/OpsPulse.Api/ src/OpsPulse.Api/
RUN dotnet publish src/OpsPulse.Api/OpsPulse.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080 \
    OPSPULSE_DB_PATH=/data/opspulse.db
RUN mkdir -p /data && useradd --create-home appuser && chown -R appuser:appuser /app /data
COPY --from=build /app/publish ./
USER appuser
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=5s --retries=3 \
  CMD curl -fsS http://127.0.0.1:8080/api/health || exit 1
ENTRYPOINT ["dotnet", "OpsPulse.Api.dll"]

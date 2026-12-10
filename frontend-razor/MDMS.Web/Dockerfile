FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY frontend-razor/ ./frontend-razor/
RUN dotnet publish frontend-razor/MDMS.Web/MDMS.Web.csproj -c Release -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /out .
ENTRYPOINT ["dotnet", "MDMS.Web.dll"]

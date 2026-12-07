FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props global.json ./
COPY shared/Auditoria/ shared/Auditoria/
COPY shared/Auditoria.Http/ shared/Auditoria.Http/
COPY integraciones/consultas-ordenes/ integraciones/consultas-ordenes/
COPY integraciones/anulacion-ordenes/ integraciones/anulacion-ordenes/
COPY microservices/ordenes/ microservices/ordenes/
RUN dotnet publish microservices/ordenes/AutoTallerPro.Ordenes.Api/AutoTallerPro.Ordenes.Api.csproj -c Release -o /out -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /out/ ./
USER $APP_UID
ENTRYPOINT ["dotnet", "AutoTallerPro.Ordenes.Api.dll"]

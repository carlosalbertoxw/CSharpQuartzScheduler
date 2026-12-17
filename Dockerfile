# Imagen para ejecutar el scheduler en Linux. Desde la raíz del repositorio:
#   docker build -t csharpquartzscheduler .
#   docker run --rm --name scheduler csharpquartzscheduler
# Detén el contenedor con "docker stop -t 30 scheduler": así las rutinas en curso tienen
# hasta 30 s para terminar (docker stop espera 10 s por defecto).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Primero solo lo necesario para restaurar: esta capa se reutiliza mientras no cambien las dependencias.
COPY global.json Directory.Build.props ./
COPY CSharpQuartzScheduler/CSharpQuartzScheduler.csproj CSharpQuartzScheduler/packages.lock.json CSharpQuartzScheduler/
RUN dotnet restore CSharpQuartzScheduler/CSharpQuartzScheduler.csproj --locked-mode

# .editorconfig participa en la compilación (EnforceCodeStyleInBuild).
COPY .editorconfig ./
COPY CSharpQuartzScheduler/ CSharpQuartzScheduler/
RUN dotnet publish CSharpQuartzScheduler/CSharpQuartzScheduler.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app ./

# La aplicación solo escribe en logs/ y reports/; el resto de /app queda de solo lectura para ella.
RUN mkdir logs reports && chown "$APP_UID" logs reports

# Usuario sin privilegios que traen las imágenes de .NET.
USER $APP_UID

# Forma exec: el proceso recibe SIGTERM directamente y hace el apagado ordenado.
ENTRYPOINT ["dotnet", "CSharpQuartzScheduler.dll"]

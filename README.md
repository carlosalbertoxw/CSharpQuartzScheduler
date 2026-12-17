# CSharpQuartzScheduler

Ejemplo profesional de automatización de tareas (rutinas) con [Quartz.NET](https://www.quartz-scheduler.net/) 4 sobre **.NET 10**, usando el *Generic Host*, inyección de dependencias, configuración externa y logging estructurado.

Proyecto hermano en Java: [JavaQuartzScheduler](https://github.com/carlosalbertoxw/JavaQuartzScheduler).

## Características

- **.NET 10 Worker** (`Microsoft.NET.Sdk.Worker`) con `Host.CreateApplicationBuilder`.
- **Quartz.NET 4**: el scheduler se registra vía DI y corre como *hosted service* con apagado ordenado (`WaitForJobsToComplete`).
- **Varias rutinas desde configuración**: cada entrada del arreglo `Routines` de `appsettings.json` crea un job y un trigger.
- **Validación al arrancar**: cron, zona horaria, servicio registrado e identidad única; un error de configuración detiene el host con un mensaje claro.
- **Logging estructurado** con Serilog a consola y archivo (rotación diaria, junto al ejecutable); cada línea de una ejecución lleva la rutina y el identificador de esa ejecución, y al terminar se registra la duración.
- **Ejecutable como servicio de Windows** sin cambios de código (`AddWindowsService`), con una cuenta sin privilegios, o en un contenedor Linux (`Dockerfile`).
- Job desacoplado de la lógica de negocio (`IRoutineService` como *keyed service*) para facilitar pruebas.
- `[DisallowConcurrentExecution]` para evitar solapamiento de ejecuciones de una misma rutina.
- Disparos perdidos (servicio detenido) se ignoran: se espera al siguiente disparo programado.
- Pruebas con xUnit v3 sobre Microsoft.Testing.Platform, incluidas las que componen el host con el `appsettings.json` real y las que ejecutan una rutina a través del scheduler.
- CI en GitHub Actions (Linux y Windows) que valida formato, compila y prueba; Dependabot propone actualizaciones mensuales y las de parche o menores se fusionan solas con el CI en verde.

## Requisitos

- [SDK de .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).
- Windows para instalarlo como servicio. Como aplicación de consola corre también en Linux y macOS, y en Linux también en Docker.
- Para abrir la solución (`CSharpQuartzScheduler.slnx`) en un IDE: Visual Studio 2022 17.13 o posterior, Visual Studio 2026,
  Rider o VS Code con C# Dev Kit.

## Estructura

```
.
├── CSharpQuartzScheduler/
│   ├── Program.cs                          # Composición del host: servicio de Windows, Serilog y Quartz
│   ├── RoutinesServiceCollectionExtensions.cs # AddRoutines(): servicios, opciones validadas, jobs y triggers
│   ├── appsettings.json                    # Rutinas, reportes y logging
│   ├── appsettings.Development.json        # Logging en nivel Debug para desarrollo
│   ├── packages.lock.json                  # Versiones exactas de las dependencias, también las transitivas
│   ├── Properties/
│   │   └── launchSettings.json             # `dotnet run` arranca en entorno Development
│   ├── Configuration/
│   │   ├── RoutineOptions.cs               # Opciones tipadas (arreglo "Routines")
│   │   ├── RoutinesOptionsValidator.cs     # Validación de cron, zona horaria, servicio, etc.
│   │   └── ReportsOptions.cs               # Opciones de las rutinas de reportes (sección "Reports")
│   ├── Jobs/
│   │   └── RoutineJob.cs                   # IJob: resuelve el servicio y maneja errores/cancelación
│   └── Services/
│       ├── IRoutineService.cs              # Contrato de la lógica de negocio
│       ├── ExampleRoutineService.cs        # Rutina mínima de ejemplo ("Example")
│       ├── DailyReportService.cs           # Genera un reporte de texto ("DailyReport")
│       └── ReportCleanupService.cs         # Borra reportes antiguos ("ReportCleanup")
├── CSharpQuartzScheduler.Tests/            # Pruebas (xUnit v3 + NSubstitute)
├── .github/
│   ├── workflows/build.yml                 # CI: formato, compilación y pruebas en Linux y Windows
│   ├── workflows/dependabot-automerge.yml  # Auto-merge de parches y menores de Dependabot
│   └── dependabot.yml                      # Actualizaciones mensuales de NuGet y GitHub Actions
├── docs/adr/                               # Decisiones de arquitectura
├── CSharpQuartzScheduler.slnx              # Solución (formato XML)
├── Directory.Build.props                   # Propiedades comunes; advertencias y estilo rompen el build
├── global.json                             # SDK de .NET 10 y runner de pruebas (Microsoft.Testing.Platform)
├── Dockerfile, .dockerignore               # Imagen para ejecutar en Linux
├── .editorconfig                           # Estilo de código
└── LICENSE                                 # Licencia MIT
```

## Cómo funciona

```
appsettings.json ("Routines")
        │  una entrada por rutina
        ▼
AddRoutines() ── valida opciones ──► registra en Quartz: JobKey (Group.Name) + trigger cron
        │                          (el JobDataMap guarda la clave "Service")
        ▼
Quartz dispara ──► RoutineJob ──► resuelve IRoutineService por su clave ──► RunAsync()
```

1. Al arrancar, `RoutinesOptionsValidator` revisa todas las rutinas (incluso las deshabilitadas). Si algo está mal, el host no inicia y el log muestra todos los errores juntos.
2. Por cada rutina con `Enabled: true` se registra un job de tipo `RoutineJob` y un trigger cron en la zona horaria configurada.
3. En cada disparo, Quartz crea un scope de DI, instancia `RoutineJob` y este resuelve el servicio indicado en `Service`.

### Manejo de errores y apagado

| Situación                          | Comportamiento                                                                                  |
|------------------------------------|-------------------------------------------------------------------------------------------------|
| La rutina lanza una excepción      | `RoutineJob` la relanza como `JobExecutionException` (con la duración y el identificador de la ejecución en el mensaje) y Quartz la registra una sola vez como `Error`, con la clave del job. No hay reintento inmediato: el siguiente disparo del cron vuelve a intentarlo. |
| Una ejecución sigue en curso al llegar el siguiente disparo | `[DisallowConcurrentExecution]` evita el solapamiento: el disparo se retrasa hasta que termine la ejecución actual y, si se retrasa más del umbral de *misfire* de Quartz (60 s), se omite. |
| El servicio estuvo detenido        | Los disparos perdidos se ignoran (`DoNothing`); la rutina corre en su siguiente horario.        |
| `Ctrl+C` o detener el servicio     | Se cancela el `CancellationToken` y se espera a que las rutinas en curso terminen.              |

## Ejecución

```bash
dotnet run --project CSharpQuartzScheduler
```

Detén el proceso con `Ctrl+C`: espera a que los jobs en curso terminen antes de salir.

`dotnet run` usa `Properties/launchSettings.json`, que activa el entorno `Development` y con él `appsettings.Development.json` (logs en nivel `Debug`).

## Rutinas incluidas

| Rutina          | Servicio (clave)                         | Cuándo corre                                        | Qué hace                                                        |
|-----------------|------------------------------------------|-----------------------------------------------------|-----------------------------------------------------------------|
| `Example`       | `ExampleRoutineService` (`Example`)      | Cada minuto (UTC)                                   | Ejemplo mínimo: registra inicio y fin.                          |
| `DailyReport`   | `DailyReportService` (`DailyReport`)     | Lunes a viernes a las 7:00, `America/Mexico_City`   | Escribe `reports/report-<fecha>.txt` con un resumen del equipo. |
| `ReportCleanup` | `ReportCleanupService` (`ReportCleanup`) | Todos los días a las 3:30 (UTC)                     | Borra los `report-*.txt` con más de `RetentionDays` días.       |

Las dos rutinas de reportes muestran cómo un servicio recibe su propia configuración (`IOptions<ReportsOptions>`) y otras dependencias (`TimeProvider`, que permite fijar la hora en las pruebas). La limpieza solo borra archivos con el prefijo `report-`; cualquier otro archivo de la carpeta se conserva.

Para verlas correr sin esperar, sobrescribe el cron desde la línea de comandos (el índice es la posición en el arreglo `Routines`):

```bash
dotnet run --project CSharpQuartzScheduler -- --Routines:1:CronExpression "0/5 * * ? * *" --Routines:2:CronExpression "2/5 * * ? * *"
```

## Configuración

Cualquier valor puede sobrescribirse con variables de entorno (`Routines__0__Enabled=false`) o argumentos de línea de comandos (`--Routines:0:Enabled false`).

### `Routines`

Cada elemento del arreglo es una rutina:

| Clave            | Descripción                                                              |
|------------------|--------------------------------------------------------------------------|
| `Name`           | Nombre lógico del job (único dentro de su grupo). Obligatorio.           |
| `Group`          | Grupo de Quartz para job y trigger. Por defecto `Routines`.              |
| `Service`        | Clave del `IRoutineService` registrado con `AddKeyedScoped`. Obligatorio. |
| `CronExpression` | Cron de Quartz (6-7 campos). `0 * * ? * *` = cada minuto. Obligatorio.   |
| `TimeZone`       | Zona horaria (ID de Windows o IANA). Vacío = UTC.                        |
| `Enabled`        | `false` para no programar la rutina. Por defecto `true`.                 |

> El cron de Quartz usa el formato `segundo minuto hora díaMes mes díaSemana [año]`, distinto del cron de Unix. Prueba expresiones en [freeformatter.com/cron-expression-generator-quartz](https://www.freeformatter.com/cron-expression-generator-quartz.html).

Ejemplos:

| Expresión             | Significado                              |
|-----------------------|------------------------------------------|
| `0 * * ? * *`         | Cada minuto                              |
| `0 0/15 * ? * *`      | Cada 15 minutos                          |
| `0 0 7 ? * MON-FRI`   | Lunes a viernes a las 7:00               |
| `0 30 3 * * ?`        | Todos los días a las 3:30                |
| `0 0 9 1 * ?`         | El día 1 de cada mes a las 9:00          |

### `Reports`

Configura las rutinas de reportes:

| Clave           | Descripción                                                     |
|-----------------|-----------------------------------------------------------------|
| `Directory`     | Carpeta de reportes. Relativa = junto al ejecutable.            |
| `RetentionDays` | Días que se conservan los reportes antes de borrarlos (1-3650). |

### `Serilog`

- Los logs se escriben en consola y en `logs/scheduler-<fecha>.log` junto al ejecutable (también al correr como servicio), con rotación diaria y 14 archivos de retención.
- Cada línea escrita durante una ejecución incluye la rutina que la generó (propiedad `Routine`, p. ej. `Reports.DailyReport`) y el identificador de esa ejecución (`FireInstanceId`), útil cuando varias rutinas corren a la vez o para seguir una ejecución concreta.
- Al terminar cada ejecución, `RoutineJob` registra `Rutina completada en <n> ms.` (o la cancelación por apagado).
- Cuando una rutina falla, el error lo registra Quartz (`Quartz.Core.JobRunShell`) con la excepción completa, cuyo mensaje incluye la duración y el `FireInstanceId`; `RoutineJob` no lo repite.

## Agregar una rutina

1. Crea una clase que implemente `IRoutineService` con tu lógica en `RunAsync` y una constante `Key` (ver `DailyReportService` como guía):
   ```csharp
   public sealed class MiRutinaService : IRoutineService
   {
       public const string Key = "MiRutina";

       public async Task RunAsync(CancellationToken cancellationToken)
       {
           // Tu lógica aquí; pasa el cancellationToken a las llamadas asíncronas, por ejemplo:
           await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
       }
   }
   ```
   Las advertencias rompen el build: un método `async` sin ningún `await` no compila (CS1998). Si tu lógica es
   síncrona, quita `async` y devuelve `Task.CompletedTask`, como `ReportCleanupService`.
2. Regístrala con su clave en `AddRoutines` (`RoutinesServiceCollectionExtensions.cs`):
   ```csharp
   services.AddKeyedScoped<IRoutineService, MiRutinaService>(MiRutinaService.Key);
   ```
3. Agrega una entrada en `Routines`:
   ```json
   {
     "Name": "MiRutina",
     "Group": "Routines",
     "Service": "MiRutina",
     "CronExpression": "0 0 7 ? * MON-FRI",
     "TimeZone": "America/Mexico_City"
   }
   ```
4. Agrega pruebas en `CSharpQuartzScheduler.Tests` (ver `ReportServicesTests` como guía).

Si la clave de `Service` no coincide con ningún servicio registrado, la aplicación no arranca e indica cuál falta.

## Pruebas

```bash
dotnet test
```

| Archivo                            | Qué cubre                                                                  |
|------------------------------------|----------------------------------------------------------------------------|
| `RoutineJobTests.cs`               | Resolución del servicio, errores, cancelación y clave faltante.            |
| `RoutinesOptionsValidatorTests.cs` | Cron, zona horaria, servicio no registrado, duplicados y UTC por defecto.  |
| `ReportServicesTests.cs`           | Generación de reportes y limpieza por antigüedad.                          |
| `RoutinesRegistrationTests.cs`     | El `appsettings.json` real es válido y crea un trigger por rutina.         |
| `RoutineExecutionTests.cs`         | Una rutina disparada corre su servicio y se interrumpe sin error, con el scheduler real. |

`global.json` indica a `dotnet test` que use Microsoft.Testing.Platform (requerido por xUnit v3).

El estilo de `.editorconfig` se aplica al compilar (`EnforceCodeStyleInBuild`) y cualquier advertencia rompe el build. Para revisar o corregir el formato:

```bash
dotnet format --verify-no-changes
dotnet format
```

El workflow `.github/workflows/build.yml` restaura con `--locked-mode`, valida el formato, compila y ejecuta las pruebas en Linux y Windows en cada push a `master` y en cada pull request. Los dos jobs (`build (ubuntu-latest)` y `build (windows-latest)`) son checks obligatorios para fusionar en `master`.

### Dependencias

- El proyecto principal tiene un `packages.lock.json` con las versiones exactas, también las transitivas. Si cambias uno de sus `PackageReference`, ejecuta `dotnet restore` y versiona el lock file actualizado; el CI falla si no coinciden. El proyecto de pruebas no tiene lock file: incluiría las dependencias del proyecto principal, y Dependabot no lo actualiza cuando sube un paquete de ese proyecto.
- Dependabot propone una vez al mes un PR con los parches y versiones menores (NuGet y GitHub Actions). `dependabot-automerge.yml` activa el auto-merge en esos PR, que se fusionan solos cuando el CI está en verde; cada versión mayor llega en su propio PR para revisarla a mano.
- `Microsoft.Extensions.*`, `Serilog.Extensions.Hosting` y `Serilog.Settings.Configuration` siguen la versión mayor de .NET, así que Dependabot no propone sus versiones mayores mientras el proyecto apunte a `net10.0`.

## Instalar como servicio de Windows

El servicio se instala en `C:\Program Files`, donde solo los administradores pueden modificar archivos, y corre con su propia cuenta virtual (`NT SERVICE\CSharpQuartzScheduler`), sin privilegios de administrador. Esa cuenta solo puede escribir en `logs` y `reports`. No lo instales en una carpeta creada en la raíz de `C:` (por ejemplo `C:\Scheduler`): hereda permisos que dejan a cualquier usuario del equipo modificar el ejecutable o la configuración.

En una consola de PowerShell como administrador:

```powershell
$dir = "C:\Program Files\CSharpQuartzScheduler"
dotnet publish CSharpQuartzScheduler -c Release -o $dir
New-Service -Name CSharpQuartzScheduler -BinaryPathName "`"$dir\CSharpQuartzScheduler.exe`"" -StartupType Automatic
sc.exe config CSharpQuartzScheduler obj= "NT SERVICE\CSharpQuartzScheduler"
New-Item -ItemType Directory -Force "$dir\logs", "$dir\reports" | Out-Null
icacls "$dir\logs" /grant "NT SERVICE\CSharpQuartzScheduler:(OI)(CI)M"
icacls "$dir\reports" /grant "NT SERVICE\CSharpQuartzScheduler:(OI)(CI)M"
sc.exe failure CSharpQuartzScheduler reset= 86400 actions= restart/10000/restart/60000
sc.exe start CSharpQuartzScheduler
```

- `New-Service` guarda la ruta del ejecutable entre comillas; sin ellas, una ruta con espacios como `C:\Program Files\...` podría hacer que Windows ejecute otro programa. `sc.exe config ... obj=` cambia la cuenta de *LocalSystem* (la de por defecto) a la cuenta virtual del servicio.
- Los logs y reportes quedan en `C:\Program Files\CSharpQuartzScheduler\logs` y `...\reports`.
- `sc.exe failure` reinicia el servicio si el proceso termina de forma inesperada: a los 10 s la primera vez y cada minuto a partir de la segunda; el contador se reinicia tras un día sin fallos. Una configuración inválida hace que el proceso termine con código `1`; si Windows lo cuenta como fallo, se reintenta con la misma pauta y cada intento registra el error en el log.
- Para cambiar la configuración, edita `appsettings.json` en la carpeta de instalación (requiere administrador) y reinicia el servicio.

Para detenerlo o desinstalarlo:

```powershell
sc.exe stop CSharpQuartzScheduler
sc.exe delete CSharpQuartzScheduler
```

## Ejecutar en Docker

El `Dockerfile` compila en una etapa con el SDK y ejecuta con la imagen de runtime de .NET, como el usuario sin privilegios `app`:

```bash
docker build -t csharpquartzscheduler .
docker run --rm --name scheduler csharpquartzscheduler
docker stop -t 30 scheduler
```

- Los logs se ven con `docker logs scheduler`. Dentro del contenedor también se escriben en `/app/logs`, y los reportes en `/app/reports`; monta volúmenes en esas rutas si quieres conservarlos.
- `docker stop` envía `SIGTERM`: el host cancela las rutinas en curso y espera a que terminen. `-t 30` les da hasta 30 s (por defecto Docker espera 10 s).
- La configuración se sobrescribe con variables de entorno, por ejemplo `docker run -e Routines__0__Enabled=false ...`.

## Decisiones de diseño

Las decisiones de arquitectura (almacén en memoria, disparos perdidos, job genérico) están en [`docs/adr/`](docs/adr/).

## Licencia

[MIT](LICENSE).

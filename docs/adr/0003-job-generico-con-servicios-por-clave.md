# 3. Un job genérico que ejecuta servicios por clave

- **Estado:** Aceptada
- **Fecha:** 2026-09-22

## Contexto

Cada rutina tiene su propia lógica de negocio y su propio horario, y se quiere agregar o desactivar rutinas cambiando solo la configuración. La lógica debe poder probarse sin levantar Quartz.

## Decisión

Usar un único `IJob`, `RoutineJob`, que lee del `JobDataMap` la clave de un `IRoutineService`, lo resuelve con `GetRequiredKeyedService` y le delega el trabajo. Cada servicio se registra con `AddKeyedScoped` y una constante `Key`, y cada entrada de `Routines` indica en `Service` qué clave ejecutar.

## Alternativas consideradas

- **Una clase `IJob` por rutina:** es el uso más directo de Quartz. Se descartó porque cada rutina repetiría el manejo de errores, de cancelación y de logging, y la lógica de negocio quedaría acoplada a la API de Quartz, lo que dificulta probarla de forma aislada.

## Consecuencias

- Los servicios son clases simples que se prueban con una llamada a `RunAsync`, y `RoutineJob` concentra el comportamiento común: concurrencia, cancelación, logging y conversión de errores.
- Una clave mal escrita en la configuración solo se detectaría al disparar la rutina. Por eso `RoutinesOptionsValidator` comprueba al arrancar que cada `Service` esté registrado.
- Agregar una rutina requiere dos pasos: registrar el servicio con su clave y añadir la entrada en `appsettings.json`.

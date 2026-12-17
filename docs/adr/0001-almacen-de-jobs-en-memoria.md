# 1. Almacén de jobs en memoria

- **Estado:** Aceptada
- **Fecha:** 2026-09-22

## Contexto

Quartz.NET guarda jobs, triggers y el estado de cada disparo en un *job store*. Las rutinas de este proyecto se definen por completo en `appsettings.json` y se vuelven a registrar en cada arranque, así que no hay información que deba sobrevivir a un reinicio. El servicio corre en una sola máquina.

## Decisión

Usar el almacén por defecto de Quartz.NET, en memoria (`RAMJobStore`), y no configurar ningún otro.

## Alternativas consideradas

- **Almacén en base de datos (`AdoJobStore`):** conserva el estado entre reinicios y permite un clúster de varias instancias con un solo disparo por rutina. Se descartó porque exige una base de datos y sus migraciones, una cadena de conexión con credenciales y más configuración, para un beneficio que este proyecto no necesita.

## Consecuencias

- Arrancar no depende de ningún servicio externo, y la configuración es la única fuente de verdad.
- Lo que pasó mientras el servicio estaba detenido no se conoce al arrancar: los disparos perdidos se tratan según el [ADR 2](0002-disparos-perdidos-se-ignoran.md).
- Ejecutar dos instancias a la vez duplica las ejecuciones. Si alguna vez hace falta alta disponibilidad, hay que revisar esta decisión.

# 2. Los disparos perdidos se ignoran

- **Estado:** Aceptada
- **Fecha:** 2026-09-22

## Contexto

Un disparo se pierde (*misfire*) cuando el servicio estuvo detenido a la hora programada o cuando una ejecución anterior de la misma rutina sigue en curso más allá del umbral de Quartz (60 s). Cada trigger cron necesita una política para ese caso.

## Decisión

Usar `CronTriggerMisfireInstruction.DoNothing`: el disparo perdido se descarta y la rutina corre en su siguiente horario.

## Alternativas consideradas

- **`FireOnceNow`:** ejecuta una vez en cuanto sea posible. Se descartó porque las rutinas dependen de la hora: un reporte de las 7:00 generado a las 15:00 tras un reinicio confunde más de lo que ayuda, y la limpieza de reportes vuelve a correr al día siguiente sin perder nada.
- **Política inteligente por defecto (`SmartPolicy`):** para triggers cron equivale a `FireOnceNow`, por lo que se descartó por la misma razón.

## Consecuencias

- Un reinicio nunca provoca una ráfaga de ejecuciones atrasadas.
- Si una ejecución perdida sí importa, hay que lanzarla a mano. Una rutina que no pueda perder ejecuciones necesita otra política, configurada para esa rutina.

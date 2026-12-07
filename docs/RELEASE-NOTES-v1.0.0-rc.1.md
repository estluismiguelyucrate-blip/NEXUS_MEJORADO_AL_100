# NEXUS v1.0.0-rc.1

Primera Release Candidate preparada para pruebas externas en Windows.

## Funcionalidades disponibles

- Aplicación Windows Forms con tres cazadores, tres mazmorras, jefes, enemigos, trampas, habilidades y niveles de dificultad.
- Progresión del perfil y expedición guardadas en SQL Server: mapa, posición, checkpoint, vidas, puntaje, fragmentos, enemigos, trampas y progreso del cazador.
- Guardado manual y automático, continuación de expedición y vista de perfil.

## Mejoras de RC1

- Guardado y borrado transaccionales para evitar cambios parciales.
- Lectura consistente de la expedición durante escrituras concurrentes.
- Reversión de recompensas en memoria cuando falla la persistencia SQL.
- Suite de verificación repetible; 7/7 escenarios SQL pasaron en SQL Server Express con base temporal eliminada al finalizar.
- Guía de instalación, compilación, configuración SQL y pruebas QA en `README.md` y `docs/PRUEBAS.md`.

## Requisitos

Windows, .NET 10 Desktop Runtime, SQL Server LocalDB o SQL Server Express iniciado. La aplicación necesita permisos para crear `NexusCopyDb` y sus tablas la primera vez. Para compilar: Visual Studio con .NET 10 o .NET 10 SDK y Git.

## Limitaciones conocidas y pruebas pendientes

- Una sola cuenta/perfil (`ProfileId=1`) y una expedición activa por base de datos.
- Las pruebas SQL aprobadas son de integración y no sustituyen la demostración visual de cierre/reapertura del juego.
- Falta completar el recorrido de límites de selección en la interfaz y guardar, cerrar, volver a iniciar y reanudar visualmente. Seguimiento: [Issue #4](https://github.com/estluismiguelyucrate-blip/NEXUS_MEJORADO_AL_100/issues/4).

## Repetir pruebas SQL

Desde la raíz del repositorio, con SQL Server Express iniciado:

```powershell
dotnet run --project .\tests\ManualSqlVerification\ManualSqlVerification.csproj --configuration Release
```

La herramienta crea y elimina una base temporal propia y no utiliza la base de juego `NexusCopyDb`.


# Pruebas y depuración de Nexus Copy

Rama de trabajo: `testing-debugging`  
Método seleccionado: `ProgressStore.DeleteExpedition()`  

## Cambio funcional

`DeleteExpedition` elimina el guardado activo de `ExpeditionSave` y las filas asociadas de fragmentos, enemigos y trampas. Antes ejecutaba cuatro instrucciones `DELETE` en una sola llamada, pero sin una transacción explícita: si una instrucción fallaba después de que otra hubiera terminado, la base podía conservar un guardado incompleto.

Ahora inicia una transacción SQL, ejecuta los cuatro borrados en ella y confirma únicamente después de completarlos. Si ocurre una excepción, intenta el rollback de forma explícita. Si el rollback también falla, conserva ese error como dato secundario sin reemplazar el error que originó la operación. El método no tiene parámetros. Si tiene éxito, no devuelve valor y `SqlAvailable` queda en `true`; si falla por un error SQL, establece `SqlAvailable` en `false` y comunica el error con las instrucciones de conexión existentes.

Antes:

```csharp
using var connection = OpenDatabase();
using var command = new SqlCommand(
    "DELETE dbo.ExpeditionSave WHERE ProfileId=1; " +
    "DELETE dbo.ExpeditionShardSave WHERE ProfileId=1; " +
    "DELETE dbo.ExpeditionEnemySave WHERE ProfileId=1; " +
    "DELETE dbo.ExpeditionTrapSave WHERE ProfileId=1;",
    connection);
command.ExecuteNonQuery();
SqlAvailable = true;
```

Después:

```csharp
using var connection = OpenDatabase();
using var transaction = connection.BeginTransaction();
using var command = new SqlCommand(
    "DELETE dbo.ExpeditionSave WHERE ProfileId=1; " +
    "DELETE dbo.ExpeditionShardSave WHERE ProfileId=1; " +
    "DELETE dbo.ExpeditionEnemySave WHERE ProfileId=1; " +
    "DELETE dbo.ExpeditionTrapSave WHERE ProfileId=1;",
    connection, transaction);
command.ExecuteNonQuery();
transaction.Commit();
SqlAvailable = true;
```

## Consistencia de guardado y recuperación

`SaveExpedition` actualiza la fila principal, borra y reconstruye sus colecciones secundarias dentro de una sola transacción. Un fallo al insertar un fragmento, enemigo o trampa no debe dejar el estado nuevo parcialmente aplicado: el rollback debe conservar la versión previa completa. `LoadExpedition` ahora usa una transacción de aislamiento `Serializable` para leer fila principal y colecciones como una sola vista, evitando combinar generaciones del guardado durante una escritura concurrente.

`ProgressStore.Complete` calcula y comprueba los nuevos contadores antes de asignarlos al perfil en memoria. Si falla `Save`, restaura experiencia, créditos, victorias y récord al valor anterior. El juego deja el jefe disponible para reintentar la recompensa si el guardado SQL falla. El caso `MEMORY-ROLLBACK-01` de esta matriz ya reprodujo el fallo con SQL Server y confirmó la reversión.

## Límite de perfil

El esquema impone `ProfileId = 1` mediante clave primaria y restricciones CHECK. La aplicación conserva un perfil y una expedición activa por base de datos, no una cuenta separada por jugador de Windows. Varias personas conectadas a la misma base compartirían progreso. Una versión multiusuario requiere migrar claves y relaciones, quitar la restricción de perfil fijo y recibir el identificador de jugador en cada operación de `ProgressStore`.

## Casos de prueba

| ID | Caso | Preparación y pasos | Resultado esperado | Resultado |
|---|---|---|---|---|
| INPUT-01 | Selecciones fuera de rango | Navegar por cazadores, mazmorras y dificultades con teclado y botones | La selección permanece dentro de los elementos de los catálogos; la aplicación no lanza una excepción. | Pendiente de demostración de interfaz. |
| SAVE-01 | Guardar una partida | Guardar el estado de una expedición | La fila principal y sus colecciones se escriben correctamente. | Aprobado con `ProgressStore.SaveExpedition` en SQL Express. |
| LOAD-01 | Recuperar una partida | Leer el guardado desde un proceso nuevo | Se recuperan mapa, posición, checkpoint, puntaje, vidas, jefe, fragmentos, enemigos y trampas. | Aprobado a nivel SQL desde un proceso independiente. La reapertura de la interfaz no se usó en esta prueba. |
| DELETE-01 | Borrar atómicamente | Crear una partida con datos relacionados y ejecutar `ProgressStore.DeleteExpedition()` | El borrado completo se confirma o todos los registros permanecen. | Aprobado con fallo inducido y rollback. |
| SQL-ERR-01 | Servidor detenido | Configurar una instancia inexistente e intentar cargar | La aplicación comunica el fallo y actualiza el estado SQL. | Aprobado: error controlado y `SqlAvailable=false`. |
| SQL-ERR-02 | Fallo durante el borrado | En una base de prueba, provocar error tras el borrado principal | La transacción no confirma un borrado parcial. | Aprobado con trigger SQL de fallo. |
| SAVE-ATOMIC-01 | Fallo durante una sustitución | Guardar versión conocida y provocar clave duplicada al insertar una fila secundaria | Encabezado y colecciones anteriores se conservan íntegros. | Aprobado con violación de clave primaria inducida. |
| LOAD-CONSISTENT-01 | Carga durante escritura | Leer desde otro proceso mientras una transacción reemplaza la expedición | La lectura espera el commit y devuelve una versión completa. | Aprobado: esperó el commit y leyó puntuación 200, fragmentos 8 y 9, enemigo en X=250 y fase de trampa 5. |
| MEMORY-ROLLBACK-01 | Error al persistir la recompensa | Provocar error SQL al actualizar el perfil durante una recompensa | XP, créditos, victorias y récord en memoria conservan el valor previo. | Aprobado con trigger SQL de fallo; la fila SQL también conservó los valores previos. |
| PROFILE-01 | Perfil fijo | Intentar crear un perfil adicional | SQL rechaza `ProfileId=2`; la aplicación sigue siendo de perfil único. | Aprobado: restricción CHECK rechazó el id 2. |

## Estado de ejecución

La corrección inicial está en el commit `99a46c34eb7b35bcf742ae920452c1d5b59f72d2` de la rama `testing-debugging`. GitHub Actions ejecutó el workflow `Nexus Copy CI` en esa rama (run 45355839846) y completó correctamente restauración, compilación Release, publicación Windows y carga del artefacto. Esto valida la compilación y el empaquetado, no los casos manuales de interfaz ni conexión SQL.

La ampliación de consistencia se integró en `main` con el commit `e2779bfff459d21de2f735eb55a253b95f844632`. GitHub Actions run `47717434903` terminó correctamente y generó el artefacto `NexusCopy-Windows`. El run valida restauración, compilación Release y publicación del ejecutable; no ejecuta los escenarios manuales SQL descritos abajo.

## Integración

El pull request #1 se integró en `main` mediante squash después de la compilación correcta de GitHub Actions. Commit integrado: `e81c82352cd9d8d980bd5427ff882d6ca0658727`.

## Estado de escenarios SQL

El 6 de diciembre de 2026 se ejecutó `tests/ManualSqlVerification/ManualSqlVerification.csproj` contra `DESKTOP-8OL3SHN\\SQLEXPRESS`, usando una base temporal `NexusCopyDb_ManualVerification_20261206_1`. El verificador invocó los métodos reales de `ProgressStore` y usó triggers y errores SQL controlados para inducir fallos. Resultado: 7/7 casos SQL aprobados. La base temporal se eliminó al finalizar y se confirmó que ya no existía. La base de juego `NexusCopyDb` no se usó.

Para repetir el conjunto en una instancia SQL Server Express local, desde la raíz del repositorio ejecuta:

```powershell
dotnet run --project .\\tests\\ManualSqlVerification\\ManualSqlVerification.csproj --configuration Release
```

Este resultado cubre persistencia, rollback, consistencia concurrente, error de conexión y el límite de perfil. `INPUT-01` y la secuencia visual de cerrar y reabrir NEXUS son pruebas de interfaz independientes y no se cuentan dentro del 7/7 de SQL.


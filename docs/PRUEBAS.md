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

`ProgressStore.Complete` calcula y comprueba los nuevos contadores antes de asignarlos al perfil en memoria. Si falla `Save`, restaura experiencia, créditos, victorias y récord al valor anterior. El juego deja el jefe disponible para reintentar la recompensa si el guardado SQL falla. Estas garantías requieren probarse contra SQL Server; se describen como comportamiento implementado, no como resultado de pruebas manuales.

## Límite de perfil

El esquema impone `ProfileId = 1` mediante clave primaria y restricciones CHECK. La aplicación conserva un perfil y una expedición activa por base de datos, no una cuenta separada por jugador de Windows. Varias personas conectadas a la misma base compartirían progreso. Una versión multiusuario requiere migrar claves y relaciones, quitar la restricción de perfil fijo y recibir el identificador de jugador en cada operación de `ProgressStore`.

## Casos de prueba

| ID | Caso | Preparación y pasos | Resultado esperado |
|---|---|---|---|
| INPUT-01 | Selecciones fuera de rango | Navegar por cazadores, mazmorras y dificultades con teclado y botones | La selección permanece dentro de los elementos de los catálogos; la aplicación no lanza una excepción. |
| SAVE-01 | Guardar una partida | Iniciar una expedición, recoger un fragmento y guardar con F5 | `ExpeditionSave` y sus filas de fragmentos, enemigos y trampas reflejan el estado guardado. |
| LOAD-01 | Recuperar una partida | Cerrar la ventana de juego con Esc, volver al menú y seleccionar Continuar; para la demostración completa, cerrar y reabrir la app antes de Continuar | Se recuperan mapa, posición, checkpoint, puntaje, vidas, jefe, fragmentos, enemigos y trampas. |
| DELETE-01 | Borrar atómicamente | Crear una partida con datos relacionados y ejecutar `ProgressStore.DeleteExpedition()` | Al terminar, no quedan filas del perfil en ninguna de las cuatro tablas. La llamada usa una única transacción. |
| SQL-ERR-01 | Servidor detenido | Detener LocalDB o configurar una instancia inexistente; intentar cargar o guardar desde el menú | NEXUS muestra el error documentado, actualiza el estado de SQL y no confirma un guardado que no ocurrió. |
| SQL-ERR-02 | Fallo durante el borrado | En una base de prueba, provocar una restricción o error en una de las tablas durante el borrado | La transacción no confirma un borrado parcial; al consultar de nuevo, la operación queda revertida. |
| SAVE-ATOMIC-01 | Fallo durante una sustitución | Guardar una versión conocida y luego provocar un error al insertar una fila secundaria | La consulta posterior muestra completa la versión anterior, sin mezclar encabezado nuevo con colecciones incompletas. |
| LOAD-CONSISTENT-01 | Carga durante escritura | Desde dos conexiones, repetir carga mientras otra sesión guarda una expedición | Cada carga devuelve íntegra la versión previa o posterior, sin combinar colecciones de ambas. |
| MEMORY-ROLLBACK-01 | Error al persistir la recompensa | Desconectar SQL al completar un jefe y revisar el perfil y la escena | XP, créditos, victorias y récord en memoria conservan el valor previo; el jefe queda disponible para reintento. |
| PROFILE-01 | Perfil fijo | Intentar crear un perfil adicional y revisar las restricciones del esquema | Se confirma que solo existe `ProfileId = 1`; las cuentas múltiples no están soportadas. |

## Estado de ejecución

La corrección está en el commit `99a46c34eb7b35bcf742ae920452c1d5b59f72d2` de la rama `testing-debugging`. GitHub Actions ejecutó el workflow `Nexus Copy CI` en la rama `testing-debugging` (run 45355839846) y completó correctamente restauración, compilación Release, publicación Windows y carga del artefacto. Esto valida la compilación y el empaquetado, no los casos de interfaz ni la conexión a SQL Server. No se marca como aprobada una prueba que no se haya ejecutado.

La ampliación de consistencia se integró en `main` con el commit `e2779bfff459d21de2f735eb55a253b95f844632`. GitHub Actions run `47717434903` terminó correctamente y generó el artefacto `NexusCopy-Windows`. El run valida restauración, compilación Release y publicación del ejecutable; no ejecuta los escenarios manuales SQL descritos abajo.

## Integración

El pull request #1 se integró en `main` mediante squash después de la compilación correcta de GitHub Actions. Commit integrado: `e81c82352cd9d8d980bd5427ff882d6ca0658727`. Los casos manuales de base de datos siguen pendientes.

## Estado de escenarios SQL

`DELETE-01`, `SQL-ERR-01`, `SQL-ERR-02`, `SAVE-ATOMIC-01` y `LOAD-CONSISTENT-01` requieren una instancia SQL Server y una falla inducida o escritura concurrente; siguen pendientes de ejecución. `MEMORY-ROLLBACK-01` también requiere reproducir una caída de conexión durante la recompensa. `PROFILE-01` documenta una limitación del esquema; no acredita soporte multiusuario. No se informan como aprobados ni se simulan resultados.


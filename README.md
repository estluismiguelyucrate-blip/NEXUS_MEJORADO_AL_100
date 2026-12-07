# Nexus Copy

Proyecto independiente de **NEXUS**, concebido como una aventura 2D de cazadores y mazmorras: exploración, combate, progresión de rango, personajes y jefes. Esta copia tiene su propio proyecto, menú y catálogo de mapas para evolucionar sin alterar la aplicación principal.

## Ejecutar

Requiere Windows, el SDK de .NET 10 con Windows Forms y una instancia de SQL Server LocalDB o SQL Server Express en ejecución. Clona el repositorio y ejecuta la restauración desde la carpeta recién creada (la misma que contiene `NexusCopy.sln`):

```powershell
git clone https://github.com/estluismiguelyucrate-blip/NEXUS_MEJORADO_AL_100.git
cd NEXUS_MEJORADO_AL_100
dotnet restore .\NexusCopy.sln
dotnet run --project .\NexusCopia.csproj
```

En Visual Studio usa **Archivo → Abrir → Proyecto o solución** y selecciona `NexusCopy.sln` en la carpeta que acabas de clonar. Espera a que termine la restauración y ejecuta el proyecto `NexusCopia` con la configuración `Release | Any CPU`. No abras una carpeta antigua desde Descargas: Visual Studio conserva la última ruta aunque el repositorio se haya clonado en otro lugar.

Si Visual Studio muestra `NETSDK1004` o no encuentra `NexusCopia.exe`, abre una terminal en la carpeta que contiene `NexusCopy.sln` y ejecuta:

```powershell
dotnet restore .\NexusCopy.sln
dotnet build .\NexusCopy.sln --configuration Release
dotnet run --project .\NexusCopia.csproj --configuration Release
```

Para generar una carpeta ejecutable de entrega (requiere el runtime de escritorio .NET 10 en el equipo destino):

```powershell
dotnet publish .\NexusCopia.csproj --configuration Release --output .\artifacts\NexusCopy
```

Después inicia `artifacts\NexusCopy\NexusCopia.exe`.


Controles: `A/D` o flechas para moverse, `Espacio/W` para saltar, `J/X` para la habilidad y `F5` para guardar la partida en SQL. `Esc` guarda y vuelve al menú. En el menú, `V` cambia Recluta, Cazador y Monarca; las flechas recorren las mazmorras y `C` cambia de cazador. **Continuar** reanuda la última expedición guardada; **Progreso** abre el perfil SQL.

## Sistemas jugables

- Menú principal con fondo reactivo al puntero, paneles de selección para mostrar el cazador, su clase y habilidad, y la mazmorra, su jefe y sus ataques. Los botones conservan etiquetas de acción: **Cambiar cazador** y **Cambiar mazmorra**.
- Accesos directos de inicio para dificultad, continuar partida SQL, progreso del cazador, configuración y controles.
- Tres cazadores originales seleccionables con ilustraciones propias y habilidades con nombre, alcance, daño y efectos diferentes: Eclipse Gemelo, Lanza Solar y Ráfaga Esmeralda.
- Tres mazmorras jugables con los fondos ilustrados de cada mundo: caverna del Umbral, bosque mutado y bastión en ruinas. Las rutas llegan a 3.900 unidades, incluyen nuevos saltos y checkpoints.
- Un jefe ilustrado y dos ataques telegráficos propios por mazmorra; los centinelas patrullan, disparan, resisten varios golpes y se pueden esquivar.
- Trampas de púas con aviso visual, ciclo de activación, variaciones de dificultad y paso directo a la siguiente mazmorra después de cada jefe.
- Dificultades con vidas y resistencia/ritmo de ataque diferentes. La expedición mantiene las vidas y el puntaje entre mundos.
- Guardado y reanudación de la partida desde SQL Server: posición, checkpoint, puntaje, vidas, dificultad, jefe, fragmentos, centinelas y ciclo de trampas. Los checkpoints y las victorias también activan el guardado automático.
- Habilidades con proyectiles reales: la Lanza Solar de Ariadna, la Ráfaga Esmeralda triple de Kael y el combo cuerpo a cuerpo Eclipse Gemelo de Soren.
- Combate, fragmentos coleccionables, puntos de control, vidas, barra de jefe y extracción tras derrotarlo.
- Progresión persistente de rango E a S, experiencia, créditos, récord y mazmorras completadas.
- Música original sintetizada en ejecución para menú y combate; tecla `M` para activarla o silenciarla.
- El menú mantiene el arte de fondo original; los botones de juego, selección, configuración y controles son controles reales de Windows Forms editables en el diseñador.
- El fondo conserva su composición y responde al movimiento del puntero con luz ambiental interpolada. Los paneles de cazador/mazmorra se actualizan con la selección actual.
- La simulación de los mapas avanza a paso fijo de 60 Hz y dibuja al cazador, la cámara, los centinelas y los efectos ambientales con interpolación entre pasos para reducir tirones.
- El arte estático del menú se cachea en memoria; los textos caben dentro de sus tarjetas y el render ajusta el escalado/partículas para pantallas grandes.
- Recursos de arte organizados por personaje, fondo, tileset, jefe, interfaz y audio.

## Estructura del proyecto

- `src/UI/`: menú Windows Forms y su archivo Designer.
- `src/Game/`: simulación, combate, renderizado interpolado y catálogos de mazmorra y cazador.
- `src/Models/`: perfil y estado guardable de la expedición.
- `src/Data/`: carga y guardado del progreso SQL.
- `src/Database/`: creación de base y tablas SQL Server desde C#.
- `src/Audio/`: música sintetizada en C#.
- `assets/`: identidad visual y recursos propios de Nexus Copy.
- `levels/`: archivos de referencia; los catálogos jugables siguen definidos en C#.
- `docs/`: [arquitectura](docs/ARQUITECTURA.md) y [guía de clonación y CI](docs/GUIA-CLONACION-Y-CI.md).

El logo ya existente y el icono de Windows provienen del proyecto NEXUS principal. Los personajes, jefes y fondos propios de esta copia permanecen separados.

## GitHub Actions

El workflow **Nexus Copy CI** compila en Windows en cada push o pull request hacia `main`. También se puede iniciar desde **Actions → Nexus Copy CI → Run workflow**. La salida compilada se publica como artefacto `NexusCopy-Windows`. El archivo está en `.github/workflows/main.yml`.

La propuesta toma como inspiración general la fantasía de cazadores y portales, con universo, nombres, personajes y arte originales.

## Música y recursos

El juego sintetiza una banda sonora original de fantasía con energía de anime: cuerdas y arpegios ambientales en el menú, y percusión y capas más intensas en combate. No incorpora la canción oficial del anime ni grabaciones comerciales. El audio se genera localmente desde C# al iniciar y no requiere archivos de música externos.

## Base de datos SQL Server

El progreso y las partidas se guardan **exclusivamente en SQL Server**, en la base `NexusCopyDb`. El perfil usa `dbo.HunterProgress`; las partidas usan `dbo.ExpeditionSave` y sus tablas relacionadas para fragmentos, centinelas y trampas. SQL Server LocalDB es la conexión predeterminada. Al iniciar, el juego crea las tablas necesarias si aún no existen. No usa archivos JSON ni otro almacenamiento para el progreso o las partidas. Si SQL Server no está instalado, iniciado o accesible, el juego muestra un error y no inicia una partida que no pueda guardar.

La persistencia actual es de un solo perfil fijo (`ProfileId = 1`) y una expedición activa. El guardado y el borrado de la expedición son transaccionales; la carga lee la fila principal y los datos secundarios con aislamiento Serializable. Si una operación falla, se intenta rollback y se conserva el error original. Al otorgar recompensas, los contadores en memoria se revierten si falla el guardado. La descripción de límites, consistencia y pruebas SQL pendientes está en [ARQUITECTURA.md](docs/ARQUITECTURA.md) y [PRUEBAS.md](docs/PRUEBAS.md).

La aplicación y su esquema SQL se implementan en C#. Al iniciarla, crea la base y sus tablas si la cuenta tiene permisos. Como alternativa de reconstrucción manual, ejecuta `sql/001-crear-nexuscopy.sql` en SQL Server Management Studio con una cuenta que pueda crear la base y las tablas. Si vas a compilar desde Visual Studio, asegúrate de restaurar los paquetes NuGet y de tener iniciada la instancia `MSSQLLocalDB`.

Para una instancia de SQL Server distinta, define `NEXUS_SQLSERVER_CONNECTION` antes de iniciar el juego. Ejemplo para SQL Server Express:

```powershell
$env:NEXUS_SQLSERVER_CONNECTION = "Server=.\SQLEXPRESS;Initial Catalog=NexusCopyDb;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=15"
dotnet run --project .\NexusCopia.csproj
```

El usuario de Windows debe tener permiso para crear la base la primera vez. La configuración y los guardados se ejecutan desde el cliente C# de SQL Server; el proyecto no necesita scripts Python ni SQL externos para iniciar.

## Preparación QA — Release Candidate 1

Versión candidata: **v1.0.0-rc.1**. NEXUS es una aplicación Windows Forms para Windows; requiere **.NET 10 Desktop Runtime** (o Visual Studio con el SDK .NET 10) y SQL Server LocalDB o SQL Server Express iniciado. La aplicación crea `NexusCopyDb` y las tablas al arrancar si el usuario de Windows tiene permisos para hacerlo.

### Instalación y primera ejecución

1. Descarga `NexusCopy-Windows-v1.0.0-rc.1.zip` desde la sección [Releases](https://github.com/estluismiguelyucrate-blip/NEXUS_MEJORADO_AL_100/releases).
2. Extrae todo el ZIP en una carpeta local y ejecuta `NexusCopia.exe`. No ejecutes el EXE dentro de la vista previa del archivo comprimido.
3. Para SQL Express, configura antes `NEXUS_SQLSERVER_CONNECTION` en PowerShell y usa la misma base `NexusCopyDb`:

```powershell
$env:NEXUS_SQLSERVER_CONNECTION = "Server=.\SQLEXPRESS;Initial Catalog=NexusCopyDb;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=15"
.\NexusCopia.exe
```

Si falta SQL Server o no conecta, confirma que la instancia está iniciada y que la cuenta tiene permisos para crear la base. El mensaje de conexión de NEXUS se presenta al intentar cargar el perfil o comenzar. No se incluyen contraseñas ni credenciales en el repositorio. Para reconstruir la base manualmente, ejecuta `sql/001-crear-nexuscopy.sql` con una cuenta autorizada.

### Funciones para evaluación

- Selección de cazadores, mazmorras y dificultad; controles de movimiento, salto, habilidad, música y guardado descritos arriba.
- Guardado manual con `F5` y `Esc`; checkpoints y victoria de jefes también guardan automáticamente.
- Recuperación con **Continuar** y consulta del perfil con **Progreso**.
- Persistencia SQL de perfil, posición, checkpoint, vidas, puntaje, enemigos, fragmentos y trampas.
- Sin registro de usuario: se usa un perfil fijo (`ProfileId=1`) por base de datos.

### Compilación desde un clon limpio

Requiere Git y .NET 10 SDK/Visual Studio 2022 actualizado con desarrollo de escritorio .NET. Desde una carpeta nueva:

```powershell
git clone https://github.com/estluismiguelyucrate-blip/NEXUS_MEJORADO_AL_100.git
cd NEXUS_MEJORADO_AL_100
dotnet restore .\NexusCopy.sln
dotnet build .\NexusCopy.sln --configuration Release
dotnet run --project .\NexusCopia.csproj --configuration Release
```

También se puede abrir `NexusCopy.sln` en Visual Studio, esperar la restauración NuGet y ejecutar `NexusCopia`. El script SQL reconstruye el esquema: `sql/001-crear-nexuscopy.sql`. Los siete escenarios de integración SQL pueden repetirse contra una instancia de pruebas con `dotnet run --project .\tests\ManualSqlVerification\ManualSqlVerification.csproj --configuration Release`. La suite crea y elimina su propia base temporal; no apunta a `NexusCopyDb`.

### Pruebas y limitaciones conocidas

El verificador SQL pasó **7/7** escenarios en SQL Server Express el 6 de diciembre de 2026: perfil fijo, guardado atómico, lectura consistente durante escritura, borrado con rollback, rollback en memoria al fallar la recompensa y conexión inaccesible. La base temporal fue eliminada y la base de juego no fue usada. La compilación Release del commit probado también pasó en GitHub Actions.

Quedan como comprobaciones visuales manuales: límites de selección por teclado y controles, y guardar desde la interfaz, cerrar NEXUS, abrirlo de nuevo y usar **Continuar**. Están registradas en [Issue #4](https://github.com/estluismiguelyucrate-blip/NEXUS_MEJORADO_AL_100/issues/4) y en [docs/PRUEBAS.md](docs/PRUEBAS.md). El producto aún admite un solo perfil por base de datos. Para una prueba real de recuperación, cerrar y volver a iniciar desde el mismo entorno SQL y base configurada.

Los commits recientes y el estado de CI están en [Actions](https://github.com/estluismiguelyucrate-blip/NEXUS_MEJORADO_AL_100/actions). Las dependencias instaladas son .NET 10 Desktop Runtime, SQL Server LocalDB/Express y, para clonar/compilar, Git y .NET 10 SDK o Visual Studio.


using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.Data.SqlClient;

const string databaseName = "NexusCopyDb_ManualVerification_20261206_1";
const string server = @".\SQLEXPRESS";
string connectionString = new SqlConnectionStringBuilder
{
    DataSource = server,
    InitialCatalog = databaseName,
    IntegratedSecurity = true,
    TrustServerCertificate = true,
    ConnectTimeout = 5
}.ConnectionString;

if (args.Length > 0 && args[0] == "--reader")
{
    Environment.SetEnvironmentVariable("NEXUS_SQLSERVER_CONNECTION", connectionString);
    try
    {
        object? save = Call("LoadExpedition");
        if (save is null) throw new InvalidOperationException("No se encontró la partida esperada.");
        var enemies = Get<Array>(save, "Enemies");
        object enemy = enemies.GetValue(0) ?? throw new InvalidOperationException("No se recuperó el enemigo esperado.");
        Console.WriteLine($"READ:{Get<int>(save, "Score")}:{string.Join(',', Get<int[]>(save, "CollectedShards"))}:{Get<float>(enemy, "X")}:{string.Join(',', Get<int[]>(save, "TrapPhases"))}");
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex);
        return 2;
    }
}

if (args.Length > 0 && args[0] == "--disconnect")
{
    Environment.SetEnvironmentVariable("NEXUS_SQLSERVER_CONNECTION",
        @"Server=127.0.0.1,1;Initial Catalog=NexusCopyDb_ManualVerification_20261206_1;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=2");
    try
    {
        _ = Call("Load");
        Console.Error.WriteLine("El servidor inaccesible produjo una carga inesperadamente exitosa.");
        return 3;
    }
    catch (InvalidOperationException ex) when (ex.Message.Contains("SQL Server", StringComparison.OrdinalIgnoreCase))
    {
        bool unavailable = !(bool)(GetStoreType().GetProperty("SqlAvailable")!.GetValue(null) ?? true);
        Console.WriteLine(unavailable ? "CONNECTION:EXPECTED_ERROR:SQL_UNAVAILABLE" : "CONNECTION:STATUS_NOT_UPDATED");
        return unavailable ? 0 : 4;
    }
}

if (args.Length > 0 && args[0] == "--check-cleanup")
{
    using var connection = new SqlConnection(new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" }.ConnectionString);
    connection.Open();
    using var command = new SqlCommand("SELECT DB_ID(@name)", connection);
    command.Parameters.AddWithValue("@name", databaseName);
    object? id = command.ExecuteScalar();
    Console.WriteLine(id is null or DBNull ? "CLEANUP:CONFIRMED" : "CLEANUP:DATABASE_STILL_EXISTS");
    return id is null or DBNull ? 0 : 5;
}

Environment.SetEnvironmentVariable("NEXUS_SQLSERVER_CONNECTION", connectionString);
var results = new List<(string Name, bool Passed, string Detail)>();
bool databaseCreated = false;

void Record(string name, bool passed, string detail)
{
    results.Add((name, passed, detail));
    Console.WriteLine($"{(passed ? "PASS" : "FAIL")} | {name} | {detail}");
}

try
{
    using (var master = new SqlConnection(new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" }.ConnectionString))
    {
        master.Open();
        using var exists = new SqlCommand("SELECT DB_ID(@name)", master);
        exists.Parameters.AddWithValue("@name", databaseName);
        object? existing = exists.ExecuteScalar();
        if (existing is not null && existing is not DBNull)
            throw new InvalidOperationException($"La base aislada {databaseName} ya existe. Se detiene para no borrar datos previos.");
    }
    databaseCreated = true;

    object profile = Call("Load")!; // Creates the isolated database and its schema.
    Record("SQL-SETUP", true, $"Instancia {server}; base aislada {databaseName}; schema creado por ProgressStore.");

    bool rejectedProfile = false;
    try
    {
        using var connection = OpenConnection();
        using var command = new SqlCommand("INSERT dbo.HunterProgress(ProfileId,HunterId) VALUES(2,N'test')", connection);
        command.ExecuteNonQuery();
    }
    catch (SqlException) { rejectedProfile = true; }
    Record("PROFILE-01", rejectedProfile, rejectedProfile
        ? "SQL Server rechazó ProfileId=2; el esquema limita el perfil al id 1."
        : "SQL Server permitió ProfileId=2.");

    var baseline = MakeSave(score: 100, shards: [1, 3], trap: 2);
    Call("SaveExpedition", baseline);
    var badSave = MakeSave(score: 999, shards: [9, 9], trap: 7);
    bool saveFailed = false;
    try { Call("SaveExpedition", badSave); }
    catch (InvalidOperationException) { saveFailed = true; }
    object? afterFailedSave = Call("LoadExpedition");
    bool saveAtomic = saveFailed && afterFailedSave is not null
        && Get<int>(afterFailedSave, "Score") == 100
        && Get<int[]>(afterFailedSave, "CollectedShards").SequenceEqual([1, 3])
        && Get<int[]>(afterFailedSave, "TrapPhases").SequenceEqual([2])
        && Get<float>(Get<Array>(afterFailedSave, "Enemies").GetValue(0)!, "X") == 120f;
    Record("SAVE-ATOMIC-01", saveAtomic,
        saveAtomic ? "La PK duplicada falló durante la inserción hija; encabezado y colecciones anteriores se conservaron." : "La versión previa no se conservó íntegra.");

    var changedReady = new ManualResetEventSlim();
    var allowCommit = new ManualResetEventSlim();
    Exception? writerError = null;
    var writer = Task.Run(() =>
    {
        try
        {
            using var connection = OpenConnection();
            using var transaction = connection.BeginTransaction();
            using (var parent = new SqlCommand("UPDATE dbo.ExpeditionSave SET Score=200 WHERE ProfileId=1; DELETE dbo.ExpeditionShardSave WHERE ProfileId=1; DELETE dbo.ExpeditionEnemySave WHERE ProfileId=1; DELETE dbo.ExpeditionTrapSave WHERE ProfileId=1;", connection, transaction))
                parent.ExecuteNonQuery();
            using (var shard = new SqlCommand("INSERT dbo.ExpeditionShardSave(ProfileId,DungeonIndex,ShardIndex) VALUES(1,0,8),(1,0,9)", connection, transaction))
                shard.ExecuteNonQuery();
            using (var enemy = new SqlCommand("INSERT dbo.ExpeditionEnemySave(ProfileId,DungeonIndex,EnemyIndex,X,Speed,Health,AttackCooldown,Alive) VALUES(1,0,0,250,2,4,3,1)", connection, transaction))
                enemy.ExecuteNonQuery();
            using (var trap = new SqlCommand("INSERT dbo.ExpeditionTrapSave(ProfileId,DungeonIndex,TrapIndex,Phase) VALUES(1,0,0,5)", connection, transaction))
                trap.ExecuteNonQuery();
            changedReady.Set();
            if (!allowCommit.Wait(TimeSpan.FromSeconds(20))) throw new TimeoutException("No se liberó el commit del escritor concurrente.");
            transaction.Commit();
        }
        catch (Exception ex) { writerError = ex; changedReady.Set(); }
    });

    if (!changedReady.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("La transacción escritora no alcanzó el punto de pausa.");
    if (writerError is not null) throw writerError;
    using var readerProcess = StartChild("--reader");
    await Task.Delay(1200);
    bool readerWaitedForCommit = !readerProcess.HasExited;
    allowCommit.Set();
    await writer;
    await readerProcess.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
    string readerOutput = await readerProcess.StandardOutput.ReadToEndAsync();
    string readerError = await readerProcess.StandardError.ReadToEndAsync();
    bool consistentLoad = readerWaitedForCommit && readerProcess.ExitCode == 0 && readerOutput.Contains("READ:200:8,9:250:5", StringComparison.Ordinal);
    Record("LOAD-CONSISTENT-01", consistentLoad,
        consistentLoad ? "La lectura esperó el commit y devolvió Score=200 con ambos fragmentos nuevos." : $"readerWaited={readerWaitedForCommit}; exit={readerProcess.ExitCode}; output={readerOutput.Trim()}; error={readerError.Trim()}");

    using (var connection = OpenConnection())
    using (var trigger = new SqlCommand("CREATE TRIGGER dbo.TestFailDeleteEnemy ON dbo.ExpeditionEnemySave AFTER DELETE AS BEGIN THROW 51001, 'Injected delete failure for rollback verification', 1; END", connection))
        trigger.ExecuteNonQuery();
    bool deleteFailed = false;
    try { Call("DeleteExpedition"); }
    catch (InvalidOperationException) { deleteFailed = true; }
    using (var connection = OpenConnection())
    using (var trigger = new SqlCommand("DROP TRIGGER dbo.TestFailDeleteEnemy", connection))
        trigger.ExecuteNonQuery();
    object? afterFailedDelete = Call("LoadExpedition");
    bool deleteAtomic = deleteFailed && afterFailedDelete is not null
        && Get<int>(afterFailedDelete, "Score") == 200
        && Get<int[]>(afterFailedDelete, "CollectedShards").SequenceEqual([8, 9])
        && Get<int[]>(afterFailedDelete, "TrapPhases").SequenceEqual([5])
        && Get<float>(Get<Array>(afterFailedDelete, "Enemies").GetValue(0)!, "X") == 250f;
    Record("DELETE-01 / SQL-ERR-02", deleteAtomic,
        deleteAtomic ? "Falló el trigger después del DELETE principal; rollback conservó encabezado y colecciones." : "El guardado no se recuperó íntegramente tras el fallo inducido.");

    var oldExperience = Get<int>(profile, "Experience");
    var oldCredits = Get<int>(profile, "Credits");
    var oldCleared = Get<int>(profile, "ClearedDungeons");
    var oldBest = Get<int>(profile, "BestScore");
    using (var connection = OpenConnection())
    using (var trigger = new SqlCommand("CREATE TRIGGER dbo.TestFailProfileUpdate ON dbo.HunterProgress AFTER UPDATE AS BEGIN THROW 51002, 'Injected profile update failure for memory rollback verification', 1; END", connection))
        trigger.ExecuteNonQuery();
    bool completionFailed = false;
    try { _ = Call("Complete", profile, 1000, 2); }
    catch (InvalidOperationException) { completionFailed = true; }
    using (var connection = OpenConnection())
    using (var trigger = new SqlCommand("DROP TRIGGER dbo.TestFailProfileUpdate", connection))
        trigger.ExecuteNonQuery();
    using (var connection = OpenConnection())
    using (var command = new SqlCommand("SELECT Experience,Credits,ClearedDungeons,BestScore FROM dbo.HunterProgress WHERE ProfileId=1", connection))
    using (var reader = command.ExecuteReader())
    {
        reader.Read();
        bool memoryRestored = Get<int>(profile, "Experience") == oldExperience
            && Get<int>(profile, "Credits") == oldCredits
            && Get<int>(profile, "ClearedDungeons") == oldCleared
            && Get<int>(profile, "BestScore") == oldBest;
        bool databaseRestored = reader.GetInt32(0) == oldExperience && reader.GetInt32(1) == oldCredits
            && reader.GetInt32(2) == oldCleared && reader.GetInt32(3) == oldBest;
        Record("MEMORY-ROLLBACK-01", completionFailed && memoryRestored && databaseRestored,
            completionFailed && memoryRestored && databaseRestored ? "Trigger rechazó el UPDATE; memoria y fila SQL mantienen XP, créditos, victorias y récord previos." : "No se conservó el estado previo en memoria o SQL.");
    }

    using (var connection = new SqlConnection(new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" }.ConnectionString))
    {
        connection.Open();
        using var command = new SqlCommand("ALTER DATABASE [NexusCopyDb_ManualVerification_20261206_1] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [NexusCopyDb_ManualVerification_20261206_1]", connection);
        command.ExecuteNonQuery();
    }
    databaseCreated = false;

    using var disconnected = StartChild("--disconnect");
    await disconnected.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
    string disconnectOutput = await disconnected.StandardOutput.ReadToEndAsync();
    string disconnectError = await disconnected.StandardError.ReadToEndAsync();
    bool connectionHandled = disconnected.ExitCode == 0 && disconnectOutput.Contains("CONNECTION:EXPECTED_ERROR:SQL_UNAVAILABLE", StringComparison.Ordinal);
    Record("SQL-ERR-01", connectionHandled,
        connectionHandled ? "La instancia inaccesible produjo el error documentado y SqlAvailable quedó en false." : $"exit={disconnected.ExitCode}; output={disconnectOutput.Trim()}; error={disconnectError.Trim()}");
}
finally
{
    if (databaseCreated)
    {
        try
        {
            using var connection = new SqlConnection(new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" }.ConnectionString);
            connection.Open();
            using var cleanup = new SqlCommand("IF DB_ID(@name) IS NOT NULL BEGIN ALTER DATABASE [NexusCopyDb_ManualVerification_20261206_1] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [NexusCopyDb_ManualVerification_20261206_1]; END", connection);
            cleanup.Parameters.AddWithValue("@name", databaseName);
            cleanup.ExecuteNonQuery();
            Console.WriteLine("CLEANUP | Se eliminó únicamente la base aislada de verificación.");
        }
        catch (Exception ex) { Console.Error.WriteLine($"CLEANUP WARNING | {ex.Message}"); }
    }
}

Console.WriteLine($"SUMMARY | {results.Count(r => r.Passed)}/{results.Count} passed");
return results.All(r => r.Passed) ? 0 : 1;

object? Call(string name, params object?[] parameters)
{
    var storeType = GetStoreType();
    var method = storeType.GetMethod(name, BindingFlags.Public | BindingFlags.Static)
        ?? throw new MissingMethodException(storeType.FullName, name);
    try { return method.Invoke(null, parameters); }
    catch (TargetInvocationException ex) when (ex.InnerException is not null)
    {
        ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        throw;
    }
}

T Get<T>(object instance, string property) =>
    (T)(instance.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(instance)!);

object MakeSave(int score, int[] shards, int trap)
{
    Type assembly = Assembly.Load("NexusCopia").GetType("NexusCopia.ExpeditionSave", throwOnError: true)!;
    Type enemyType = assembly.Assembly.GetType("NexusCopia.SavedEnemy", throwOnError: true)!;
    object enemy = Activator.CreateInstance(enemyType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
        [120f, 1.5f, 2, 0, true], null)!;
    Array enemies = Array.CreateInstance(enemyType, 1);
    enemies.SetValue(enemy, 0);
    object?[] values = [0, 0, 10f, 20f, 0f, 0f, 5f, score, 3, 10, false, false, 20, true, true, shards, enemies, new[] { trap }];
    var constructor = assembly.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        .Single(c => c.GetParameters().Length == values.Length);
    return constructor.Invoke(values);
}

SqlConnection OpenConnection()
{
    var connection = new SqlConnection(connectionString);
    connection.Open();
    return connection;
}

Process StartChild(string mode)
{
    string executable = Environment.ProcessPath ?? throw new InvalidOperationException("No se encontró el ejecutable del harness.");
    return Process.Start(new ProcessStartInfo(executable, mode)
    {
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true
    }) ?? throw new InvalidOperationException("No se pudo iniciar el proceso auxiliar.");
}

Type GetStoreType() => Assembly.Load("NexusCopia").GetType("NexusCopia.ProgressStore", throwOnError: true)!;

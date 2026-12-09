using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class AuditLogService
{
    private readonly string _auditDbPath;
    private const string DbFileName = "auditlog.db";
    private const string ConnectionString = "Data Source={0};Version=3;";

    public AuditLogService()
    {
        string appDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ADToolbox");

        if (!Directory.Exists(appDataFolder))
            Directory.CreateDirectory(appDataFolder);

        _auditDbPath = Path.Combine(appDataFolder, DbFileName);
        InitializeDatabase();
    }

    private void InitializeDatabase()
    {
        try
        {
            using var connection = new System.Data.SQLite.SQLiteConnection(
                string.Format(ConnectionString, _auditDbPath));

            connection.Open();

            string createTableSql = @"
                CREATE TABLE IF NOT EXISTS AuditLog (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Timestamp TEXT NOT NULL,
                    Action TEXT NOT NULL,
                    AdminUsername TEXT NOT NULL,
                    TargetUser TEXT NOT NULL,
                    Domain TEXT NOT NULL,
                    Status TEXT NOT NULL,
                    Result TEXT NOT NULL,
                    PasswordLength INTEGER,
                    ChangeAtLogon INTEGER NOT NULL,
                    SpecialCharsEnabled INTEGER NOT NULL
                );
                
                CREATE INDEX IF NOT EXISTS idx_timestamp ON AuditLog(Timestamp DESC);
                CREATE INDEX IF NOT EXISTS idx_action ON AuditLog(Action);
                CREATE INDEX IF NOT EXISTS idx_admin ON AuditLog(AdminUsername);
            ";

            using var command = connection.CreateCommand();
            command.CommandText = createTableSql;
            command.ExecuteNonQuery();

            connection.Close();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to initialize audit database: {ex.Message}");
        }
    }

    public void LogAuditEntry(AuditLogEntry entry)
    {
        try
        {
            entry.Timestamp = DateTime.UtcNow;

            using var connection = new System.Data.SQLite.SQLiteConnection(
                string.Format(ConnectionString, _auditDbPath));

            connection.Open();

            string insertSql = @"
                INSERT INTO AuditLog (
                    Timestamp, Action, AdminUsername, TargetUser, Domain, 
                    Status, Result, PasswordLength, ChangeAtLogon, SpecialCharsEnabled
                ) VALUES (
                    @Timestamp, @Action, @AdminUsername, @TargetUser, @Domain,
                    @Status, @Result, @PasswordLength, @ChangeAtLogon, @SpecialCharsEnabled
                );
            ";

            using var command = connection.CreateCommand();
            command.CommandText = insertSql;
            command.Parameters.AddWithValue("@Timestamp", entry.Timestamp.ToString("O"));
            command.Parameters.AddWithValue("@Action", entry.Action);
            command.Parameters.AddWithValue("@AdminUsername", entry.AdminUsername);
            command.Parameters.AddWithValue("@TargetUser", entry.TargetUser);
            command.Parameters.AddWithValue("@Domain", entry.Domain);
            command.Parameters.AddWithValue("@Status", entry.Status);
            command.Parameters.AddWithValue("@Result", entry.Result);
            command.Parameters.AddWithValue("@PasswordLength", entry.PasswordLength ?? 0);
            command.Parameters.AddWithValue("@ChangeAtLogon", entry.ChangeAtLogon ? 1 : 0);
            command.Parameters.AddWithValue("@SpecialCharsEnabled", entry.SpecialCharsEnabled ? 1 : 0);

            command.ExecuteNonQuery();
            connection.Close();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to log audit entry: {ex.Message}");
        }
    }

    public List<AuditLogEntry> GetAuditLog(int limit = 100)
    {
        var entries = new List<AuditLogEntry>();

        try
        {
            using var connection = new System.Data.SQLite.SQLiteConnection(
                string.Format(ConnectionString, _auditDbPath));

            connection.Open();

            string selectSql = $@"
                SELECT Id, Timestamp, Action, AdminUsername, TargetUser, Domain,
                       Status, Result, PasswordLength, ChangeAtLogon, SpecialCharsEnabled
                FROM AuditLog
                ORDER BY Timestamp DESC
                LIMIT {limit};
            ";

            using var command = connection.CreateCommand();
            command.CommandText = selectSql;

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                entries.Add(new AuditLogEntry
                {
                    Id = (int)reader["Id"],
                    Timestamp = DateTime.Parse((string)reader["Timestamp"]),
                    Action = (string)reader["Action"],
                    AdminUsername = (string)reader["AdminUsername"],
                    TargetUser = (string)reader["TargetUser"],
                    Domain = (string)reader["Domain"],
                    Status = (string)reader["Status"],
                    Result = (string)reader["Result"],
                    PasswordLength = reader["PasswordLength"] is DBNull ? null : (int)reader["PasswordLength"],
                    ChangeAtLogon = ((long)reader["ChangeAtLogon"]) != 0,
                    SpecialCharsEnabled = ((long)reader["SpecialCharsEnabled"]) != 0
                });
            }

            connection.Close();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to retrieve audit log: {ex.Message}");
        }

        return entries;
    }

    public List<AuditLogEntry> GetAuditLogByAction(string action, int limit = 100)
    {
        var entries = new List<AuditLogEntry>();

        try
        {
            using var connection = new System.Data.SQLite.SQLiteConnection(
                string.Format(ConnectionString, _auditDbPath));

            connection.Open();

            string selectSql = @"
                SELECT Id, Timestamp, Action, AdminUsername, TargetUser, Domain,
                       Status, Result, PasswordLength, ChangeAtLogon, SpecialCharsEnabled
                FROM AuditLog
                WHERE Action = @Action
                ORDER BY Timestamp DESC
                LIMIT @Limit;
            ";

            using var command = connection.CreateCommand();
            command.CommandText = selectSql;
            command.Parameters.AddWithValue("@Action", action);
            command.Parameters.AddWithValue("@Limit", limit);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                entries.Add(new AuditLogEntry
                {
                    Id = (int)reader["Id"],
                    Timestamp = DateTime.Parse((string)reader["Timestamp"]),
                    Action = (string)reader["Action"],
                    AdminUsername = (string)reader["AdminUsername"],
                    TargetUser = (string)reader["TargetUser"],
                    Domain = (string)reader["Domain"],
                    Status = (string)reader["Status"],
                    Result = (string)reader["Result"],
                    PasswordLength = reader["PasswordLength"] is DBNull ? null : (int)reader["PasswordLength"],
                    ChangeAtLogon = ((long)reader["ChangeAtLogon"]) != 0,
                    SpecialCharsEnabled = ((long)reader["SpecialCharsEnabled"]) != 0
                });
            }

            connection.Close();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to retrieve audit log: {ex.Message}");
        }

        return entries;
    }

    public List<AuditLogEntry> GetAuditLogByUser(string username, int limit = 100)
    {
        var entries = new List<AuditLogEntry>();

        try
        {
            using var connection = new System.Data.SQLite.SQLiteConnection(
                string.Format(ConnectionString, _auditDbPath));

            connection.Open();

            string selectSql = @"
                SELECT Id, Timestamp, Action, AdminUsername, TargetUser, Domain,
                       Status, Result, PasswordLength, ChangeAtLogon, SpecialCharsEnabled
                FROM AuditLog
                WHERE TargetUser = @TargetUser
                ORDER BY Timestamp DESC
                LIMIT @Limit;
            ";

            using var command = connection.CreateCommand();
            command.CommandText = selectSql;
            command.Parameters.AddWithValue("@TargetUser", username);
            command.Parameters.AddWithValue("@Limit", limit);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                entries.Add(new AuditLogEntry
                {
                    Id = (int)reader["Id"],
                    Timestamp = DateTime.Parse((string)reader["Timestamp"]),
                    Action = (string)reader["Action"],
                    AdminUsername = (string)reader["AdminUsername"],
                    TargetUser = (string)reader["TargetUser"],
                    Domain = (string)reader["Domain"],
                    Status = (string)reader["Status"],
                    Result = (string)reader["Result"],
                    PasswordLength = reader["PasswordLength"] is DBNull ? null : (int)reader["PasswordLength"],
                    ChangeAtLogon = ((long)reader["ChangeAtLogon"]) != 0,
                    SpecialCharsEnabled = ((long)reader["SpecialCharsEnabled"]) != 0
                });
            }

            connection.Close();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to retrieve audit log: {ex.Message}");
        }

        return entries;
    }
}

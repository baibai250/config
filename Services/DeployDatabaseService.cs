using JZNB.AOI.InitDB.Models;
using MySqlConnector;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace JZNB.AOI.InitDB.Services
{
    public class LoadedDeployConfig
    {
        public CommonConfigInfo CommonConfig { get; set; } = new();
        public List<EFEMConfigInfo> EfemConfigs { get; set; } = new();
        public List<EAPConfigInfo> EapConfigs { get; set; } = new();
        public List<LightInfo> LightInfos { get; set; } = new();
        public List<TurretConfig> TurretConfigs { get; set; } = new();
        public List<BopixelCameraConfig> BopixelCameras { get; set; } = new();
        public List<HKCameraConfig> HkCameras { get; set; } = new();
        public List<DahengCameraConfig> DahengCameras { get; set; } = new();
        public List<ToupCameraConfig> ToupCameras { get; set; } = new();
    }

    /// <summary>
    /// 基于纯 MySqlConnector 的超轻量安全数据库读写与建表服务（零 SqlSugar / 零多库驱动依赖，不触碰主程序多余列）
    /// </summary>
    public class DeployDatabaseService
    {
        private static string BuildServerOnlyConnStr(DatabaseConnectionSettings s)
        {
            var builder = new MySqlConnectionStringBuilder
            {
                Server = s.Host,
                Port = (uint)(s.Port > 0 ? s.Port : 3306),
                UserID = s.UserId,
                Password = s.Password,
                CharacterSet = "utf8mb4",
                ConnectionTimeout = 5
            };
            return builder.ConnectionString;
        }

        private static string BuildDbConnStr(DatabaseConnectionSettings s, string database)
        {
            var builder = new MySqlConnectionStringBuilder
            {
                Server = s.Host,
                Port = (uint)(s.Port > 0 ? s.Port : 3306),
                Database = database,
                UserID = s.UserId,
                Password = s.Password,
                CharacterSet = "utf8mb4",
                ConnectionTimeout = 5
            };
            return builder.ConnectionString;
        }

        public Task<DiagnosticItem> TestConnectionAsync(DatabaseConnectionSettings settings)
        {
            return Task.Run(() =>
            {
                var sw = Stopwatch.StartNew();
                var item = new DiagnosticItem
                {
                    Category = "数据库",
                    Name = "MySQL Base 库连接",
                    Target = $"{settings.Host}:{settings.Port} / {settings.BaseDatabase}"
                };

                try
                {
                    using var conn = new MySqlConnection(BuildDbConnStr(settings, settings.BaseDatabase));
                    conn.Open();
                    using var verCmd = new MySqlCommand("SELECT VERSION()", conn);
                    var version = verCmd.ExecuteScalar()?.ToString() ?? "";
                    var hasCommon = TableExists(conn, nameof(CommonConfigInfo));
                    sw.Stop();

                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    if (hasCommon)
                    {
                        item.Status = DiagnosticStatus.Pass;
                        item.Detail = $"连接成功 (MySQL {version})，核心配置表已存在";
                        item.Suggestion = "可以直接读取或保存配置";
                    }
                    else
                    {
                        item.Status = DiagnosticStatus.Warning;
                        item.Detail = $"连接成功 (MySQL {version})，但缺少核心配置表 CommonConfigInfo";
                        item.Suggestion = "请点击“安全初始化数据库（不删旧数据）”补齐表结构";
                    }
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Fail;
                    item.Detail = ex.Message;
                    item.Suggestion = BuildMySqlSuggestion(ex.Message, settings);
                }

                return item;
            });
        }

        public Task<List<TableInitResult>> SafeInitDatabaseAsync(DatabaseConnectionSettings settings)
        {
            return Task.Run(() =>
            {
                var results = new List<TableInitResult>();

                // 1. 确保 Base / Job / Log 三个库存在
                try
                {
                    using var serverConn = new MySqlConnection(BuildServerOnlyConnStr(settings));
                    serverConn.Open();
                    foreach (var dbName in new[] { settings.BaseDatabase, settings.JobDatabase, settings.LogDatabase })
                    {
                        if (string.IsNullOrWhiteSpace(dbName)) continue;
                        using var cmd = new MySqlCommand($"CREATE DATABASE IF NOT EXISTS `{EscapeIdent(dbName)}` CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci;", serverConn);
                        cmd.ExecuteNonQuery();
                        results.Add(new TableInitResult { Database = dbName, TableName = "(Database)", Action = "确保数据库存在", Success = true, Message = "正常" });
                    }
                }
                catch (Exception ex)
                {
                    results.Add(new TableInitResult { Database = settings.BaseDatabase, TableName = "(MySQL Server)", Action = "建库失败", Success = false, Message = ex.Message });
                    return results;
                }

                // 2. 初始化 Base 库全量 26 张表（与原版 InitDBService 对齐，非破坏式：绝不 Drop）
                var now = DateTime.Now;
                using (var baseConn = new MySqlConnection(BuildDbConnStr(settings, settings.BaseDatabase)))
                {
                    baseConn.Open();
                    EnsureSchemaTables(baseConn, settings.BaseDatabase, DatabaseSchemaCatalog.GetBaseTables(now), results);

                    // 兼容老库：为本工具可编辑的核心表补充新增列（允许 NULL，不破坏旧行）
                    EnsureMissingColumns<CommonConfigInfo>(baseConn, settings.BaseDatabase, nameof(CommonConfigInfo), "Id", results);
                    EnsureMissingColumns<EFEMConfigInfo>(baseConn, settings.BaseDatabase, nameof(EFEMConfigInfo), "Id", results);
                    EnsureMissingColumns<EAPConfigInfo>(baseConn, settings.BaseDatabase, nameof(EAPConfigInfo), "Id", results);
                    EnsureMissingColumns<LightInfo>(baseConn, settings.BaseDatabase, nameof(LightInfo), "LightID", results);
                    EnsureMissingColumns<TurretConfig>(baseConn, settings.BaseDatabase, nameof(TurretConfig), "TurretId", results);
                    EnsureMissingColumns<BopixelCameraConfig>(baseConn, settings.BaseDatabase, nameof(BopixelCameraConfig), "CameraId", results);
                    EnsureMissingColumns<HKCameraConfig>(baseConn, settings.BaseDatabase, nameof(HKCameraConfig), "CameraId", results);
                    EnsureMissingColumns<DahengCameraConfig>(baseConn, settings.BaseDatabase, nameof(DahengCameraConfig), "CameraId", results);
                    EnsureMissingColumns<ToupCameraConfig>(baseConn, settings.BaseDatabase, nameof(ToupCameraConfig), "CameraId", results);

                    DatabaseSeedService.SeedBaseTables(baseConn, settings.BaseDatabase, results);
                    BackfillCommonConfigDefaults(baseConn, settings.BaseDatabase, results);
                }

                // 3. 初始化 Job 库全量 20 张表（含 10 张核心表 + 10 张当日业务分表 + SECS/GEM 变量/事件初始数据）
                if (!string.IsNullOrWhiteSpace(settings.JobDatabase))
                {
                    try
                    {
                        using var jobConn = new MySqlConnection(BuildDbConnStr(settings, settings.JobDatabase));
                        jobConn.Open();
                        EnsureSchemaTables(jobConn, settings.JobDatabase, DatabaseSchemaCatalog.GetJobTables(now), results);
                        DatabaseSeedService.SeedJobTables(jobConn, settings.JobDatabase, results);
                    }
                    catch (Exception ex)
                    {
                        results.Add(new TableInitResult { Database = settings.JobDatabase, TableName = "(JobDB)", Action = "初始化失败", Success = false, Message = ex.Message });
                    }
                }

                // 4. 初始化 Log 库当月日志分表 (loginfo_yyyyMM01)
                if (!string.IsNullOrWhiteSpace(settings.LogDatabase))
                {
                    try
                    {
                        using var logConn = new MySqlConnection(BuildDbConnStr(settings, settings.LogDatabase));
                        logConn.Open();
                        EnsureSchemaTables(logConn, settings.LogDatabase, DatabaseSchemaCatalog.GetLogTables(now), results);
                    }
                    catch (Exception ex)
                    {
                        results.Add(new TableInitResult { Database = settings.LogDatabase, TableName = "(LogDB)", Action = "初始化失败", Success = false, Message = ex.Message });
                    }
                }

                return results;
            });
        }

        public Task<LoadedDeployConfig> LoadAllConfigsAsync(DatabaseConnectionSettings settings)
        {
            return Task.Run(() =>
            {
                using var conn = new MySqlConnection(BuildDbConnStr(settings, settings.BaseDatabase));
                conn.Open();

                var data = new LoadedDeployConfig();
                var commons = LoadTable<CommonConfigInfo>(conn, nameof(CommonConfigInfo));
                data.CommonConfig = commons.FirstOrDefault() ?? new CommonConfigInfo();
                if (string.IsNullOrWhiteSpace(data.CommonConfig.DeviceName))
                    data.CommonConfig.DeviceName = CommonConfigInfo.DefaultDeviceName;
                if (string.IsNullOrWhiteSpace(data.CommonConfig.Customer))
                    data.CommonConfig.Customer = "Default";

                data.EfemConfigs = LoadTable<EFEMConfigInfo>(conn, nameof(EFEMConfigInfo));
                if (data.EfemConfigs.Count == 0) data.EfemConfigs.Add(new EFEMConfigInfo());

                data.EapConfigs = LoadTable<EAPConfigInfo>(conn, nameof(EAPConfigInfo));
                if (data.EapConfigs.Count == 0) data.EapConfigs.Add(new EAPConfigInfo());

                data.LightInfos = LoadTable<LightInfo>(conn, nameof(LightInfo));
                data.TurretConfigs = LoadTable<TurretConfig>(conn, nameof(TurretConfig));
                data.BopixelCameras = LoadTable<BopixelCameraConfig>(conn, nameof(BopixelCameraConfig));
                data.HkCameras = LoadTable<HKCameraConfig>(conn, nameof(HKCameraConfig));
                data.DahengCameras = LoadTable<DahengCameraConfig>(conn, nameof(DahengCameraConfig));
                data.ToupCameras = LoadTable<ToupCameraConfig>(conn, nameof(ToupCameraConfig));

                return data;
            });
        }

        public Task SaveAllConfigsAsync(DatabaseConnectionSettings settings, LoadedDeployConfig config)
        {
            return Task.Run(() =>
            {
                using var conn = new MySqlConnection(BuildDbConnStr(settings, settings.BaseDatabase));
                conn.Open();

                SaveSingleton(conn, nameof(CommonConfigInfo), "Id", config.CommonConfig, c => c.Id, (c, id) => c.Id = id);
                SaveList(conn, nameof(EFEMConfigInfo), "Id", config.EfemConfigs, x => x.Id, (x, id) => x.Id = id);
                SaveList(conn, nameof(EAPConfigInfo), "Id", config.EapConfigs, x => x.Id, (x, id) => x.Id = id);
                SaveList(conn, nameof(LightInfo), "LightID", config.LightInfos, x => x.LightID, (x, id) => x.LightID = id);
                SaveList(conn, nameof(TurretConfig), "TurretId", config.TurretConfigs, x => x.TurretId, (x, id) => x.TurretId = id);
                SaveList(conn, nameof(BopixelCameraConfig), "CameraId", config.BopixelCameras, x => x.CameraId, (x, id) => x.CameraId = id);
                SaveList(conn, nameof(HKCameraConfig), "CameraId", config.HkCameras, x => x.CameraId, (x, id) => x.CameraId = id);
                SaveList(conn, nameof(DahengCameraConfig), "CameraId", config.DahengCameras, x => x.CameraId, (x, id) => x.CameraId = id);
                SaveList(conn, nameof(ToupCameraConfig), "CameraId", config.ToupCameras, x => x.CameraId, (x, id) => x.CameraId = id);
            });
        }

        #region 纯 MySqlConnector 轻量反射映射辅助

        private static bool TableExists(MySqlConnection conn, string tableName)
        {
            using var cmd = new MySqlCommand(
                "SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = DATABASE() AND LOWER(TABLE_NAME) = LOWER(@t)", conn);
            cmd.Parameters.AddWithValue("@t", tableName);
            return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
        }

        private static string ResolveActualTableName(MySqlConnection conn, string tableName)
        {
            using var cmd = new MySqlCommand(
                "SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = DATABASE() AND LOWER(TABLE_NAME) = LOWER(@t) LIMIT 1", conn);
            cmd.Parameters.AddWithValue("@t", tableName);
            return cmd.ExecuteScalar()?.ToString() ?? tableName;
        }

        private static Dictionary<string, string> GetTableColumns(MySqlConnection conn, string actualTableName)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using var cmd = new MySqlCommand(
                "SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @t", conn);
            cmd.Parameters.AddWithValue("@t", actualTableName);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var col = reader.GetString(0);
                dict[col] = col;
            }
            return dict;
        }

        private static PropertyInfo[] GetMappedProperties<T>()
        {
            return typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.CanWrite && IsSupportedScalarType(p.PropertyType))
                .ToArray();
        }

        private static bool IsSupportedScalarType(Type t)
        {
            var u = Nullable.GetUnderlyingType(t) ?? t;
            return u.IsEnum || u == typeof(string) || u == typeof(bool) || u == typeof(byte)
                || u == typeof(int) || u == typeof(uint) || u == typeof(long) || u == typeof(double) || u == typeof(float);
        }

        private static string GetMySqlColumnType(Type t)
        {
            var u = Nullable.GetUnderlyingType(t) ?? t;
            if (u == typeof(bool)) return "TINYINT(1)";
            if (u == typeof(byte)) return "TINYINT UNSIGNED";
            if (u == typeof(int) || u.IsEnum) return "INT";
            if (u == typeof(uint)) return "INT UNSIGNED";
            if (u == typeof(long)) return "BIGINT";
            if (u == typeof(double) || u == typeof(float)) return "DOUBLE";
            return "VARCHAR(255)";
        }

        private static List<T> LoadTable<T>(MySqlConnection conn, string tableName) where T : class, new()
        {
            var list = new List<T>();
            if (!TableExists(conn, tableName)) return list;

            var actualTable = ResolveActualTableName(conn, tableName);
            var props = GetMappedProperties<T>().ToDictionary(p => p.Name, p => p, StringComparer.OrdinalIgnoreCase);

            using var cmd = new MySqlCommand($"SELECT * FROM `{EscapeIdent(actualTable)}`", conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var item = new T();
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    var colName = reader.GetName(i);
                    if (!props.TryGetValue(colName, out var prop)) continue;
                    var raw = reader.GetValue(i);
                    if (raw == null || raw == DBNull.Value) continue;

                    try
                    {
                        var targetType = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
                        object converted;
                        if (targetType.IsEnum)
                        {
                            converted = raw is string s && !int.TryParse(s, out _)
                                ? Enum.Parse(targetType, s, true)
                                : Enum.ToObject(targetType, Convert.ToInt32(raw));
                        }
                        else if (targetType == typeof(bool))
                        {
                            converted = Convert.ToInt64(raw) != 0;
                        }
                        else
                        {
                            converted = Convert.ChangeType(raw, targetType);
                        }
                        prop.SetValue(item, converted);
                    }
                    catch
                    {
                        // 忽略个别历史异常类型列，保持默认值
                    }
                }
                list.Add(item);
            }
            return list;
        }

        private static void SaveSingleton<T>(MySqlConnection conn, string tableName, string pkColumn, T entity, Func<T, int> idSelector, Action<T, int> idSetter)
            where T : class, new()
        {
            EnsureTableExistsSimple<T>(conn, tableName, pkColumn);
            var actualTable = ResolveActualTableName(conn, tableName);

            if (idSelector(entity) <= 0)
            {
                using var firstCmd = new MySqlCommand($"SELECT `{EscapeIdent(pkColumn)}` FROM `{EscapeIdent(actualTable)}` LIMIT 1", conn);
                var existing = firstCmd.ExecuteScalar();
                if (existing != null && existing != DBNull.Value)
                {
                    var id = Convert.ToInt32(existing);
                    if (id > 0) idSetter(entity, id);
                }
            }

            SaveRow(conn, actualTable, pkColumn, entity, idSelector, idSetter);
        }

        private static void SaveList<T>(MySqlConnection conn, string tableName, string pkColumn, List<T> items, Func<T, int> idSelector, Action<T, int> idSetter)
            where T : class, new()
        {
            if (items.Count == 0) return;
            EnsureTableExistsSimple<T>(conn, tableName, pkColumn);
            var actualTable = ResolveActualTableName(conn, tableName);

            foreach (var item in items)
            {
                SaveRow(conn, actualTable, pkColumn, item, idSelector, idSetter);
            }
        }

        private static void SaveRow<T>(MySqlConnection conn, string actualTable, string pkColumn, T entity, Func<T, int> idSelector, Action<T, int> idSetter)
            where T : class, new()
        {
            var dbCols = GetTableColumns(conn, actualTable);
            var props = GetMappedProperties<T>()
                .Where(p => !string.Equals(p.Name, pkColumn, StringComparison.OrdinalIgnoreCase) && dbCols.ContainsKey(p.Name))
                .ToList();

            if (props.Count == 0) return;

            var pkVal = idSelector(entity);
            if (pkVal > 0 && dbCols.TryGetValue(pkColumn, out var actualPk))
            {
                var setClause = string.Join(", ", props.Select((p, idx) => $"`{EscapeIdent(dbCols[p.Name])}` = @p{idx}"));
                using var updCmd = new MySqlCommand($"UPDATE `{EscapeIdent(actualTable)}` SET {setClause} WHERE `{EscapeIdent(actualPk)}` = @pk", conn);
                for (int i = 0; i < props.Count; i++)
                    updCmd.Parameters.AddWithValue($"@p{i}", ToDbValue(props[i].GetValue(entity)));
                updCmd.Parameters.AddWithValue("@pk", pkVal);

                if (updCmd.ExecuteNonQuery() > 0)
                    return;
            }

            var colNames = string.Join(", ", props.Select(p => $"`{EscapeIdent(dbCols[p.Name])}`"));
            var paramNames = string.Join(", ", props.Select((_, idx) => $"@p{idx}"));
            using var insCmd = new MySqlCommand($"INSERT INTO `{EscapeIdent(actualTable)}` ({colNames}) VALUES ({paramNames}); SELECT LAST_INSERT_ID();", conn);
            for (int i = 0; i < props.Count; i++)
                insCmd.Parameters.AddWithValue($"@p{i}", ToDbValue(props[i].GetValue(entity)));

            var newIdObj = insCmd.ExecuteScalar();
            if (newIdObj != null && newIdObj != DBNull.Value)
                idSetter(entity, Convert.ToInt32(newIdObj));
        }

        private static object ToDbValue(object? value)
        {
            if (value == null) return DBNull.Value;
            if (value.GetType().IsEnum) return Convert.ToInt32(value);
            return value;
        }

        private static void EnsureTableExistsSimple<T>(MySqlConnection conn, string tableName, string pkColumn) where T : class, new()
        {
            if (TableExists(conn, tableName)) return;
            var props = GetMappedProperties<T>();
            var defs = new List<string> { $"`{EscapeIdent(pkColumn)}` INT NOT NULL AUTO_INCREMENT PRIMARY KEY" };
            foreach (var p in props)
            {
                if (string.Equals(p.Name, pkColumn, StringComparison.OrdinalIgnoreCase)) continue;
                defs.Add($"`{EscapeIdent(p.Name)}` {GetMySqlColumnType(p.PropertyType)} NULL");
            }
            using var cmd = new MySqlCommand($"CREATE TABLE IF NOT EXISTS `{EscapeIdent(tableName)}` ({string.Join(", ", defs)}) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;", conn);
            cmd.ExecuteNonQuery();
        }

        private static void EnsureSchemaTables(
            MySqlConnection conn,
            string dbName,
            List<DatabaseSchemaCatalog.TableSchema> schemas,
            List<TableInitResult> results)
        {
            foreach (var schema in schemas)
            {
                try
                {
                    var existed = TableExists(conn, schema.TableName);
                    if (!existed)
                    {
                        using var cmd = new MySqlCommand(schema.CreateSql, conn);
                        cmd.ExecuteNonQuery();
                    }
                    results.Add(new TableInitResult
                    {
                        Database = dbName,
                        TableName = schema.TableName,
                        Action = existed ? "已存在(安全保留)" : "新建表",
                        Success = true,
                        Message = "成功"
                    });
                }
                catch (Exception ex)
                {
                    results.Add(new TableInitResult
                    {
                        Database = dbName,
                        TableName = schema.TableName,
                        Action = "建表失败",
                        Success = false,
                        Message = ex.Message
                    });
                }
            }
        }

        private static void EnsureMissingColumns<T>(
            MySqlConnection conn,
            string dbName,
            string tableName,
            string pkColumn,
            List<TableInitResult> results) where T : class, new()
        {
            try
            {
                if (!TableExists(conn, tableName)) return;
                var actualTable = ResolveActualTableName(conn, tableName);
                var existingCols = GetTableColumns(conn, actualTable);
                int addedCols = 0;
                foreach (var p in GetMappedProperties<T>())
                {
                    if (string.Equals(p.Name, pkColumn, StringComparison.OrdinalIgnoreCase)) continue;
                    if (existingCols.ContainsKey(p.Name)) continue;
                    using var alterCmd = new MySqlCommand(
                        $"ALTER TABLE `{EscapeIdent(actualTable)}` ADD COLUMN `{EscapeIdent(p.Name)}` {GetMySqlColumnType(p.PropertyType)} NULL;", conn);
                    alterCmd.ExecuteNonQuery();
                    addedCols++;
                }
                if (addedCols > 0)
                {
                    results.Add(new TableInitResult
                    {
                        Database = dbName,
                        TableName = tableName,
                        Action = $"补齐 {addedCols} 个新字段",
                        Success = true,
                        Message = "成功"
                    });
                }
            }
            catch (Exception ex)
            {
                results.Add(new TableInitResult
                {
                    Database = dbName,
                    TableName = tableName,
                    Action = "补列失败",
                    Success = false,
                    Message = ex.Message
                });
            }
        }

        private static void BackfillCommonConfigDefaults(MySqlConnection conn, string dbName, List<TableInitResult> results)
        {
            try
            {
                if (!TableExists(conn, nameof(CommonConfigInfo))) return;
                var actualTable = ResolveActualTableName(conn, nameof(CommonConfigInfo));
                var cols = GetTableColumns(conn, actualTable);
                if (!cols.ContainsKey("DeviceName") || !cols.ContainsKey("Customer")) return;

                using var cmd = new MySqlCommand(
                    $"UPDATE `{EscapeIdent(actualTable)}` SET `{EscapeIdent(cols["DeviceName"])}` = COALESCE(NULLIF(TRIM(`{EscapeIdent(cols["DeviceName"])}`), ''), @dev), `{EscapeIdent(cols["Customer"])}` = COALESCE(NULLIF(TRIM(`{EscapeIdent(cols["Customer"])}`), ''), @cus)", conn);
                cmd.Parameters.AddWithValue("@dev", CommonConfigInfo.DefaultDeviceName);
                cmd.Parameters.AddWithValue("@cus", "Default");
                var affected = cmd.ExecuteNonQuery();
                if (affected > 0)
                {
                    results.Add(new TableInitResult
                    {
                        Database = dbName,
                        TableName = nameof(CommonConfigInfo),
                        Action = "补齐空缺默认机台名称/客户",
                        Success = true,
                        Message = $"DeviceName={CommonConfigInfo.DefaultDeviceName}, Customer=Default"
                    });
                }
            }
            catch { }
        }

        private static string EscapeIdent(string ident) => ident.Replace("`", "");

        #endregion

        public static string BuildMySqlSuggestion(string errorMessage, DatabaseConnectionSettings settings)
        {
            var msg = errorMessage.ToLowerInvariant();
            if (msg.Contains("access denied"))
                return $"账号或密码错误：请确认 MySQL 用户 '{settings.UserId}' 密码正确，且允许从当前主机访问。";
            if (msg.Contains("unknown database"))
                return $"数据库 '{settings.BaseDatabase}' 尚未创建：请直接点击“安全初始化数据库（不删旧数据）”自动建库。";
            if (msg.Contains("unable to connect") || msg.Contains("actively refused") || msg.Contains("timed out"))
                return $"无法连接到 {settings.Host}:{settings.Port}：请检查 MySQL 服务是否已启动、IP/端口是否正确、防火墙是否放行 {settings.Port} 端口。";
            return "请核对 MySQL 服务状态、连接参数（IP/端口/账号/密码）以及网络连通性。";
        }
    }
}

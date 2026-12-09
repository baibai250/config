using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;

namespace JZNB.AOI.InitDB.Models
{
    /// <summary>
    /// MySQL 连接参数与目标配置文件路径模型
    /// </summary>
    public partial class DatabaseConnectionSettings : ObservableObject
    {
        [ObservableProperty]
        private string host = "127.0.0.1";

        [ObservableProperty]
        private int port = 3306;

        [ObservableProperty]
        private string userId = "root";

        [ObservableProperty]
        private string password = "123456";

        [ObservableProperty]
        private string baseDatabase = "JZNB.AOI.Base";

        [ObservableProperty]
        private string jobDatabase = "JZNB.AOI.Job";

        [ObservableProperty]
        private string logDatabase = "JZNB.AOI.Log";

        [ObservableProperty]
        private string mainConfigPath = string.Empty;

        [ObservableProperty]
        private string localConfigPath = string.Empty;

        public string BuildConnectionString(string databaseName)
        {
            var portPart = Port > 0 && Port != 3306 ? $"Port={Port};" : string.Empty;
            return $"Data Source={Host};{portPart}Initial Catalog={databaseName};User Id={UserId};Password={Password};Charset=utf8;";
        }

        public string BaseConnStr => BuildConnectionString(BaseDatabase);
        public string JobConnStr => BuildConnectionString(JobDatabase);
        public string LogConnStr => BuildConnectionString(LogDatabase);

        public void ParseFromConnectionString(string? baseConnStr, string? jobConnStr = null, string? logConnStr = null)
        {
            if (string.IsNullOrWhiteSpace(baseConnStr)) return;

            var map = ParseKeyValues(baseConnStr);
            if (TryGet(map, out var hostVal, "Data Source", "Server", "Host"))
                Host = hostVal;
            if (TryGet(map, out var portVal, "Port") && int.TryParse(portVal, out var parsedPort))
                Port = parsedPort;
            else
                Port = 3306;
            if (TryGet(map, out var userVal, "User Id", "Uid", "User", "Username"))
                UserId = userVal;
            if (TryGet(map, out var pwdVal, "Password", "Pwd"))
                Password = pwdVal;
            if (TryGet(map, out var baseDbVal, "Initial Catalog", "Database"))
                BaseDatabase = baseDbVal;

            if (!string.IsNullOrWhiteSpace(jobConnStr))
            {
                var jobMap = ParseKeyValues(jobConnStr);
                if (TryGet(jobMap, out var jobDbVal, "Initial Catalog", "Database"))
                    JobDatabase = jobDbVal;
            }

            if (!string.IsNullOrWhiteSpace(logConnStr))
            {
                var logMap = ParseKeyValues(logConnStr);
                if (TryGet(logMap, out var logDbVal, "Initial Catalog", "Database"))
                    LogDatabase = logDbVal;
            }
        }

        private static Dictionary<string, string> ParseKeyValues(string connStr)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in connStr.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var idx = part.IndexOf('=');
                if (idx <= 0) continue;
                var key = part[..idx].Trim();
                var val = part[(idx + 1)..].Trim();
                dict[key] = val;
            }
            return dict;
        }

        private static bool TryGet(Dictionary<string, string> map, out string value, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (map.TryGetValue(key, out var found) && !string.IsNullOrEmpty(found))
                {
                    value = found;
                    return true;
                }
            }
            value = string.Empty;
            return false;
        }
    }
}

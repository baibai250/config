using System;
using System.IO;
using System.Text;

namespace JZNB.AOI.InitDB.Services
{
    /// <summary>
    /// 崩溃异常与全面诊断实时落盘日志服务（每条立即 Flush，便于定位非托管原生闪退）
    /// </summary>
    internal static class CrashLogService
    {
        private static readonly object FileLock = new();

        public static string LogDirectory
        {
            get
            {
                var dir = Path.Combine(AppContext.BaseDirectory, "logs");
                try { Directory.CreateDirectory(dir); } catch { }
                return dir;
            }
        }

        public static string CrashLogPath => Path.Combine(LogDirectory, $"crash_{DateTime.Now:yyyyMMdd}.log");
        public static string DiagTracePath => Path.Combine(LogDirectory, $"diag_trace_{DateTime.Now:yyyyMMdd}.log");

        public static void WriteCrash(string source, Exception? ex)
        {
            var sb = new StringBuilder();
            sb.AppendLine("============================================================");
            sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] 未处理异常 ({source})");
            if (ex != null)
            {
                sb.AppendLine($"类型: {ex.GetType().FullName}");
                sb.AppendLine($"消息: {ex.Message}");
                sb.AppendLine("堆栈:");
                sb.AppendLine(ex.ToString());
            }
            else
            {
                sb.AppendLine("(异常对象为空)");
            }
            AppendFlush(CrashLogPath, sb.ToString());
        }

        public static void WriteDiagTrace(string message)
        {
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}";
            AppendFlush(DiagTracePath, line);
        }

        private static void AppendFlush(string path, string content)
        {
            lock (FileLock)
            {
                try
                {
                    using var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    using var sw = new StreamWriter(fs, new UTF8Encoding(false));
                    sw.Write(content);
                    sw.Flush();
                    fs.Flush(true);
                }
                catch
                {
                    // 日志落盘失败不影响主流程
                }
            }
        }
    }
}

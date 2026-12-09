using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace JZNB.AOI.InitDB.Services
{
    /// <summary>
    /// 读写主程序及本工具的 App.config / *.dll.config（保留原 XML 注释与结构）
    /// </summary>
    public static class AppConfigHelper
    {
        /// <summary>
        /// 自动探测主程序配置文件路径（兼容部署目录与开发源码目录）
        /// </summary>
        public static string DetectMainConfigPath()
        {
            var baseDir = AppContext.BaseDirectory;
            var candidates = new List<string>
            {
                // 同目录部署（最常见：与 JZNB.AOI.Main 放在同一运行目录）
                Path.Combine(baseDir, "JZNB.AOI.Main.dll.config"),
                Path.Combine(baseDir, "JZNB.AOI.Main.exe.config"),
                // 独立目录 E:\code\config 或 E:\code\config\dist\AOI初始化配置工具-x.y.z\
                Path.GetFullPath(Path.Combine(baseDir, @"..\..\..\AB1\Code\JZNB.AOI.Main\App.config")),
                Path.GetFullPath(Path.Combine(baseDir, @"..\..\..\..\AB1\Code\JZNB.AOI.Main\App.config")),
                // 开发环境：从 JZNB.AOI.InitDB\bin\Debug\net8.0-windows 向上查找
                Path.GetFullPath(Path.Combine(baseDir, @"..\..\..\..\JZNB.AOI.Main\App.config")),
                Path.GetFullPath(Path.Combine(baseDir, @"..\..\..\..\JZNB.AOI.Main\bin\Debug\net8.0-windows\JZNB.AOI.Main.dll.config")),
                Path.GetFullPath(Path.Combine(baseDir, @"..\..\..\JZNB.AOI.Main\App.config"))
            };

            foreach (var path in candidates)
            {
                if (File.Exists(path))
                    return path;
            }

            return string.Empty;
        }

        /// <summary>
        /// 获取当前工具自身生效的配置文件路径
        /// </summary>
        public static string GetLocalConfigPath()
        {
            var runtimeConfig = AppContext.GetData("APP_CONFIG_FILE") as string;
            if (!string.IsNullOrWhiteSpace(runtimeConfig) && File.Exists(runtimeConfig))
                return runtimeConfig;

            var exeName = Path.GetFileNameWithoutExtension(Environment.ProcessPath);
            var configName = string.IsNullOrWhiteSpace(exeName) ? "JZNB.AOI.InitDB.dll.config" : $"{exeName}.dll.config";
            return Path.Combine(AppContext.BaseDirectory, configName);
        }

        public static Dictionary<string, string> ReadAppSettings(string configPath)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath))
                return result;

            var doc = XDocument.Load(configPath);
            var appSettings = doc.Root?.Element("appSettings");
            if (appSettings == null)
                return result;

            foreach (var add in appSettings.Elements("add"))
            {
                var key = add.Attribute("key")?.Value;
                var value = add.Attribute("value")?.Value ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(key))
                    result[key] = value;
            }

            return result;
        }

        public static void WriteAppSettings(string configPath, IDictionary<string, string> updates)
        {
            if (string.IsNullOrWhiteSpace(configPath))
                throw new ArgumentException("配置文件路径不能为空", nameof(configPath));

            XDocument doc;
            if (File.Exists(configPath))
            {
                doc = XDocument.Load(configPath, LoadOptions.PreserveWhitespace);
            }
            else
            {
                var dir = Path.GetDirectoryName(configPath);
                if (!string.IsNullOrWhiteSpace(dir))
                    Directory.CreateDirectory(dir);
                doc = new XDocument(new XElement("configuration", new XElement("appSettings")));
            }

            var root = doc.Root ?? new XElement("configuration");
            if (doc.Root == null) doc.Add(root);

            var appSettings = root.Element("appSettings");
            if (appSettings == null)
            {
                appSettings = new XElement("appSettings");
                root.Add(appSettings);
            }

            foreach (var kv in updates)
            {
                var existing = appSettings.Elements("add")
                    .FirstOrDefault(e => string.Equals(e.Attribute("key")?.Value, kv.Key, StringComparison.OrdinalIgnoreCase));

                if (existing != null)
                {
                    var valAttr = existing.Attribute("value");
                    if (valAttr != null) valAttr.Value = kv.Value;
                    else existing.SetAttributeValue("value", kv.Value);
                }
                else
                {
                    appSettings.Add(new XElement("add",
                        new XAttribute("key", kv.Key),
                        new XAttribute("value", kv.Value)));
                }
            }

            // 写入前自动备份一份 .bak，防止误改
            if (File.Exists(configPath))
            {
                var backupPath = configPath + ".bak";
                File.Copy(configPath, backupPath, overwrite: true);
            }

            doc.Save(configPath);
        }
    }
}

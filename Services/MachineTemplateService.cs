using JZNB.AOI.InitDB.Models;
using Newtonsoft.Json;
using System;
using System.IO;

namespace JZNB.AOI.InitDB.Services
{
    /// <summary>
    /// 机台部署配置模板（JSON）导出与导入服务
    /// </summary>
    public static class MachineTemplateService
    {
        private static readonly JsonSerializerSettings SerializerSettings = new()
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Include
        };

        public static void ExportTemplate(string filePath, MachineDeployTemplate template)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("导出路径不能为空", nameof(filePath));

            template.ExportedAt = DateTime.Now;
            var json = JsonConvert.SerializeObject(template, SerializerSettings);
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(filePath, json);
        }

        public static MachineDeployTemplate ImportTemplate(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                throw new FileNotFoundException("找不到模板文件", filePath);

            var json = File.ReadAllText(filePath);
            var template = JsonConvert.DeserializeObject<MachineDeployTemplate>(json, SerializerSettings);
            if (template == null)
                throw new InvalidDataException("模板 JSON 格式无效或为空");

            return template;
        }
    }
}

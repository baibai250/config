using CommunityToolkit.Mvvm.Input;
using JZNB.AOI.InitDB.Models;
using JZNB.AOI.InitDB.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;

namespace JZNB.AOI.InitDB.ViewModels
{
    public partial class CommonConfigViewModel : PageViewModelBase
    {
        public Array MapFormats { get; } = Enum.GetValues(typeof(eMapFormat));

        public CommonConfigViewModel(DeployWorkspaceState workspace)
            : base(
                workspace,
                "通用配置与硬件开关",
                "设置机台信息、数据目录以及各硬件模块的启用总开关")
        {
        }

        [RelayCommand]
        private void CreateMissingDirectories()
        {
            var cfg = Workspace.CommonConfig;
            var paths = new[]
            {
                ("配方根目录", cfg.RecipeRootPath),
                ("产品数据目录", cfg.ProdDataPath),
                ("测试数据目录", cfg.TestDataPath)
            };

            var logs = new List<string>();
            foreach (var (label, path) in paths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                try
                {
                    if (!Directory.Exists(path))
                    {
                        Directory.CreateDirectory(path);
                        logs.Add($"[新建] {label}: {path}");
                    }
                    else
                    {
                        logs.Add($"[已存在] {label}: {path}");
                    }
                }
                catch (Exception ex)
                {
                    logs.Add($"[失败] {label} ({path}): {ex.Message}");
                }
            }
            Workspace.StatusMessage = "目录检查/创建完成。";
            MessageBox.Show(string.Join("\n", logs), "目录检查结果", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}

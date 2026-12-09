using CommunityToolkit.Mvvm.Input;
using JZNB.AOI.InitDB.Models;
using JZNB.AOI.InitDB.Services;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace JZNB.AOI.InitDB.ViewModels
{
    public partial class DiagnosticsViewModel : PageViewModelBase
    {
        private readonly DeployDatabaseService _dbService;
        private readonly HardwareDiagnosticService _diagService;
        private readonly CameraDiscoveryService _cameraService;

        public ObservableCollection<NetworkAdapterInfo> LocalAdapters => Workspace.LocalAdapters;
        public ObservableCollection<SerialPortInfo> LocalSerialPorts => Workspace.LocalSerialPorts;
        public ObservableCollection<DiagnosticItem> DiagnosticItems => Workspace.DiagnosticItems;
        public ObservableCollection<DiscoveredCameraItem> DiscoveredCameras => Workspace.DiscoveredCameras;

        public int PassCount => DiagnosticItems.Count(i => i.Status == DiagnosticStatus.Pass);
        public int WarningCount => DiagnosticItems.Count(i => i.Status == DiagnosticStatus.Warning);
        public int FailCount => DiagnosticItems.Count(i => i.Status == DiagnosticStatus.Fail);

        public DiagnosticsViewModel(
            DeployWorkspaceState workspace,
            DeployDatabaseService dbService,
            HardwareDiagnosticService diagService,
            CameraDiscoveryService cameraService)
            : base(
                workspace,
                "一键连不上诊断中心",
                "全面检查本机网卡网段、串口、MySQL、目录权限及各启用硬件，生成中文排障建议")
        {
            _dbService = dbService;
            _diagService = diagService;
            _cameraService = cameraService;

            DiagnosticItems.CollectionChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(PassCount));
                OnPropertyChanged(nameof(WarningCount));
                OnPropertyChanged(nameof(FailCount));
            };
        }

        [RelayCommand]
        private void RefreshLocalEnv()
            => Workspace.RefreshLocalEnv();

        [RelayCommand]
        public async Task RunFullDiagnosticsAsync()
        {
            await Workspace.RunBusyAsync("正在执行一键全面体检（数据库 / 路径 / 网段 / 端口 / 硬件 SDK / 在线相机）...", async () =>
            {
                CrashLogService.WriteDiagTrace("========== 开始执行一键全面诊断 ==========");
                DiagnosticItems.Clear();

                CrashLogService.WriteDiagTrace("[0] 刷新本机网卡与串口环境");
                Workspace.RefreshLocalEnv();

                // 使用只读快照传给后台任务，防止实时网卡监听在 UI 线程修改集合引发并发异常
                IReadOnlyList<NetworkAdapterInfo> adapterSnapshot = LocalAdapters.ToList();
                var cfg = Workspace.CommonConfig;

                // 1. MySQL
                await RunStepAsync("数据库", "MySQL 连接测试", () => _dbService.TestConnectionAsync(Workspace.DbSettings));

                // 2. 目录权限
                RunSyncStep("路径与权限", "配方根目录 (RecipeRootPath)", () => _diagService.TestDirectoryWritable("配方根目录 (RecipeRootPath)", cfg.RecipeRootPath));
                RunSyncStep("路径与权限", "产品数据目录 (ProdDataPath)", () => _diagService.TestDirectoryWritable("产品数据目录 (ProdDataPath)", cfg.ProdDataPath));
                RunSyncStep("路径与权限", "测试数据目录 (TestDataPath)", () => _diagService.TestDirectoryWritable("测试数据目录 (TestDataPath)", cfg.TestDataPath));

                // 3. EFEM
                if (cfg.EFEMEnable)
                {
                    foreach (var efem in Workspace.EfemConfigs.ToList())
                    {
                        var label = $"EFEM ({efem.Brand})";
                        await RunStepAsync("EFEM", label, () => _diagService.TestPingAndTcpAsync("EFEM", label, efem.IP, efem.Port, 1800, adapterSnapshot));
                    }
                }
                else
                {
                    DiagnosticItems.Add(CreateSkipped("EFEM", "EFEM 通信", "未启用 (EFEMEnable=false)"));
                }

                // 4. EAP
                foreach (var eap in Workspace.EapConfigs.ToList())
                {
                    await RunStepAsync("EAP/SECS", "EAP 本机 IP 与端口检查", () => _diagService.TestEapLocalBindingAsync(eap, adapterSnapshot));
                }

                // 5. ACS
                if (cfg.ACSEnable)
                {
                    await RunStepAsync("运动控制", "ACS 控制器真实连接 (SDK)", () => _diagService.TestAcsSdkAsync(HardwareDiagnosticService.HardcodedAcsIp, adapterSnapshot));
                }
                else
                {
                    DiagnosticItems.Add(CreateSkipped("运动控制", "ACS 控制器", "未启用 (ACSEnable=false)"));
                }

                // 6. 光源
                foreach (var light in Workspace.LightInfos.Where(l => l.Enable).ToList())
                {
                    var lightLabel = $"光源 [{light.LightBrand} / {light.CameraType}]";
                    await RunStepAsync("光源", lightLabel, () => _diagService.TestLightSdkAsync(light, adapterSnapshot));
                    if (!string.IsNullOrWhiteSpace(light.DarkFieldTcpIpAddress))
                    {
                        var darkLabel = $"暗场光源 [{light.CameraType}]";
                        await RunStepAsync("光源", darkLabel, () => _diagService.TestPingAndTcpAsync("光源", darkLabel, light.DarkFieldTcpIpAddress, light.TcpPort, 1500, adapterSnapshot));
                    }
                }

                // 7. 转塔
                foreach (var turret in Workspace.TurretConfigs.Where(t => t.Enable).ToList())
                {
                    var turretLabel = $"转塔 [{turret.Name}]";
                    await RunStepAsync("转塔", turretLabel, () => turret.Protocol == Protocol.SerialPort
                        ? _diagService.TestSerialPortAsync("转塔", turretLabel, turret.SerialPort, turret.SerialPortBaudRate)
                        : _diagService.TestPingAndTcpAsync("转塔", turretLabel, turret.TcpIpAddress, turret.TcpPort, 1500, adapterSnapshot));
                }

                // 8. 传感器与干涉仪
                if (cfg.MICSensorEnable)
                    await RunStepAsync("传感器", "MIC 测厚传感器", () => _diagService.TestPingAndTcpAsync("传感器", "MIC 测厚传感器", cfg.GetThicknessSensorAddress("MIC"), null, 1500, adapterSnapshot));
                if (cfg.CHRSensorEnable)
                    await RunStepAsync("传感器", "CHR 测厚传感器", () => _diagService.TestPingAndTcpAsync("传感器", "CHR 测厚传感器", cfg.GetThicknessSensorAddress("CHR"), null, 1500, adapterSnapshot));
                if (cfg.WLISensorEnable)
                    await RunStepAsync("传感器", "WLI 传感器", () => _diagService.TestPingAndTcpAsync("传感器", "WLI 传感器", cfg.GetThicknessSensorAddress("WLI"), null, 1500, adapterSnapshot));
                if (cfg.RLISensorEnable)
                    await RunStepAsync("传感器", "RLI 传感器", () => _diagService.TestPingAndTcpAsync("传感器", "RLI 传感器", cfg.GetThicknessSensorAddress("RLI"), null, 1500, adapterSnapshot));
                if (cfg.STILSensorEnable || cfg.TTVEnable)
                {
                    await RunStepAsync("传感器", "STIL 测高(主程序固定IP)", () => _diagService.TestPingAndTcpAsync("传感器", "STIL 测高(主程序固定IP)", HardwareDiagnosticService.HardcodedStilHeightIp, null, 1500, adapterSnapshot));
                    await RunStepAsync("传感器", "STIL 测厚(主程序固定IP)", () => _diagService.TestPingAndTcpAsync("传感器", "STIL 测厚(主程序固定IP)", HardwareDiagnosticService.HardcodedStilThicknessIp, null, 1500, adapterSnapshot));
                }
                if (cfg.EnableInterferometer)
                {
                    await RunStepAsync("干涉仪", "干涉仪 Z 控制器", () => _diagService.TestPingAndTcpAsync("干涉仪", "干涉仪 Z 控制器", HardwareDiagnosticService.DefaultInterferometerZIp, null, 1500, adapterSnapshot));
                }

                // 9. 在线相机扫描
                try
                {
                    CrashLogService.WriteDiagTrace("[相机扫描] 开始 ScanAllCamerasAsync");
                    var camSummary = await _cameraService.ScanAllCamerasAsync();
                    DiscoveredCameras.Clear();
                    foreach (var c in camSummary.Cameras)
                        DiscoveredCameras.Add(c);
                    foreach (var d in camSummary.BrandDiagnostics)
                        DiagnosticItems.Add(d);
                    CrashLogService.WriteDiagTrace($"[相机扫描] 完成，发现 {camSummary.Cameras.Count} 台在线相机");
                }
                catch (Exception ex)
                {
                    CrashLogService.WriteCrash("RunFullDiagnosticsAsync.ScanAllCameras", ex);
                    DiagnosticItems.Add(new DiagnosticItem
                    {
                        Category = "相机扫描",
                        Name = "在线相机枚举",
                        Target = "All Brands",
                        Status = DiagnosticStatus.Fail,
                        Detail = $"扫描异常: {ex.Message}",
                        Suggestion = $"详细异常已写入 {CrashLogService.CrashLogPath}"
                    });
                }

                Workspace.StatusMessage = $"全面体检完成：通过 {PassCount} 项 | 警告 {WarningCount} 项 | 失败 {FailCount} 项。";
                CrashLogService.WriteDiagTrace($"========== 全面诊断结束：通过 {PassCount} | 警告 {WarningCount} | 失败 {FailCount} ==========");
                Workspace.RequestNavigate(5);
            });
        }

        private async Task RunStepAsync(string category, string name, Func<Task<DiagnosticItem>> step)
        {
            CrashLogService.WriteDiagTrace($"[开始] [{category}] {name}");
            try
            {
                var item = await step();
                DiagnosticItems.Add(item);
                CrashLogService.WriteDiagTrace($"[完成] [{category}] {name} -> {item.StatusText} ({item.ElapsedMs}ms): {item.Detail}");
            }
            catch (Exception ex)
            {
                CrashLogService.WriteCrash($"DiagStep:{category}/{name}", ex);
                DiagnosticItems.Add(new DiagnosticItem
                {
                    Category = category,
                    Name = name,
                    Target = "-",
                    Status = DiagnosticStatus.Fail,
                    Detail = $"检测步骤异常: {ex.Message}",
                    Suggestion = $"详细异常已写入 {CrashLogService.CrashLogPath}"
                });
            }
        }

        private void RunSyncStep(string category, string name, Func<DiagnosticItem> step)
        {
            CrashLogService.WriteDiagTrace($"[开始] [{category}] {name}");
            try
            {
                var item = step();
                DiagnosticItems.Add(item);
                CrashLogService.WriteDiagTrace($"[完成] [{category}] {name} -> {item.StatusText} ({item.ElapsedMs}ms): {item.Detail}");
            }
            catch (Exception ex)
            {
                CrashLogService.WriteCrash($"DiagStep:{category}/{name}", ex);
                DiagnosticItems.Add(new DiagnosticItem
                {
                    Category = category,
                    Name = name,
                    Target = "-",
                    Status = DiagnosticStatus.Fail,
                    Detail = $"检测步骤异常: {ex.Message}",
                    Suggestion = $"详细异常已写入 {CrashLogService.CrashLogPath}"
                });
            }
        }

        [RelayCommand]
        private void ExportDiagnosticReport()
        {
            var dialog = new SaveFileDialog
            {
                Title = "导出诊断报告（可发给研发协助排查）",
                Filter = "文本报告 (*.txt)|*.txt",
                FileName = $"AOI部署诊断报告_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
            };
            if (dialog.ShowDialog() != true) return;

            try
            {
                var report = _diagService.BuildTextReport(Workspace.DbSettings, Workspace.CommonConfig, LocalAdapters.ToList(), LocalSerialPorts.ToList(), DiagnosticItems.ToList());
                File.WriteAllText(dialog.FileName, report);
                Workspace.StatusMessage = $"诊断报告已导出: {dialog.FileName}";
                MessageBox.Show($"诊断报告已导出：\n{dialog.FileName}", "导出成功", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"导出诊断报告失败：\n{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static DiagnosticItem CreateSkipped(string category, string name, string reason)
        {
            return new DiagnosticItem
            {
                Category = category,
                Name = name,
                Target = "-",
                Status = DiagnosticStatus.Skipped,
                Detail = reason,
                Suggestion = "如需使用请先在“通用配置与硬件开关”中勾选启用"
            };
        }
    }
}

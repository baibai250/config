using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JZNB.AOI.InitDB.Models;
using JZNB.AOI.InitDB.Services;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;

namespace JZNB.AOI.InitDB.ViewModels
{
    /// <summary>
    /// 主壳层 ViewModel：负责左侧导航切换、顶部全局操作栏（读写数据库/模板导入导出/全面诊断）与底部日志状态
    /// </summary>
    public partial class MainViewModel : ObservableObject, IDisposable
    {
        private readonly IReadOnlyList<PageViewModelBase> _pages;
        private readonly DiagnosticsViewModel _diagnosticsViewModel;
        private bool _disposed;

        public DeployWorkspaceState Workspace { get; }

        public string AppVersion { get; } = ReadAppVersion();
        public string AppVersionTag => $"v{AppVersion}";
        public string WindowTitle => $"AOI 初始化配置工具 v{AppVersion}";

        [ObservableProperty]
        private int selectedTabIndex;

        public PageViewModelBase CurrentPage => _pages[SelectedTabIndex];

        private static string ReadAppVersion()
        {
            var asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
            var infoVer = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(infoVer))
                return infoVer.Split('+')[0].Trim();

            var ver = asm.GetName().Version;
            return ver != null ? $"{ver.Major}.{ver.Minor}.{ver.Build}" : "1.0.0";
        }

        public MainViewModel(
            DeployWorkspaceState workspace,
            DatabaseInitViewModel databaseInitViewModel,
            CommonConfigViewModel commonConfigViewModel,
            DeviceCommViewModel deviceCommViewModel,
            CameraConfigViewModel cameraConfigViewModel,
            NetworkConfigViewModel networkConfigViewModel,
            DiagnosticsViewModel diagnosticsViewModel)
        {
            Workspace = workspace;
            _diagnosticsViewModel = diagnosticsViewModel;
            _pages = new PageViewModelBase[]
            {
                databaseInitViewModel,
                commonConfigViewModel,
                deviceCommViewModel,
                cameraConfigViewModel,
                networkConfigViewModel,
                diagnosticsViewModel
            };

            Workspace.NavigateRequested += OnNavigateRequested;
        }

        private void OnNavigateRequested(int pageIndex)
        {
            if (pageIndex >= 0 && pageIndex < _pages.Count)
                SelectedTabIndex = pageIndex;
        }

        partial void OnSelectedTabIndexChanged(int value)
        {
            OnPropertyChanged(nameof(CurrentPage));

            // 切到“通用配置 / 设备通信 / 相机配置”页且尚未从数据库加载时，自动静默拉取数据库配置
            if (value is 1 or 2 or 3 && !Workspace.HasLoadedFromDb && !Workspace.IsBusy)
            {
                _ = Workspace.TryAutoLoadFromDatabaseAsync();
            }
        }

        public Task TryAutoLoadFromDatabaseAsync()
            => Workspace.TryAutoLoadFromDatabaseAsync();

        [RelayCommand]
        private void ClearLog()
            => Workspace.ClearLog();

        [RelayCommand]
        private Task LoadFromDatabaseAsync()
            => Workspace.LoadFromDatabaseAsync();

        [RelayCommand]
        private Task SaveAllToDatabaseAsync()
            => Workspace.SaveAllToDatabaseAsync();

        [RelayCommand]
        private Task RunFullDiagnosticsAsync()
            => _diagnosticsViewModel.RunFullDiagnosticsAsync();

        [RelayCommand]
        private void ExportTemplate()
        {
            var cfg = Workspace.CommonConfig;
            var dialog = new SaveFileDialog
            {
                Title = "导出机台部署配置模板",
                Filter = "JSON 模板文件 (*.json)|*.json",
                FileName = $"{cfg.DeviceName}_{cfg.Customer}_部署模板.json"
            };
            if (dialog.ShowDialog() != true) return;

            try
            {
                var template = new MachineDeployTemplate
                {
                    MachineTag = $"{cfg.DeviceName}-{cfg.Customer}",
                    Description = $"导出自 {Workspace.DbSettings.Host}/{Workspace.DbSettings.BaseDatabase}",
                    CommonConfig = cfg,
                    EfemConfigs = Workspace.EfemConfigs.ToList(),
                    EapConfigs = Workspace.EapConfigs.ToList(),
                    LightInfos = Workspace.LightInfos.ToList(),
                    TurretConfigs = Workspace.TurretConfigs.ToList(),
                    BopixelCameras = Workspace.BopixelCameras.ToList(),
                    HkCameras = Workspace.HkCameras.ToList(),
                    DahengCameras = Workspace.DahengCameras.ToList(),
                    ToupCameras = Workspace.ToupCameras.ToList()
                };
                MachineTemplateService.ExportTemplate(dialog.FileName, template);
                Workspace.StatusMessage = $"已导出机台模板: {dialog.FileName}";
                MessageBox.Show($"机台配置模板导出成功：\n{dialog.FileName}", "导出成功", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"导出模板失败：\n{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        [RelayCommand]
        private void ImportTemplate()
        {
            var dialog = new OpenFileDialog
            {
                Title = "导入机台部署配置模板",
                Filter = "JSON 模板文件 (*.json)|*.json|所有文件 (*.*)|*.*"
            };
            if (dialog.ShowDialog() != true) return;

            try
            {
                var template = MachineTemplateService.ImportTemplate(dialog.FileName);
                if (template.CommonConfig != null)
                {
                    template.CommonConfig.Id = Workspace.CommonConfig.Id;
                    Workspace.CommonConfig = template.CommonConfig;
                }
                if (template.EfemConfigs.Count > 0) DeployWorkspaceState.ReplaceCollection(Workspace.EfemConfigs, template.EfemConfigs);
                if (template.EapConfigs.Count > 0) DeployWorkspaceState.ReplaceCollection(Workspace.EapConfigs, template.EapConfigs);
                if (template.LightInfos.Count > 0) DeployWorkspaceState.ReplaceCollection(Workspace.LightInfos, template.LightInfos);
                if (template.TurretConfigs.Count > 0) DeployWorkspaceState.ReplaceCollection(Workspace.TurretConfigs, template.TurretConfigs);
                if (template.BopixelCameras.Count > 0) DeployWorkspaceState.ReplaceCollection(Workspace.BopixelCameras, template.BopixelCameras);
                if (template.HkCameras.Count > 0) DeployWorkspaceState.ReplaceCollection(Workspace.HkCameras, template.HkCameras);
                if (template.DahengCameras.Count > 0) DeployWorkspaceState.ReplaceCollection(Workspace.DahengCameras, template.DahengCameras);
                if (template.ToupCameras.Count > 0) DeployWorkspaceState.ReplaceCollection(Workspace.ToupCameras, template.ToupCameras);

                Workspace.StatusMessage = $"已导入模板 [{template.MachineTag}]，请核对 IP 与相机序列号后点击“保存全部配置到数据库”。";
                MessageBox.Show($"模板导入成功（来源: {template.MachineTag}，导出时间: {template.ExportedAt:yyyy-MM-dd HH:mm}）！\n\n请核对本机 IP 和相机序列号，然后点击顶部“保存全部配置到数据库”生效。",
                    "导入成功", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"导入模板失败：\n{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Workspace.NavigateRequested -= OnNavigateRequested;
            Workspace.Dispose();
        }
    }
}

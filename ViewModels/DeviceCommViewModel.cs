using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JZNB.AOI.InitDB.Models;
using JZNB.AOI.InitDB.Services;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace JZNB.AOI.InitDB.ViewModels
{
    public partial class DeviceCommViewModel : PageViewModelBase
    {
        private readonly HardwareDiagnosticService _diagService;

        [ObservableProperty]
        private LightInfo? selectedLight;

        [ObservableProperty]
        private TurretConfig? selectedTurret;

        public ObservableCollection<EFEMConfigInfo> EfemConfigs => Workspace.EfemConfigs;
        public ObservableCollection<EAPConfigInfo> EapConfigs => Workspace.EapConfigs;
        public ObservableCollection<LightInfo> LightInfos => Workspace.LightInfos;
        public ObservableCollection<TurretConfig> TurretConfigs => Workspace.TurretConfigs;

        public DeviceCommViewModel(DeployWorkspaceState workspace, HardwareDiagnosticService diagService)
            : base(
                workspace,
                "设备通信参数 (IP / 串口)",
                "统一管理 EFEM、EAP、测厚传感器、光源、转塔及固定 IP 设备的通信参数与单点测试")
        {
            _diagService = diagService;
        }

        [RelayCommand]
        private async Task TestEfemAsync()
        {
            var efem = EfemConfigs.FirstOrDefault();
            if (efem == null) return;
            await Workspace.RunBusyAsync($"正在测试 EFEM ({efem.IP}:{efem.Port})...", async () =>
            {
                var item = await _diagService.TestPingAndTcpAsync("EFEM", $"EFEM ({efem.Brand})", efem.IP, efem.Port, 2000, Workspace.LocalAdapters.ToList());
                Workspace.AddOrUpdateDiagnostic(item);
                DeployWorkspaceState.ShowSingleDiagMessage(item);
            });
        }

        [RelayCommand]
        private async Task TestEapAsync()
        {
            var eap = EapConfigs.FirstOrDefault();
            if (eap == null) return;
            await Workspace.RunBusyAsync($"正在检测 EAP 本机绑定 ({eap.LocalIP}:{eap.LocalPort})...", async () =>
            {
                var item = await _diagService.TestEapLocalBindingAsync(eap, Workspace.LocalAdapters.ToList());
                Workspace.AddOrUpdateDiagnostic(item);
                DeployWorkspaceState.ShowSingleDiagMessage(item);
            });
        }

        [RelayCommand]
        private async Task TestAcsAsync()
        {
            await Workspace.RunBusyAsync($"正在测试 ACS 控制器 ({HardwareDiagnosticService.HardcodedAcsIp})...", async () =>
            {
                var item = await _diagService.TestAcsSdkAsync(HardwareDiagnosticService.HardcodedAcsIp, Workspace.LocalAdapters.ToList());
                Workspace.AddOrUpdateDiagnostic(item);
                DeployWorkspaceState.ShowSingleDiagMessage(item);
            });
        }

        [RelayCommand]
        private async Task TestSelectedLightAsync()
        {
            if (SelectedLight == null)
            {
                MessageBox.Show("请先在光源列表中选中一行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            await Workspace.RunBusyAsync($"正在测试光源 {SelectedLight.LightBrand}...", async () =>
            {
                var item = await _diagService.TestLightSdkAsync(SelectedLight, Workspace.LocalAdapters.ToList());
                Workspace.AddOrUpdateDiagnostic(item);
                DeployWorkspaceState.ShowSingleDiagMessage(item);
            });
        }

        [RelayCommand]
        private async Task TestSelectedTurretAsync()
        {
            if (SelectedTurret == null)
            {
                MessageBox.Show("请先在转塔列表中选中一行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            await Workspace.RunBusyAsync($"正在测试转塔 {SelectedTurret.Name}...", async () =>
            {
                DiagnosticItem item = SelectedTurret.Protocol == Protocol.SerialPort
                    ? await _diagService.TestSerialPortAsync("转塔", $"转塔 [{SelectedTurret.Name}]", SelectedTurret.SerialPort, SelectedTurret.SerialPortBaudRate)
                    : await _diagService.TestPingAndTcpAsync("转塔", $"转塔 [{SelectedTurret.Name}]", SelectedTurret.TcpIpAddress, SelectedTurret.TcpPort, 1800, Workspace.LocalAdapters.ToList());
                Workspace.AddOrUpdateDiagnostic(item);
                DeployWorkspaceState.ShowSingleDiagMessage(item);
            });
        }

        [RelayCommand]
        private async Task TestSensorAsync(string sensorKey)
        {
            var cfg = Workspace.CommonConfig;
            string address = sensorKey switch
            {
                "MIC" => cfg.GetThicknessSensorAddress("MIC"),
                "CHR" => cfg.GetThicknessSensorAddress("CHR"),
                "WLI" => cfg.GetThicknessSensorAddress("WLI"),
                "RLI" => cfg.GetThicknessSensorAddress("RLI"),
                "STIL_HEIGHT" => HardwareDiagnosticService.HardcodedStilHeightIp,
                "STIL_THICK" => HardwareDiagnosticService.HardcodedStilThicknessIp,
                "INTERFERO_Z" => HardwareDiagnosticService.DefaultInterferometerZIp,
                _ => string.Empty
            };

            await Workspace.RunBusyAsync($"正在测试传感器 {sensorKey} ({address})...", async () =>
            {
                var item = await _diagService.TestPingAndTcpAsync("传感器", $"{sensorKey} 传感器", address, null, 1800, Workspace.LocalAdapters.ToList());
                Workspace.AddOrUpdateDiagnostic(item);
                DeployWorkspaceState.ShowSingleDiagMessage(item);
            });
        }
    }
}

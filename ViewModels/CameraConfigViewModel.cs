using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JZNB.AOI.InitDB.Models;
using JZNB.AOI.InitDB.Services;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;

namespace JZNB.AOI.InitDB.ViewModels
{
    public partial class CameraConfigViewModel : PageViewModelBase
    {
        private readonly CameraDiscoveryService _cameraService;

        [ObservableProperty]
        private int selectedCameraTabIndex;

        [ObservableProperty]
        private DiscoveredCameraItem? selectedDiscoveredCamera;

        [ObservableProperty]
        private BopixelCameraConfig? selectedBopixelCamera;

        [ObservableProperty]
        private HKCameraConfig? selectedHkCamera;

        [ObservableProperty]
        private DahengCameraConfig? selectedDahengCamera;

        [ObservableProperty]
        private ToupCameraConfig? selectedToupCamera;

        public string CurrentCameraBrand => SelectedCameraTabIndex switch
        {
            0 => "Bopixel",
            1 => "HK",
            2 => "Daheng",
            3 => "ToupCam",
            _ => "Bopixel"
        };

        public ObservableCollection<DiscoveredCameraItem> DiscoveredCameras => Workspace.DiscoveredCameras;
        public ObservableCollection<BopixelCameraConfig> BopixelCameras => Workspace.BopixelCameras;
        public ObservableCollection<HKCameraConfig> HkCameras => Workspace.HkCameras;
        public ObservableCollection<DahengCameraConfig> DahengCameras => Workspace.DahengCameras;
        public ObservableCollection<ToupCameraConfig> ToupCameras => Workspace.ToupCameras;

        public CameraConfigViewModel(DeployWorkspaceState workspace, CameraDiscoveryService cameraService)
            : base(
                workspace,
                "相机配置与在线扫描",
                "实时枚举本机在线相机，一键绑定序列号/采集卡索引并进行 SDK 连接验证")
        {
            _cameraService = cameraService;
        }

        partial void OnSelectedCameraTabIndexChanged(int value)
            => OnPropertyChanged(nameof(CurrentCameraBrand));

        [RelayCommand]
        private async Task ScanCamerasAsync()
        {
            await Workspace.RunBusyAsync("正在扫描本机在线相机（Bopixel / 海康 / 大恒 / 图谱）...", async () =>
            {
                var summary = await _cameraService.ScanAllCamerasAsync();
                DiscoveredCameras.Clear();
                foreach (var cam in summary.Cameras)
                    DiscoveredCameras.Add(cam);
                foreach (var d in summary.BrandDiagnostics)
                    Workspace.AddOrUpdateDiagnostic(d);

                Workspace.StatusMessage = $"相机扫描完成：共发现 {DiscoveredCameras.Count} 台在线相机。";
            });
        }

        [RelayCommand]
        private void AddCameraRow(string brand)
        {
            switch (brand)
            {
                case "Bopixel":
                    var bp = new BopixelCameraConfig { Name = $"BopixelCamera{BopixelCameras.Count + 1}", CameraType = CameraType.RedLightCamera, ExposureTime = 1000, IsAvailable = true };
                    BopixelCameras.Add(bp);
                    SelectedBopixelCamera = bp;
                    break;
                case "HK":
                    var hk = new HKCameraConfig { Name = $"HK{HkCameras.Count + 1}Camera", CameraType = CameraType.HK1, ExposureTime = 1000, IsAvailable = true };
                    HkCameras.Add(hk);
                    SelectedHkCamera = hk;
                    break;
                case "Daheng":
                    var dhIdx = DahengCameras.Count + 1;
                    var dh = new DahengCameraConfig
                    {
                        Name = $"DahengCamera{dhIdx}",
                        DisplayName = $"大恒相机{dhIdx}",
                        CameraType = dhIdx == 1 ? CameraType.Daheng1 : CameraType.Daheng2,
                        IsAvailable = true,
                        ExposureTime = 1000,
                        IsXFlip = true,
                        IsYFlip = true
                    };
                    DahengCameras.Add(dh);
                    SelectedDahengCamera = dh;
                    break;
                case "ToupCam":
                    var tp = new ToupCameraConfig
                    {
                        Name = ToupCameras.Count == 0 ? "ToupCamera" : $"ToupCamera{ToupCameras.Count + 1}",
                        DisplayName = "图谱相机",
                        CameraType = CameraType.ToupCam,
                        IsAvailable = true,
                        ExposureTime = 1000,
                        IsXFlip = true,
                        IsYFlip = true
                    };
                    ToupCameras.Add(tp);
                    SelectedToupCamera = tp;
                    break;
            }
            Workspace.StatusMessage = $"已新增一条 {brand} 相机配置行，请绑定序列号或编辑参数后点击“保存全部配置”。";
        }

        [RelayCommand]
        private void BindDiscoveredCamera(string brand)
        {
            if (SelectedDiscoveredCamera == null)
            {
                MessageBox.Show("请先在上方“扫描到的在线相机”列表中选中一台相机。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            CameraConfigBase? target = brand switch
            {
                "Bopixel" => SelectedBopixelCamera,
                "HK" => SelectedHkCamera,
                "Daheng" => SelectedDahengCamera,
                "ToupCam" => SelectedToupCamera,
                _ => null
            };

            if (target == null)
            {
                MessageBox.Show($"请先在下方 {brand} 配置表格中选中要绑定的一行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            target.SerialNumber = SelectedDiscoveredCamera.SerialNumber;
            target.DeviceId = SelectedDiscoveredCamera.DeviceId;
            target.ModelName = SelectedDiscoveredCamera.ModelName;
            target.VendorName = SelectedDiscoveredCamera.VendorName;
            target.CardIndex = SelectedDiscoveredCamera.CardIndex;
            target.CameraIndex = SelectedDiscoveredCamera.CameraIndex;
            target.TransportLayerType = SelectedDiscoveredCamera.TransportLayerType;

            object? collection = brand switch
            {
                "Bopixel" => BopixelCameras,
                "HK" => HkCameras,
                "Daheng" => DahengCameras,
                "ToupCam" => ToupCameras,
                _ => null
            };
            if (collection != null)
                CollectionViewSource.GetDefaultView(collection)?.Refresh();

            Workspace.StatusMessage = $"已将在线相机 [{SelectedDiscoveredCamera.ModelName} / SN={SelectedDiscoveredCamera.SerialNumber}] 绑定到 {brand} 配置 [{target.Name}]，请点击“保存全部配置到数据库”。";
            MessageBox.Show("绑定成功！请记得点击顶部“保存全部配置到数据库”写入 MySQL。", "绑定成功", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        [RelayCommand]
        private async Task TestSelectedCameraAsync(string brand)
        {
            CameraConfigBase? target = brand switch
            {
                "Bopixel" => SelectedBopixelCamera,
                "HK" => SelectedHkCamera,
                "Daheng" => SelectedDahengCamera,
                "ToupCam" => SelectedToupCamera,
                _ => null
            };

            if (target == null)
            {
                MessageBox.Show($"请先在 {brand} 配置表格中选中一行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            await Workspace.RunBusyAsync($"正在测试连接相机 {brand} [{target.Name}]...", async () =>
            {
                var item = await _cameraService.TestCameraConnectionAsync(target);
                Workspace.AddOrUpdateDiagnostic(item);
                DeployWorkspaceState.ShowSingleDiagMessage(item);
            });
        }
    }
}

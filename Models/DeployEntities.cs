using CommunityToolkit.Mvvm.ComponentModel;

namespace JZNB.AOI.InitDB.Models
{
    /// <summary>
    /// 通用配置表（对应 MySQL CommonConfigInfo，零视觉依赖轻量版）
    /// </summary>
    public partial class CommonConfigInfo : ObservableObject
    {
        public const string DefaultRecipeRootPath = @"D:\AB1Config";
        public const string DefaultProdDataPath = @"D:\ProdData";
        public const string DefaultTestDataPath = @"D:\Test";
        public const string DefaultDeviceName = "Hawkeye-WAM12005IR";

        public int Id { get; set; }

        [ObservableProperty] private eMapFormat mapFormat = eMapFormat.SHJW_SINF;
        [ObservableProperty] private bool enableAutoUpdateLotNo = true;
        [ObservableProperty] private bool carrierIDEnable;
        [ObservableProperty] private bool eFEMEnable;
        [ObservableProperty] private bool redCameraEnable;
        [ObservableProperty] private bool whiteCameraEnable;
        [ObservableProperty] private bool dahengCameraEnable1;
        [ObservableProperty] private bool dahengCameraEnable2;
        [ObservableProperty] private bool toupCamCameraEnable;
        [ObservableProperty] private bool glueWidthCameraEnable;
        [ObservableProperty] private bool glueHeightCameraEnable;
        [ObservableProperty] private bool hK1CameraEnable;
        [ObservableProperty] private bool hK2CameraEnable;
        [ObservableProperty] private bool hK3CameraEnable;
        [ObservableProperty] private bool redLightEnable;
        [ObservableProperty] private bool redLightEnable1;
        [ObservableProperty] private bool whiteLightEnable;
        [ObservableProperty] private bool oPTLightEnable;
        [ObservableProperty] private bool dBSLightEnable;
        [ObservableProperty] private bool aCSEnable;
        [ObservableProperty] private bool redSwitcherEnable;
        [ObservableProperty] private bool whiteSwitcherEnable;
        [ObservableProperty] private bool mICSensorEnable;
        [ObservableProperty] private bool cHRSensorEnable;
        [ObservableProperty] private bool sTILSensorEnable;
        [ObservableProperty] private bool checkEFEMIOEnable;
        [ObservableProperty] private bool checkDeviceIOEnable;
        [ObservableProperty] private bool tTVEnable;
        [ObservableProperty] private bool enableMotionHome = true;
        [ObservableProperty] private bool enableRecChuckCheck = true;
        [ObservableProperty] private bool enableInterferometer = true;
        [ObservableProperty] private bool simulation;
        [ObservableProperty] private bool english = true;
        [ObservableProperty] private string customer = "Default";
        [ObservableProperty] private string deviceName = DefaultDeviceName;
        [ObservableProperty] private bool wLISensorEnable;
        [ObservableProperty] private bool rLISensorEnable;

        [ObservableProperty] private string? mICSensorAddress;
        [ObservableProperty] private string? cHRSensorAddress;
        [ObservableProperty] private string? wLISensorAddress;
        [ObservableProperty] private string? rLISensorAddress;

        [ObservableProperty] private double? mICSensorWorkHeight;
        [ObservableProperty] private double? cHRSensorWorkHeight;
        [ObservableProperty] private double? wLISensorWorkHeight;
        [ObservableProperty] private double? rLISensorWorkHeight;

        private string _recipeRootPath = DefaultRecipeRootPath;
        public string RecipeRootPath
        {
            get => string.IsNullOrWhiteSpace(_recipeRootPath) ? DefaultRecipeRootPath : _recipeRootPath;
            set => SetProperty(ref _recipeRootPath, value);
        }

        private string _prodDataPath = DefaultProdDataPath;
        public string ProdDataPath
        {
            get => string.IsNullOrWhiteSpace(_prodDataPath) ? DefaultProdDataPath : _prodDataPath;
            set => SetProperty(ref _prodDataPath, value);
        }

        private string _testDataPath = DefaultTestDataPath;
        public string TestDataPath
        {
            get => string.IsNullOrWhiteSpace(_testDataPath) ? DefaultTestDataPath : _testDataPath;
            set => SetProperty(ref _testDataPath, value);
        }

        public string GetThicknessSensorAddress(string sensorId) => sensorId switch
        {
            "MIC" => string.IsNullOrWhiteSpace(MICSensorAddress) ? "192.168.137.10" : MICSensorAddress,
            "CHR" => string.IsNullOrWhiteSpace(CHRSensorAddress) ? "192.168.170.2" : CHRSensorAddress,
            "WLI" => string.IsNullOrWhiteSpace(WLISensorAddress) ? "192.168.1.130:8001" : WLISensorAddress,
            "RLI" => string.IsNullOrWhiteSpace(RLISensorAddress) ? "192.168.1.130:8001" : RLISensorAddress,
            _ => string.Empty
        };
    }

    public partial class EFEMConfigInfo : ObservableObject
    {
        public int Id { get; set; }
        [ObservableProperty] private string iP = "192.168.0.120";
        [ObservableProperty] private int port = 13001;
        [ObservableProperty] private int initTimeout = 120000;
        [ObservableProperty] private int openCloseTimeout = 60000;
        [ObservableProperty] private int moveTimeout = 30000;
        [ObservableProperty] private int noMoveTimeout = 10000;
        [ObservableProperty] private string brand = "FCD";
    }

    public partial class EAPConfigInfo : ObservableObject
    {
        public int Id { get; set; }
        [ObservableProperty] private string localIP = "127.0.0.1";
        [ObservableProperty] private int localPort = 5000;
        [ObservableProperty] private int deviceID = 1;
    }

    public partial class LightInfo : ObservableObject
    {
        public int LightID { get; set; }
        [ObservableProperty] private bool enable = true;
        [ObservableProperty] private CameraType cameraType = CameraType.RedLightCamera;
        [ObservableProperty] private LightBrand lightBrand = LightBrand.RedLight;
        [ObservableProperty] private Protocol communicate = Protocol.TCP;
        [ObservableProperty] private string tcpIpAddress = "192.168.0.2";
        [ObservableProperty] private string? darkFieldTcpIpAddress;
        [ObservableProperty] private int tcpPort = 40001;
        [ObservableProperty] private int serialPort = 3;
        [ObservableProperty] private int channelNum = 1;
        [ObservableProperty] private byte slaveId = 1;
    }

    public partial class TurretConfig : ObservableObject
    {
        public int TurretId { get; set; }
        [ObservableProperty] private CameraType cameraType = CameraType.RedLightCamera;
        [ObservableProperty] private bool enable = true;
        [ObservableProperty] private string name = string.Empty;
        [ObservableProperty] private ETurretBrand turretBrand = ETurretBrand.MFOPT;
        [ObservableProperty] private int lensCount = 2;
        [ObservableProperty] private Protocol protocol = Protocol.SerialPort;
        [ObservableProperty] private string tcpIpAddress = "192.168.0.100";
        [ObservableProperty] private int tcpPort = 5000;
        [ObservableProperty] private int serialPort = 3;
        [ObservableProperty] private int serialPortBaudRate = 9600;
    }

    /// <summary>
    /// 统一轻量相机配置基类（支持属性变更通知，绑定后表格立即刷新）
    /// </summary>
    public partial class CameraConfigBase : ObservableObject
    {
        public int CameraId { get; set; }
        [ObservableProperty] private string name = string.Empty;
        [ObservableProperty] private CameraType cameraType;
        [ObservableProperty] private string deviceId = string.Empty;
        [ObservableProperty] private string vendorName = string.Empty;
        [ObservableProperty] private string modelName = string.Empty;
        [ObservableProperty] private string serialNumber = string.Empty;
        [ObservableProperty] private string displayName = string.Empty;
        [ObservableProperty] private string transportLayerType = string.Empty;
        [ObservableProperty] private uint cardIndex;
        [ObservableProperty] private uint cameraIndex;
        [ObservableProperty] private bool isAvailable = true;
        [ObservableProperty] private double exposureTime = 1000;
        [ObservableProperty] private double gain;
        [ObservableProperty] private bool isXFlip;
        [ObservableProperty] private bool isYFlip;
    }

    public class BopixelCameraConfig : CameraConfigBase { }
    public class HKCameraConfig : CameraConfigBase { }
    public class DahengCameraConfig : CameraConfigBase { }
    public class ToupCameraConfig : CameraConfigBase { }
}

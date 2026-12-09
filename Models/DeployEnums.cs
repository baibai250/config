using System.ComponentModel;

namespace JZNB.AOI.InitDB.Models
{
    /// <summary>Map 文件格式（数值与主程序 JZNB.AOI.Common.eMapFormat 保持严格一致）</summary>
    public enum eMapFormat
    {
        SHJW_SINF = 1,
        SXCD_SINF = 2,
        TongFuFo = 3
    }

    /// <summary>相机用途类型（数值与主程序 JZNB.AOI.Common.CameraType 保持严格一致）</summary>
    public enum CameraType
    {
        WhiteLightCamera = 0,
        RedLightCamera = 1,
        HK1 = 2,
        HK2 = 3,
        HK3 = 4,
        DBSController = 5,
        Daheng1 = 6,
        Daheng2 = 7,
        ToupCam = 8,
        DahengGlueWidth = 9,
        DahengGlueHeight = 10
    }

    /// <summary>光源控制器品牌（数值与主程序 LightBrand 保持严格一致）</summary>
    public enum LightBrand
    {
        WhiteLight = 0,
        RedLight = 1,
        DBSLight = 2,
        OPTLight = 3,
        LTSLight = 4
    }

    /// <summary>通信方式（数值与主程序 Protocol 保持严格一致）</summary>
    public enum Protocol
    {
        TCP = 0,
        SerialPort = 1
    }

    /// <summary>转塔品牌（数值与主程序 ETurretBrand 保持严格一致）</summary>
    public enum ETurretBrand
    {
        MFOPT = 0,
        Other = 1,
        PHSD = 2
    }
}

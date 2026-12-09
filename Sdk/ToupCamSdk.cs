using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace JZNB.AOI.InitDB.Sdk;

internal sealed class Toupcam : IDisposable
{
    private const string NativeLibrary = "toupcam.dll";
    private const int MaxDevices = 128;
    private readonly SafeCameraHandle handle;
    private NativeEventCallback? nativeEventCallback;
    private DelegateEventCallback? managedEventCallback;
    public delegate void DelegateHotplug();
    private Toupcam(SafeCameraHandle handle) => this.handle = handle;
    private static int sid_ = 0;

    private static Dictionary<int, Object> map_ = new Dictionary<int, Object>();
    public enum eEVENT : uint
    {
        EVENT_EXPOSURE = 0x0001,
        EVENT_IMAGE = 0x0004,
        EVENT_TRIGGERFAIL = 0x0007,
        EVENT_FRONT_OVERFLOW = 0x0010,
        EVENT_BACK_OVERFLOW = 0x0011,
        EVENT_ERROR = 0x0080,
        EVENT_DISCONNECTED = 0x0081,
        EVENT_NOFRAMETIMEOUT = 0x0082,
        EVENT_NOPACKETTIMEOUT = 0x0085
    }

    public enum eOPTION : uint
    {
        OPTION_RAW = 0x04,
        OPTION_TRIGGER = 0x0b,
        OPTION_RGB = 0x0c,
        OPTION_FRAMERATE = 0x11,
        OPTION_MAX_PRECISE_FRAMERATE = 0x2c,
        OPTION_PRECISE_FRAMERATE = 0x2d,
        OPTION_FFC = 0x1b, // SDK 软件 FFC：写 0=关闭、1=开启；回读低字节 0=关闭、1=开启、2=已初始化。
        OPTION_FFC_HW = 0x0000100e // 供应商 demowinformcs_cti20260914 的硬件 FFC 开关。
    }

    /// <summary>图谱相机 IO 控制类型。</summary>
    public enum eIOCONTROLTYPE : uint
    {
        IOCONTROLTYPE_GET_GPIODIR = 0x03,
        IOCONTROLTYPE_SET_GPIODIR = 0x04,
        IOCONTROLTYPE_GET_INPUTACTIVATION = 0x09,
        IOCONTROLTYPE_SET_INPUTACTIVATION = 0x0a,
        IOCONTROLTYPE_GET_DEBOUNCERTIME = 0x0b,
        IOCONTROLTYPE_SET_DEBOUNCERTIME = 0x0c,
        IOCONTROLTYPE_GET_TRIGGERSOURCE = 0x0d,
        IOCONTROLTYPE_SET_TRIGGERSOURCE = 0x0e,
        IOCONTROLTYPE_GET_TRIGGERDELAY = 0x0f,
        IOCONTROLTYPE_GET_EXTERNAL_TRIGGER_NUMBER = 0x43,
        IOCONTROLTYPE_GET_DEBOUNCER_TRIGGER_NUMBER = 0x45,
        IOCONTROLTYPE_GET_EFFECTIVE_TRIGGER_NUMBER = 0x47
    }

    public struct ModelV2
    {
        public string name;
        public ulong flag;
    }

    public struct DeviceV2
    {
        public string displayname;
        public string id;
        public ModelV2 model;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct FrameInfoV3
    {
        public uint width;
        public uint height;
        public uint flag;
        public uint seq;
        public ulong timestamp;
        public uint shutterseq;
        public uint expotime;
        public ushort expogain;
        public ushort blacklevel;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Gps
    {
        public ulong utcstart;
        public ulong utcend;
        public int longitude;
        public int latitude;
        public int altitude;
        public ushort satellite;
        public ushort reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct FrameInfoV4
    {
        public FrameInfoV3 v3;
        public uint reserved;
        public uint uLum;
        public ulong uFV;
        public ulong timecount;
        public uint framecount;
        public uint tricount;
        public Gps gps;
    }

    public delegate void DelegateEventCallback(eEVENT cameraEvent);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void NativeEventCallback(eEVENT cameraEvent, IntPtr context);

    public static string Version => Marshal.PtrToStringUni(Toupcam_Version()) ?? string.Empty;

    public static int GigeEnable(DelegateHotplug funHotplug)
    {
        return GigeEnable(funHotplug, null);
    }

    /* opt: semicolon separated options:
*        "wifi": Enable WiFi adapter support
*/
    public static int GigeEnable(DelegateHotplug funHotplug, string? opt)
    {
        HOTPLUG_CALLBACK pHotplug = delegate (IntPtr ctxHotplug)
        {
            if (map_.TryGetValue(ctxHotplug.ToInt32(), out var obj) && obj is DelegateHotplug p)
                p();
        };
        IntPtr id = new IntPtr(Interlocked.Increment(ref sid_));
        map_.Add(id.ToInt32(), funHotplug);
        if (string.IsNullOrEmpty(opt))
            return Toupcam_GigeEnable(pHotplug, id);
        else
            return Toupcam_GigeEnableV2(pHotplug, id, opt);
    }
    public static int CtiEnable(DelegateHotplug funHotplug, string[]? ctiPath)
    {
        StringHandle[]? HandleArray = null;
        IntPtr[]? PtrArray = null;
        if (ctiPath != null && ctiPath.Length > 0)
        {
            HandleArray = new StringHandle[ctiPath.Length];
            for (int i = 0; i < ctiPath.Length; ++i)
                HandleArray[i] = new StringHandle(ctiPath[i]);
            PtrArray = new IntPtr[ctiPath.Length + 1];
            for (int i = 0; i < ctiPath.Length; ++i)
                PtrArray[i] = HandleArray[i].Get();
        }
        HOTPLUG_CALLBACK pHotplug = delegate (IntPtr ctxHotplug)
        {
            if (map_.TryGetValue(ctxHotplug.ToInt32(), out var obj) && obj is DelegateHotplug p)
                p();
        };
        IntPtr id = new IntPtr(Interlocked.Increment(ref sid_));
        map_.Add(id.ToInt32(), funHotplug);
        if (PtrArray == null)
            return Toupcam_CtiEnable(pHotplug, id, IntPtr.Zero);
        else
        {
            GCHandle gch = GCHandle.Alloc(PtrArray, GCHandleType.Pinned);
            try
            {
                return Toupcam_CtiEnable(pHotplug, id, gch.AddrOfPinnedObject());
            }
            finally
            {
                gch.Free();
            }
        }
    }

    public static DeviceV2[] EnumV2()
    {
        IntPtr buffer = Marshal.AllocHGlobal(512 * MaxDevices);
        try
        {
            uint count = Toupcam_EnumV2(buffer);
            var devices = new DeviceV2[count];
            IntPtr cursor = buffer;
            for (int index = 0; index < count; index++)
            {
                devices[index].displayname = Marshal.PtrToStringUni(cursor) ?? string.Empty;
                cursor = IntPtr.Add(cursor, 128);
                devices[index].id = Marshal.PtrToStringUni(cursor) ?? string.Empty;
                cursor = IntPtr.Add(cursor, 128);
                IntPtr modelPointer = Marshal.ReadIntPtr(cursor);
                cursor = IntPtr.Add(cursor, IntPtr.Size);
                if (modelPointer != IntPtr.Zero)
                {
                    IntPtr modelNamePointer = Marshal.ReadIntPtr(modelPointer);
                    devices[index].model.name = Marshal.PtrToStringUni(modelNamePointer) ?? string.Empty;
                    devices[index].model.flag = unchecked((ulong)Marshal.ReadInt64(modelPointer, IntPtr.Size));
                }
            }
            return devices;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public static Toupcam? Open(string cameraId)
    {
        SafeCameraHandle nativeHandle = Toupcam_Open(cameraId);
        return nativeHandle.IsInvalid ? null : new Toupcam(nativeHandle);
    }

    public static Toupcam? OpenByIndex(uint index)
    {
        SafeCameraHandle nativeHandle = Toupcam_OpenByIndex(index);
        return nativeHandle.IsInvalid ? null : new Toupcam(nativeHandle);
    }

    public bool MonoMode => Toupcam_get_MonoMode(handle) == 0;

    /// <summary>相机内部永久序列号，不同于枚举得到的临时 DeviceId。</summary>
    public string SerialNumber
    {
        get
        {
            IntPtr buffer = Marshal.AllocHGlobal(32);
            try { return Succeeded(Toupcam_get_SerialNumber(handle, buffer)) ? Marshal.PtrToStringAnsi(buffer) ?? string.Empty : string.Empty; }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }


    public int GetSerialNumber()
    {
        IntPtr buffer = Marshal.AllocHGlobal(32);
        return Toupcam_get_SerialNumber(handle, buffer);
    }

    public bool put_HFlip(bool bHFlip)  /* horizontal flip */
    {
        if (handle == null || handle.IsInvalid || handle.IsClosed)
            return false;
        return CheckHResult(Toupcam_put_HFlip(handle, bHFlip ? 1 : 0));
    }
    public bool put_VFlip(bool bVFlip)
    {
        if (handle == null || handle.IsInvalid || handle.IsClosed)
            return false;
        return CheckHResult(Toupcam_put_VFlip(handle, bVFlip ? 1 : 0));
    }
    private int hResult_;
    public int LastHResult => hResult_;
    private bool CheckHResult(int r)
    {
        hResult_ = r;
        return (hResult_ >= 0);
    }
    public bool StartPullModeWithCallback(DelegateEventCallback callback)
    {
        managedEventCallback = callback;
        nativeEventCallback = (cameraEvent, _) => managedEventCallback?.Invoke(cameraEvent);
        return Succeeded(Toupcam_StartPullModeWithCallback(handle, nativeEventCallback, IntPtr.Zero));
    }

    public bool PullImage(byte[] data, int stillImage, int bits, int rowPitch, out FrameInfoV4 frameInfo) =>
        PullImage(data, stillImage, bits, rowPitch, out frameInfo, out _);

    // 保留本次调用的 HRESULT，避免将 E_PENDING（暂无图像）与真正的拉图错误混为一谈。
    public bool PullImage(byte[] data, int stillImage, int bits, int rowPitch, out FrameInfoV4 frameInfo, out int hresult)
    {
        hresult = Toupcam_PullImageV4(handle, data, stillImage, bits, rowPitch, out frameInfo);
        return Succeeded(hresult);
    }

    public bool Stop() => Succeeded(Toupcam_Stop(handle));
    public bool put_RealTime(int value) => Succeeded(Toupcam_put_RealTime(handle, value));
    public bool get_RealTime(out int value) => Succeeded(Toupcam_get_RealTime(handle, out value));
    public bool Trigger(ushort number) => Succeeded(Toupcam_Trigger(handle, number));
    public uint MaxSpeed => Toupcam_get_MaxSpeed(handle);
    public bool put_Speed(ushort speed) => Succeeded(Toupcam_put_Speed(handle, speed));
    public bool get_Size(out int width, out int height) => Succeeded(Toupcam_get_Size(handle, out width, out height));
    // 与供应商 FFC Demo 一致，取得经过 ROI、旋转和 Binning 后的最终图像尺寸。
    public bool get_FinalSize(out int width, out int height)
    {
        int result = Toupcam_get_FinalSize(handle, out width, out height);
        return CheckHResult(result);
    }
    public bool put_Option(eOPTION option, int value) => CheckHResult(Toupcam_put_Option(handle, option, value));
    public bool get_Option(eOPTION option, out int value) => CheckHResult(Toupcam_get_Option(handle, option, out value));
    public bool put_AutoExpoEnable(int mode) => Succeeded(Toupcam_put_AutoExpoEnable(handle, mode));
    public bool get_ExpoTime(out uint exposureTime) => Succeeded(Toupcam_get_ExpoTime(handle, out exposureTime));
    public bool put_ExpoTime(uint exposureTime) => Succeeded(Toupcam_put_ExpoTime(handle, exposureTime));
    public bool get_ExpoAGain(out ushort gain) => Succeeded(Toupcam_get_ExpoAGain(handle, out gain));
    public bool put_ExpoAGain(ushort gain) => Succeeded(Toupcam_put_ExpoAGain(handle, gain));
    public bool get_Gamma(out int gamma) => Succeeded(Toupcam_get_Gamma(handle, out gamma));
    public bool put_Gamma(int gamma) => Succeeded(Toupcam_put_Gamma(handle, gamma));
    public bool get_Roi(out uint offsetX, out uint offsetY, out uint width, out uint height) =>
        Succeeded(Toupcam_get_Roi(handle, out offsetX, out offsetY, out width, out height));
    public bool put_Roi(uint offsetX, uint offsetY, uint width, uint height) =>
        Succeeded(Toupcam_put_Roi(handle, offsetX, offsetY, width, height));
    public bool IoControl(uint ioLine, eIOCONTROLTYPE controlType, int value) =>
        IoControl(ioLine, controlType, value, out _);
    public bool IoControl(uint ioLine, eIOCONTROLTYPE controlType, int value, out int result) =>
        IoControl(ioLine, controlType, value, out result, out _);
    // 保留原始 HRESULT，区分不支持的节点与通信、参数或采集状态错误。
    public bool IoControl(uint ioLine, eIOCONTROLTYPE controlType, int value, out int result, out int hresult)
    {
        hresult = Toupcam_IoControl(handle, ioLine, controlType, value, out result);
        return Succeeded(hresult);
    }
    public bool Load(string filePath) => Succeeded(Toupcam_Load(handle, filePath));
    // 软件 FFC 已在此封装，与 Demo 的 FfcImport 相同；导入系数后还需用 OPTION_FFC=1 启用。
    // 可在此断点检查原生返回码（LastHResult）；它与 OPTION_FFC_HW / rwc_Flash 硬件写入是不同路径。
    public bool FfcImport(string filePath) => CheckHResult(Toupcam_FfcImport(handle, filePath));

    // 与供应商 Demo 的 Flash action 一致，返回查询值或原始 HRESULT，不能转换为 bool。
    public const uint FLASH_SIZE = 0, FLASH_EBLOCK = 1, FLASH_RWBLOCK = 2, FLASH_STATUS = 3, FLASH_WRITE = 5, FLASH_ERASE = 6;
    public int rwc_Flash(uint action, uint address, uint length, IntPtr data)
    {
        return Toupcam_rwc_Flash(handle, action, address, length, data);
    }

    public void Close()
    {
        managedEventCallback = null;
        nativeEventCallback = null;
        handle.Dispose();
    }

    public void Dispose() => Close();
    private static bool Succeeded(int result) => result >= 0;

    private sealed class SafeCameraHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        private SafeCameraHandle() : base(true) { }
        protected override bool ReleaseHandle() { Toupcam_Close(handle); return true; }
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void HOTPLUG_CALLBACK(IntPtr ctxHotplug);

    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern IntPtr Toupcam_Version();
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern uint Toupcam_EnumV2(IntPtr deviceBuffer);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi, CharSet = CharSet.Unicode)]
    private static extern SafeCameraHandle Toupcam_Open(string cameraId);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern SafeCameraHandle Toupcam_OpenByIndex(uint index);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern void Toupcam_Close(IntPtr cameraHandle);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_StartPullModeWithCallback(SafeCameraHandle cameraHandle, NativeEventCallback callback, IntPtr context);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_PullImageV4(SafeCameraHandle cameraHandle, byte[] data, int stillImage, int bits, int rowPitch, out FrameInfoV4 frameInfo);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_Stop(SafeCameraHandle cameraHandle);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_put_RealTime(SafeCameraHandle cameraHandle, int value);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_get_RealTime(SafeCameraHandle cameraHandle, out int value);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_Trigger(SafeCameraHandle cameraHandle, ushort number);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_get_Size(SafeCameraHandle cameraHandle, out int width, out int height);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_get_FinalSize(SafeCameraHandle cameraHandle, out int width, out int height);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern uint Toupcam_get_MaxSpeed(SafeCameraHandle cameraHandle);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_put_Speed(SafeCameraHandle cameraHandle, ushort speed);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_put_Option(SafeCameraHandle cameraHandle, eOPTION option, int value);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_get_Option(SafeCameraHandle cameraHandle, eOPTION option, out int value);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_put_AutoExpoEnable(SafeCameraHandle cameraHandle, int mode);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_get_ExpoTime(SafeCameraHandle cameraHandle, out uint exposureTime);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_put_ExpoTime(SafeCameraHandle cameraHandle, uint exposureTime);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_get_ExpoAGain(SafeCameraHandle cameraHandle, out ushort gain);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_put_ExpoAGain(SafeCameraHandle cameraHandle, ushort gain);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_get_Gamma(SafeCameraHandle cameraHandle, out int gamma);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_put_Gamma(SafeCameraHandle cameraHandle, int gamma);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_get_Roi(SafeCameraHandle cameraHandle, out uint offsetX, out uint offsetY, out uint width, out uint height);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_put_Roi(SafeCameraHandle cameraHandle, uint offsetX, uint offsetY, uint width, uint height);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_IoControl(SafeCameraHandle cameraHandle, uint ioLine, eIOCONTROLTYPE controlType, int outputValue, out int inputValue);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi, CharSet = CharSet.Unicode)]
    private static extern int Toupcam_Load(SafeCameraHandle cameraHandle, string filePath);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi, CharSet = CharSet.Unicode)]
    private static extern int Toupcam_FfcImport(SafeCameraHandle cameraHandle, string filePath);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_rwc_Flash(SafeCameraHandle cameraHandle, uint action, uint address, uint length, IntPtr data);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_get_MonoMode(SafeCameraHandle cameraHandle);
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]

    private static extern int Toupcam_GigeEnable(HOTPLUG_CALLBACK funHotplug, IntPtr ctxHotplug);

    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_GigeEnableV2(HOTPLUG_CALLBACK funHotplug, IntPtr ctxHotplug, [MarshalAs(UnmanagedType.LPStr)] string opt);

    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_CtiEnable(HOTPLUG_CALLBACK funHotplug, IntPtr ctxHotplug, IntPtr ctiPath);

    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_get_SerialNumber(SafeCameraHandle cameraHandle, IntPtr serialNumber);

    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_put_HFlip(SafeCameraHandle h, int bHFlip);  /* horizontal flip */
    [DllImport(NativeLibrary, ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
    private static extern int Toupcam_put_VFlip(SafeCameraHandle h, int bVFlip); /* vertical flip */


}

public sealed class StringHandle : IDisposable
{
    public IntPtr ptr_;

    public StringHandle(string s)
    {
        if (s != null)
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                ptr_ = Marshal.StringToHGlobalUni(s);
            else
            {
                byte[] bytes = Encoding.UTF8.GetBytes(s + "\0");
                ptr_ = Marshal.AllocHGlobal(bytes.Length);
                Marshal.Copy(bytes, 0, ptr_, bytes.Length);
            }
        }
    }

    public IntPtr Get() { return ptr_; }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    private void Dispose(bool disposing)
    {
        if (ptr_ != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(ptr_);
            ptr_ = IntPtr.Zero;
        }
    }

    ~StringHandle()
    {
        Dispose(false);
    }
}

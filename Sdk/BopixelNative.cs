using System;
using System.Runtime.InteropServices;

namespace JZNB.AOI.InitDB.Sdk
{
    /// <summary>
    /// 博视像元采集卡 (CEasyCapS.dll) 极简 P/Invoke，仅用于设备枚举与连接测试（零视觉库依赖）
    /// </summary>
    internal static class BopixelNative
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct gentl_if_info
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string if_id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string if_display_name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string if_tltype;
            public uint IfIndex;
            public long MaxIfNum;
            public uint BoardIndex;
            public byte IsAvailable;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public byte[] reserve;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct gentl_dev_info
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 16)]
            public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceVendorName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceModelName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 16)]
            public string TlType;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceDisplayName;
            public uint AccessStatus;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 16)]
            public string DeviceUserID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 16)]
            public string DeviceSerialNumber;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceVersion;
            public ulong TsFrequency;
            public uint DevIndex;
            public long MaxDevNum;
            public byte IsAvailable;
            public uint CxpLinkConfiguration;
            public uint CLLinkConfiguration;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public byte[] reserve;
        }

        [DllImport("CEasyCapS.dll", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool scap_init();

        [DllImport("CEasyCapS.dll", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool scap_preread_card_info(uint card_index, ref gentl_if_info p_pre_if_info);

        [DllImport("CEasyCapS.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern nint scap_create_card(uint card_index);

        [DllImport("CEasyCapS.dll", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool scap_preread_device_info(nint h_card, uint dev_index, ref gentl_dev_info p_pre_dev_info);

        [DllImport("CEasyCapS.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern nint scap_create_by_camera(nint h_card, uint camera_index);

        [DllImport("CEasyCapS.dll", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool scap_close_by_camera(nint h_cap);

        [DllImport("CEasyCapS.dll", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool scap_close_card(nint h_cap);
    }
}

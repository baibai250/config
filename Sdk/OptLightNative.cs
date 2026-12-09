using System;
using System.Runtime.InteropServices;

namespace JZNB.AOI.InitDB.Sdk
{
    /// <summary>
    /// OPT 光源控制器 (OPTController.dll) 极简 P/Invoke，仅用于连通性测试
    /// </summary>
    internal static class OptLightNative
    {
        public const int OPT_SUCCEED = 0;

        [DllImport("OPTController.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        private static extern int OPTController_CreateEthernetConnectionBySN(string sn, out IntPtr controllerHandle);

        [DllImport("OPTController.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int OPTController_DestroyEthernetConnection(IntPtr controllerHandle);

        public static (bool Success, int ErrorCode) TestConnectionBySn(string? sn)
        {
            if (string.IsNullOrWhiteSpace(sn))
                return (false, -1);

            int ret = OPTController_CreateEthernetConnectionBySN(sn.Trim(), out IntPtr handle);
            if (ret == OPT_SUCCEED && handle != IntPtr.Zero)
            {
                try { OPTController_DestroyEthernetConnection(handle); } catch { }
                return (true, ret);
            }
            return (false, ret);
        }
    }
}

using GxIAPINET;
using JZNB.AOI.InitDB.Models;
using JZNB.AOI.InitDB.Sdk;
using MvCamCtrl.NET;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace JZNB.AOI.InitDB.Services
{
    public class CameraScanSummary
    {
        public List<DiscoveredCameraItem> Cameras { get; set; } = new();
        public List<DiagnosticItem> BrandDiagnostics { get; set; } = new();
    }

    /// <summary>
    /// 零视觉依赖轻量版四大品牌相机扫描与连接测试服务（Bopixel / 海康 / 大恒 / 图谱）
    /// </summary>
    public class CameraDiscoveryService
    {
        private static bool _bopixelInitialized;

        public Task<CameraScanSummary> ScanAllCamerasAsync()
        {
            return Task.Run(() =>
            {
                var summary = new CameraScanSummary();
                CrashLogService.WriteDiagTrace("[相机扫描] -> ScanBopixel");
                ScanBopixel(summary);
                CrashLogService.WriteDiagTrace("[相机扫描] -> ScanHikvision");
                ScanHikvision(summary);
                CrashLogService.WriteDiagTrace("[相机扫描] -> ScanDaheng");
                ScanDaheng(summary);
                CrashLogService.WriteDiagTrace("[相机扫描] -> ScanToupCam");
                ScanToupCam(summary);
                CrashLogService.WriteDiagTrace("[相机扫描] -> 全部品牌扫描完毕");
                return summary;
            });
        }

        private static void ScanBopixel(CameraScanSummary summary)
        {
            var sw = Stopwatch.StartNew();
            var diag = new DiagnosticItem { Category = "相机扫描", Name = "Bopixel 相机枚举", Target = "Bopixel (CEasyCapS)" };
            try
            {
                if (!_bopixelInitialized)
                    _bopixelInitialized = BopixelNative.scap_init();

                int found = 0;
                if (_bopixelInitialized)
                {
                    for (uint cardIdx = 0; cardIdx < 4; cardIdx++)
                    {
                        var ifInfo = new BopixelNative.gentl_if_info();
                        if (!BopixelNative.scap_preread_card_info(cardIdx, ref ifInfo) || ifInfo.IsAvailable == 0)
                            continue;

                        nint hCard = BopixelNative.scap_create_card(cardIdx);
                        if (hCard == nint.Zero) continue;
                        try
                        {
                            for (uint camIdx = 0; camIdx < 4; camIdx++)
                            {
                                var devInfo = new BopixelNative.gentl_dev_info();
                                if (!BopixelNative.scap_preread_device_info(hCard, camIdx, ref devInfo) || devInfo.IsAvailable == 0)
                                    continue;

                                summary.Cameras.Add(new DiscoveredCameraItem
                                {
                                    Brand = "Bopixel",
                                    ModelName = devInfo.DeviceModelName ?? string.Empty,
                                    SerialNumber = devInfo.DeviceSerialNumber ?? string.Empty,
                                    DeviceId = devInfo.DeviceID ?? string.Empty,
                                    VendorName = devInfo.DeviceVendorName ?? "Bopixel",
                                    CardIndex = cardIdx,
                                    CameraIndex = camIdx,
                                    TransportLayerType = devInfo.TlType ?? "CXP",
                                    IsAvailable = true
                                });
                                found++;
                            }
                        }
                        finally
                        {
                            try { BopixelNative.scap_close_card(hCard); } catch { }
                        }
                    }
                }

                sw.Stop();
                diag.ElapsedMs = sw.ElapsedMilliseconds;
                FillBrandResult(diag, "Bopixel", found);
            }
            catch (DllNotFoundException ex)
            {
                sw.Stop();
                FillMissingDll(diag, sw.ElapsedMilliseconds, "Bopixel", ex.Message);
            }
            catch (Exception ex)
            {
                sw.Stop();
                FillException(diag, sw.ElapsedMilliseconds, "Bopixel", ex.Message);
            }
            summary.BrandDiagnostics.Add(diag);
        }

        private static void ScanHikvision(CameraScanSummary summary)
        {
            var sw = Stopwatch.StartNew();
            var diag = new DiagnosticItem { Category = "相机扫描", Name = "HK 相机枚举", Target = "Hikvision (MVS)" };
            try
            {
                var deviceList = new MyCamera.MV_CC_DEVICE_INFO_LIST();
                int ret = MyCamera.MV_CC_EnumDevices_NET(MyCamera.MV_GIGE_DEVICE | MyCamera.MV_USB_DEVICE, ref deviceList);
                int found = 0;

                if (ret == MyCamera.MV_OK && deviceList.nDeviceNum > 0)
                {
                    for (int i = 0; i < deviceList.nDeviceNum; i++)
                    {
                        var dev = Marshal.PtrToStructure<MyCamera.MV_CC_DEVICE_INFO>(deviceList.pDeviceInfo[i]);
                        var (sn, model, vendor, tl) = ExtractHkInfo(dev);
                        if (string.IsNullOrEmpty(sn)) continue;

                        summary.Cameras.Add(new DiscoveredCameraItem
                        {
                            Brand = "HK",
                            ModelName = model,
                            SerialNumber = sn,
                            DeviceId = sn,
                            VendorName = vendor,
                            CameraIndex = (uint)i,
                            TransportLayerType = tl,
                            IsAvailable = true
                        });
                        found++;
                    }
                }

                sw.Stop();
                diag.ElapsedMs = sw.ElapsedMilliseconds;
                FillBrandResult(diag, "HK", found);
            }
            catch (DllNotFoundException ex)
            {
                sw.Stop();
                FillMissingDll(diag, sw.ElapsedMilliseconds, "海康", ex.Message);
            }
            catch (Exception ex)
            {
                sw.Stop();
                FillException(diag, sw.ElapsedMilliseconds, "海康", ex.Message);
            }
            summary.BrandDiagnostics.Add(diag);
        }

        private static void ScanDaheng(CameraScanSummary summary)
        {
            var sw = Stopwatch.StartNew();
            var diag = new DiagnosticItem { Category = "相机扫描", Name = "Daheng 相机枚举", Target = "Daheng (GalaxySDK)" };
            IGXFactory? factory = null;
            bool inited = false;
            try
            {
                factory = IGXFactory.GetInstance();
                factory.Init();
                inited = true;

                var list = new List<IGXDeviceInfo>();
                factory.UpdateAllDeviceList(500, list);

                for (int i = 0; i < list.Count; i++)
                {
                    var info = list[i];
                    var sn = info.GetSN() ?? string.Empty;
                    summary.Cameras.Add(new DiscoveredCameraItem
                    {
                        Brand = "Daheng",
                        ModelName = info.GetModelName() ?? string.Empty,
                        SerialNumber = sn,
                        DeviceId = sn,
                        VendorName = info.GetVendorName() ?? "Daheng",
                        CameraIndex = (uint)i,
                        TransportLayerType = info.GetDeviceClass().ToString(),
                        IsAvailable = true
                    });
                }

                sw.Stop();
                diag.ElapsedMs = sw.ElapsedMilliseconds;
                FillBrandResult(diag, "Daheng", list.Count);
            }
            catch (DllNotFoundException ex)
            {
                sw.Stop();
                FillMissingDll(diag, sw.ElapsedMilliseconds, "大恒", ex.Message);
            }
            catch (Exception ex)
            {
                sw.Stop();
                FillException(diag, sw.ElapsedMilliseconds, "大恒", ex.Message);
            }
            finally
            {
                if (inited)
                {
                    try { factory?.Uninit(); } catch { }
                }
            }
            summary.BrandDiagnostics.Add(diag);
        }

        private static void ScanToupCam(CameraScanSummary summary)
        {
            var sw = Stopwatch.StartNew();
            var diag = new DiagnosticItem { Category = "相机扫描", Name = "ToupCam 相机枚举", Target = "ToupCam" };
            try
            {
                var devices = Toupcam.EnumV2();
                int found = devices?.Length ?? 0;
                if (devices != null)
                {
                    for (int i = 0; i < devices.Length; i++)
                    {
                        var d = devices[i];
                        summary.Cameras.Add(new DiscoveredCameraItem
                        {
                            Brand = "ToupCam",
                            ModelName = d.model.name ?? string.Empty,
                            SerialNumber = d.displayname ?? string.Empty,
                            DeviceId = d.id ?? string.Empty,
                            VendorName = "ToupTek",
                            CameraIndex = (uint)i,
                            TransportLayerType = "ToupCamSDK",
                            IsAvailable = true
                        });
                    }
                }

                sw.Stop();
                diag.ElapsedMs = sw.ElapsedMilliseconds;
                FillBrandResult(diag, "ToupCam", found);
            }
            catch (DllNotFoundException ex)
            {
                sw.Stop();
                FillMissingDll(diag, sw.ElapsedMilliseconds, "图谱", ex.Message);
            }
            catch (Exception ex)
            {
                sw.Stop();
                FillException(diag, sw.ElapsedMilliseconds, "图谱", ex.Message);
            }
            summary.BrandDiagnostics.Add(diag);
        }

        public Task<DiagnosticItem> TestCameraConnectionAsync(CameraConfigBase config)
        {
            return Task.Run(() =>
            {
                return config switch
                {
                    BopixelCameraConfig bp => TestBopixelConnect(bp),
                    HKCameraConfig hk => TestHkConnect(hk),
                    DahengCameraConfig dh => TestDahengConnect(dh),
                    ToupCameraConfig tp => TestToupConnect(tp),
                    _ => new DiagnosticItem { Category = "相机连接", Name = config.Name, Status = DiagnosticStatus.Fail, Detail = "未知相机类型" }
                };
            });
        }

        private static DiagnosticItem TestBopixelConnect(BopixelCameraConfig cfg)
        {
            var sw = Stopwatch.StartNew();
            var item = new DiagnosticItem
            {
                Category = "相机连接",
                Name = $"Bopixel [{cfg.Name}]",
                Target = $"Card={cfg.CardIndex}, Cam={cfg.CameraIndex}"
            };

            nint hCard = nint.Zero;
            nint hCam = nint.Zero;
            try
            {
                if (!_bopixelInitialized)
                    _bopixelInitialized = BopixelNative.scap_init();

                hCard = BopixelNative.scap_create_card(cfg.CardIndex);
                if (hCard == nint.Zero)
                    throw new InvalidOperationException($"无法打开采集卡索引 {cfg.CardIndex}");

                hCam = BopixelNative.scap_create_by_camera(hCard, cfg.CameraIndex);
                sw.Stop();
                item.ElapsedMs = sw.ElapsedMilliseconds;

                if (hCam != nint.Zero)
                {
                    item.Status = DiagnosticStatus.Pass;
                    item.Detail = "Bopixel 采集卡与相机句柄打开成功，已安全释放";
                    item.Suggestion = "采集卡与相机物理连接正常";
                }
                else
                {
                    item.Status = DiagnosticStatus.Fail;
                    item.Detail = $"采集卡 {cfg.CardIndex} 已打开，但相机索引 {cfg.CameraIndex} 创建失败";
                    item.Suggestion = "请确认相机已上电、CXP 线缆牢固，且相机索引与固件模式配置正确。";
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                item.ElapsedMs = sw.ElapsedMilliseconds;
                item.Status = DiagnosticStatus.Fail;
                item.Detail = ex.Message;
                item.Suggestion = "请确认已安装 Bopixel 驱动/CEasyCapS.dll，且未被其他软件占用。";
            }
            finally
            {
                if (hCam != nint.Zero) try { BopixelNative.scap_close_by_camera(hCam); } catch { }
                if (hCard != nint.Zero) try { BopixelNative.scap_close_card(hCard); } catch { }
            }
            return item;
        }

        private static DiagnosticItem TestHkConnect(HKCameraConfig cfg)
        {
            var sw = Stopwatch.StartNew();
            var item = new DiagnosticItem
            {
                Category = "相机连接",
                Name = $"HK [{cfg.Name}]",
                Target = !string.IsNullOrWhiteSpace(cfg.SerialNumber) ? $"SN={cfg.SerialNumber}" : $"Idx={cfg.CameraIndex}"
            };

            MyCamera? cam = null;
            bool opened = false;
            bool created = false;
            try
            {
                var list = new MyCamera.MV_CC_DEVICE_INFO_LIST();
                int ret = MyCamera.MV_CC_EnumDevices_NET(MyCamera.MV_GIGE_DEVICE | MyCamera.MV_USB_DEVICE, ref list);
                if (ret != MyCamera.MV_OK || list.nDeviceNum == 0)
                    throw new InvalidOperationException("未枚举到任何在线海康相机");

                MyCamera.MV_CC_DEVICE_INFO? matched = null;
                for (int i = 0; i < list.nDeviceNum; i++)
                {
                    var dev = Marshal.PtrToStructure<MyCamera.MV_CC_DEVICE_INFO>(list.pDeviceInfo[i]);
                    var (sn, _, _, _) = ExtractHkInfo(dev);
                    if (!string.IsNullOrWhiteSpace(cfg.SerialNumber) && string.Equals(sn, cfg.SerialNumber, StringComparison.OrdinalIgnoreCase))
                    {
                        matched = dev;
                        break;
                    }
                    if (string.IsNullOrWhiteSpace(cfg.SerialNumber) && i == (int)cfg.CameraIndex)
                    {
                        matched = dev;
                        break;
                    }
                }

                if (matched == null)
                    throw new InvalidOperationException($"未找到匹配序列号 '{cfg.SerialNumber}' 的在线海康相机");

                var devInfo = matched.Value;
                cam = new MyCamera();
                ret = cam.MV_CC_CreateDevice_NET(ref devInfo);
                if (ret != MyCamera.MV_OK) throw new InvalidOperationException($"CreateDevice 失败 (0x{ret:X8})");
                created = true;

                ret = cam.MV_CC_OpenDevice_NET();
                sw.Stop();
                item.ElapsedMs = sw.ElapsedMilliseconds;
                if (ret == MyCamera.MV_OK)
                {
                    opened = true;
                    item.Status = DiagnosticStatus.Pass;
                    item.Detail = "海康相机 SDK 打开连接成功，已安全释放";
                    item.Suggestion = "相机连接正常";
                }
                else
                {
                    item.Status = DiagnosticStatus.Fail;
                    item.Detail = $"OpenDevice 失败 (错误码 0x{ret:X8})";
                    item.Suggestion = "请检查相机是否被 MVS/主程序占用，或 GigE 网卡网段是否正确。";
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                item.ElapsedMs = sw.ElapsedMilliseconds;
                item.Status = DiagnosticStatus.Fail;
                item.Detail = ex.Message;
                item.Suggestion = "请先扫描在线相机并绑定正确序列号，确认 MVS 运行库已安装且未被占用。";
            }
            finally
            {
                if (opened) try { cam?.MV_CC_CloseDevice_NET(); } catch { }
                if (created) try { cam?.MV_CC_DestroyDevice_NET(); } catch { }
            }
            return item;
        }

        private static DiagnosticItem TestDahengConnect(DahengCameraConfig cfg)
        {
            var sw = Stopwatch.StartNew();
            var item = new DiagnosticItem
            {
                Category = "相机连接",
                Name = $"Daheng [{cfg.Name}]",
                Target = $"SN={cfg.SerialNumber}"
            };

            IGXFactory? factory = null;
            IGXDevice? device = null;
            bool inited = false;
            try
            {
                if (string.IsNullOrWhiteSpace(cfg.SerialNumber))
                    throw new InvalidOperationException("未填写大恒相机序列号，请先扫描并绑定");

                factory = IGXFactory.GetInstance();
                factory.Init();
                inited = true;
                var list = new List<IGXDeviceInfo>();
                factory.UpdateAllDeviceList(500, list);

                device = factory.OpenDeviceBySN(cfg.SerialNumber, GX_ACCESS_MODE.GX_ACCESS_EXCLUSIVE);
                sw.Stop();
                item.ElapsedMs = sw.ElapsedMilliseconds;
                item.Status = DiagnosticStatus.Pass;
                item.Detail = "大恒相机 GalaxySDK 独占打开成功，已安全释放";
                item.Suggestion = "相机连接正常";
            }
            catch (Exception ex)
            {
                sw.Stop();
                item.ElapsedMs = sw.ElapsedMilliseconds;
                item.Status = DiagnosticStatus.Fail;
                item.Detail = ex.Message;
                item.Suggestion = "请检查序列号是否正确、网口/USB 连线及是否被 GalaxyView 占用。";
            }
            finally
            {
                try { device?.Close(); } catch { }
                if (inited) try { factory?.Uninit(); } catch { }
            }
            return item;
        }

        private static DiagnosticItem TestToupConnect(ToupCameraConfig cfg)
        {
            var sw = Stopwatch.StartNew();
            var item = new DiagnosticItem
            {
                Category = "相机连接",
                Name = $"ToupCam [{cfg.Name}]",
                Target = !string.IsNullOrWhiteSpace(cfg.DeviceId) ? cfg.DeviceId : cfg.SerialNumber
            };

            Toupcam? cam = null;
            try
            {
                var targetId = cfg.DeviceId;
                if (string.IsNullOrWhiteSpace(targetId))
                {
                    var all = Toupcam.EnumV2();
                    if (all == null || all.Length == 0)
                        throw new InvalidOperationException("未检测到在线图谱相机");
                    targetId = all[0].id;
                }

                cam = Toupcam.Open(targetId);
                sw.Stop();
                item.ElapsedMs = sw.ElapsedMilliseconds;
                if (cam != null)
                {
                    item.Status = DiagnosticStatus.Pass;
                    item.Detail = "图谱相机 SDK 打开成功，已安全释放";
                    item.Suggestion = "相机连接正常";
                }
                else
                {
                    item.Status = DiagnosticStatus.Fail;
                    item.Detail = "Toupcam.Open 返回空句柄";
                    item.Suggestion = "请确认 DeviceId 正确且相机未被其他程序占用。";
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                item.ElapsedMs = sw.ElapsedMilliseconds;
                item.Status = DiagnosticStatus.Fail;
                item.Detail = ex.Message;
                item.Suggestion = "请确认系统已安装图谱相机驱动 (toupcam.dll) 且物理连接正常。";
            }
            finally
            {
                try { cam?.Close(); } catch { }
            }
            return item;
        }

        private static (string Sn, string Model, string Vendor, string Tl) ExtractHkInfo(MyCamera.MV_CC_DEVICE_INFO device)
        {
            if (device.nTLayerType == MyCamera.MV_GIGE_DEVICE)
            {
                var ptr = Marshal.UnsafeAddrOfPinnedArrayElement(device.SpecialInfo.stGigEInfo, 0);
                var gige = Marshal.PtrToStructure<MyCamera.MV_GIGE_DEVICE_INFO>(ptr);
                return (gige.chSerialNumber ?? "", gige.chModelName ?? "", gige.chManufacturerName ?? "Hikvision", "GigE");
            }
            if (device.nTLayerType == MyCamera.MV_USB_DEVICE)
            {
                var ptr = Marshal.UnsafeAddrOfPinnedArrayElement(device.SpecialInfo.stUsb3VInfo, 0);
                var usb = Marshal.PtrToStructure<MyCamera.MV_USB3_DEVICE_INFO>(ptr);
                return (usb.chSerialNumber ?? "", usb.chModelName ?? "", usb.chManufacturerName ?? "Hikvision", "USB3");
            }
            return ("", "", "", "");
        }

        private static void FillBrandResult(DiagnosticItem diag, string brand, int count)
        {
            if (count > 0)
            {
                diag.Status = DiagnosticStatus.Pass;
                diag.Detail = $"发现 {count} 台在线 {brand} 相机";
                diag.Suggestion = "可在“相机扫描与绑定”页一键绑定到数据库行";
            }
            else
            {
                diag.Status = DiagnosticStatus.Warning;
                diag.Detail = $"未发现任何在线 {brand} 相机";
                diag.Suggestion = $"若本机装有 {brand} 相机，请检查电源、数据线/网段、驱动是否安装，或是否被官方软件占用。";
            }
        }

        private static void FillMissingDll(DiagnosticItem diag, long ms, string brand, string msg)
        {
            diag.ElapsedMs = ms;
            diag.Status = DiagnosticStatus.Warning;
            diag.Detail = $"本机未检测到 {brand} 原生 SDK ({msg})";
            diag.Suggestion = $"若本机使用 {brand} 相机，请安装官方 SDK 或把本工具放在主程序目录运行。";
        }

        private static void FillException(DiagnosticItem diag, long ms, string brand, string msg)
        {
            diag.ElapsedMs = ms;
            diag.Status = DiagnosticStatus.Fail;
            diag.Detail = $"枚举异常: {msg}";
            diag.Suggestion = $"请检查 {brand} 驱动与 SDK 状态。";
        }
    }
}

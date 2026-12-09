using ACS.SPiiPlusNET;
using JZNB.AOI.InitDB.Models;
using JZNB.AOI.InitDB.Sdk;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace JZNB.AOI.InitDB.Services
{
    /// <summary>
    /// 现场部署“连不上”综合诊断服务（纯轻量独立版：网卡/网段、串口、TCP/Ping、目录权限、ACS/OPT/DBS 实测）
    /// </summary>
    public class HardwareDiagnosticService
    {
        public const string HardcodedAcsIp = "10.0.0.100";
        public const string HardcodedStilHeightIp = "192.168.81.150";
        public const string HardcodedStilThicknessIp = "192.168.81.151";
        public const string DefaultInterferometerZIp = "192.168.1.49";
        public const string DefaultInterferometerHostIp = "192.168.1.50";

        public List<NetworkAdapterInfo> GetLocalNetworkAdapters()
        {
            var result = new List<NetworkAdapterInfo>();
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var ipProps = nic.GetIPProperties();
                    foreach (var ua in ipProps.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        result.Add(new NetworkAdapterInfo
                        {
                            Name = nic.Name,
                            Description = nic.Description,
                            IpAddress = ua.Address.ToString(),
                            SubnetMask = ua.IPv4Mask?.ToString() ?? "255.255.255.0",
                            Status = nic.OperationalStatus.ToString()
                        });
                    }
                }
            }
            catch { }
            return result;
        }

        public List<SerialPortInfo> GetLocalSerialPorts()
        {
            var list = new List<SerialPortInfo>();
            try
            {
                foreach (var name in SerialPort.GetPortNames())
                {
                    int num = 0;
                    if (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
                        int.TryParse(name[3..], out num);
                    list.Add(new SerialPortInfo { PortName = name, PortNumber = num, Description = "系统可用串口" });
                }
            }
            catch { }
            return list.OrderBy(p => p.PortNumber).ThenBy(p => p.PortName).ToList();
        }

        public bool HasMatchingSubnet(string targetIp, IReadOnlyList<NetworkAdapterInfo> adapters, out string matchedNic)
        {
            matchedNic = string.Empty;
            if (string.IsNullOrWhiteSpace(targetIp)) return false;

            var normalized = targetIp.Trim();
            if (string.Equals(normalized, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                matchedNic = "本机回环 (localhost)";
                return true;
            }

            if (!IPAddress.TryParse(normalized, out var targetAddr)) return false;
            if (IPAddress.IsLoopback(targetAddr))
            {
                matchedNic = "本机回环 (127.0.0.1)";
                return true;
            }

            var targetBytes = targetAddr.GetAddressBytes();
            foreach (var nic in adapters)
            {
                if (!IPAddress.TryParse(nic.IpAddress, out var nicAddr)) continue;
                if (!IPAddress.TryParse(nic.SubnetMask, out var maskAddr)) continue;

                var nicBytes = nicAddr.GetAddressBytes();
                var maskBytes = maskAddr.GetAddressBytes();
                bool match = true;
                for (int i = 0; i < 4; i++)
                {
                    if ((nicBytes[i] & maskBytes[i]) != (targetBytes[i] & maskBytes[i]))
                    {
                        match = false;
                        break;
                    }
                }
                if (match)
                {
                    matchedNic = $"{nic.Name} ({nic.IpAddress})";
                    return true;
                }
            }
            return false;
        }

        public static (string Host, int? Port) ParseHostAndPort(string? rawAddress, int? defaultPort = null)
        {
            if (string.IsNullOrWhiteSpace(rawAddress))
                return (string.Empty, defaultPort);

            var trimmed = rawAddress.Trim();
            var idx = trimmed.LastIndexOf(':');
            if (idx > 0 && int.TryParse(trimmed[(idx + 1)..], out var parsedPort))
                return (trimmed[..idx].Trim(), parsedPort);

            return (trimmed, defaultPort);
        }

        public Task<DiagnosticItem> TestPingAndTcpAsync(
            string category,
            string name,
            string rawAddress,
            int? port = null,
            int timeoutMs = 1800,
            IReadOnlyList<NetworkAdapterInfo>? cachedAdapters = null)
        {
            return Task.Run(async () =>
            {
                var sw = Stopwatch.StartNew();
                var (ip, actualPort) = ParseHostAndPort(rawAddress, port);
                var target = actualPort.HasValue && actualPort.Value > 0 ? $"{ip}:{actualPort.Value}" : ip;
                var item = new DiagnosticItem
                {
                    Category = category,
                    Name = name,
                    Target = string.IsNullOrWhiteSpace(target) ? "(未配置)" : target
                };

                if (string.IsNullOrWhiteSpace(ip))
                {
                    item.Status = DiagnosticStatus.Fail;
                    item.Detail = "未填写 IP 地址";
                    item.Suggestion = "请先在配置页面填写该设备的 IP 地址";
                    return item;
                }

                var adapters = cachedAdapters ?? GetLocalNetworkAdapters();
                bool subnetOk = HasMatchingSubnet(ip, adapters, out var matchedNic);

                bool pingOk = false;
                string pingDetail = "";
                try
                {
                    using var ping = new Ping();
                    var reply = await ping.SendPingAsync(ip, timeoutMs);
                    pingOk = reply.Status == IPStatus.Success;
                    pingDetail = pingOk ? $"Ping通({reply.RoundtripTime}ms)" : $"Ping失败({reply.Status})";
                }
                catch (Exception ex)
                {
                    pingDetail = $"Ping异常({ex.Message})";
                }

                if (actualPort.HasValue && actualPort.Value > 0)
                {
                    bool tcpOk = false;
                    string tcpError = "";
                    try
                    {
                        using var tcp = new TcpClient();
                        using var cts = new CancellationTokenSource(timeoutMs);
                        await tcp.ConnectAsync(ip, actualPort.Value, cts.Token);
                        tcpOk = tcp.Connected;
                    }
                    catch (Exception ex)
                    {
                        tcpError = ex.Message;
                    }

                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;

                    if (tcpOk)
                    {
                        item.Status = DiagnosticStatus.Pass;
                        item.Detail = $"TCP 端口连接成功，{pingDetail}" + (subnetOk ? $"，匹配网卡: {matchedNic}" : "");
                        item.Suggestion = "网络与端口均正常";
                    }
                    else if (pingOk)
                    {
                        item.Status = DiagnosticStatus.Fail;
                        item.Detail = $"{pingDetail}，但 TCP 端口 {actualPort.Value} 无法连接 ({tcpError})";
                        item.Suggestion = $"设备在线但端口 {actualPort.Value} 未开放：请检查设备侧通信服务是否启动、端口号是否正确、或是否被防火墙拦截。";
                    }
                    else
                    {
                        item.Status = DiagnosticStatus.Fail;
                        item.Detail = $"{pingDetail}，TCP 端口 {actualPort.Value} 连接超时";
                        item.Suggestion = subnetOk
                            ? $"本机网段匹配({matchedNic})但设备无响应：请检查设备电源、网线连接、交换机或设备自身 IP 是否确为 {ip}。"
                            : $"本机没有与 {ip} 同网段的网卡！请到“本机网卡 IP 配置”页把对应网卡 IP 设为同网段（如 {SuggestSameSubnetIp(ip)}）。";
                    }
                }
                else
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    if (pingOk)
                    {
                        item.Status = DiagnosticStatus.Pass;
                        item.Detail = pingDetail + (subnetOk ? $"，匹配网卡: {matchedNic}" : "");
                        item.Suggestion = "网络层可达";
                    }
                    else
                    {
                        item.Status = DiagnosticStatus.Fail;
                        item.Detail = pingDetail;
                        item.Suggestion = subnetOk
                            ? $"本机网段匹配({matchedNic})但 Ping 不通：请检查设备供电、网线或设备 IP 是否为 {ip}。"
                            : $"本机没有与 {ip} 同网段的网卡！请到“本机网卡 IP 配置”页把对应网卡 IP 设为 {SuggestSameSubnetIp(ip)}。";
                    }
                }

                return item;
            });
        }

        public Task<DiagnosticItem> TestAcsSdkAsync(string ip = HardcodedAcsIp, IReadOnlyList<NetworkAdapterInfo>? cachedAdapters = null)
        {
            return Task.Run(async () =>
            {
                var sw = Stopwatch.StartNew();
                var item = new DiagnosticItem
                {
                    Category = "运动控制",
                    Name = "ACS 控制器真实连接 (SDK)",
                    Target = $"{ip} (主程序固定 IP)"
                };

                var adapters = cachedAdapters ?? GetLocalNetworkAdapters();
                bool subnetOk = HasMatchingSubnet(ip, adapters, out var matchedNic);

                var pingCheck = await TestPingAndTcpAsync("运动控制", "ACS 网络探测", ip, null, 1200, adapters);
                if (pingCheck.Status == DiagnosticStatus.Fail)
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Fail;
                    item.Detail = $"ACS 网络不通：{pingCheck.Detail}";
                    item.Suggestion = subnetOk
                        ? $"本机网段匹配({matchedNic})但 Ping 不通 {ip}：请检查 ACS 控制器供电、网线，以及 ACS 控制器 IP 是否为 {ip}。"
                        : $"主程序固定连接 ACS {ip}，但本机无 10.0.0.x 网段网卡！请到“本机网卡 IP 配置”页点一键 ACS 预设 (10.0.0.10)。";
                    return item;
                }

                Api? channel = null;
                try
                {
                    channel = new Api();
                    channel.OpenCommEthernet(ip, (int)EthernetCommOption.ACSC_SOCKET_STREAM_PORT);
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    if (channel.IsConnected)
                    {
                        item.Status = DiagnosticStatus.Pass;
                        item.Detail = $"ACS SPiiPlus SDK 连接成功 (TCP Stream)，网卡: {matchedNic}";
                        item.Suggestion = "ACS 控制器通信正常";
                    }
                    else
                    {
                        item.Status = DiagnosticStatus.Fail;
                        item.Detail = "Ping 通但 ACS SDK 未建立连接";
                        item.Suggestion = "请检查 ACS 控制器是否被 MMI/其他软件独占，或尝试重启控制器。";
                    }
                }
                catch (DllNotFoundException ex)
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Warning;
                    item.Detail = $"Ping 通，但缺少 ACS 原生库 ({ex.Message})";
                    item.Suggestion = "请确认 ACS SPiiPlus 运行库已安装或将本工具放在主程序目录运行。";
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Fail;
                    item.Detail = $"ACS SDK 连接异常: {ex.Message}";
                    item.Suggestion = "请检查 ACS 控制器连接数是否已满、是否被 MMI 占用、或防火墙设置。";
                }
                finally
                {
                    try { if (channel != null && channel.IsConnected) channel.CloseComm(); } catch { }
                }

                return item;
            });
        }

        public Task<DiagnosticItem> TestLightSdkAsync(LightInfo light, IReadOnlyList<NetworkAdapterInfo>? cachedAdapters = null)
        {
            return Task.Run(async () =>
            {
                var sw = Stopwatch.StartNew();
                var name = $"光源 [{light.LightBrand} / {light.CameraType}]";

                if (light.Communicate == Protocol.SerialPort)
                    return await TestSerialPortAsync("光源", name, light.SerialPort, 9600);

                if (light.LightBrand == LightBrand.OPTLight)
                {
                    var item = new DiagnosticItem { Category = "光源", Name = $"{name} (OPT SDK)", Target = light.TcpIpAddress };
                    try
                    {
                        var (ok, errCode) = OptLightNative.TestConnectionBySn(light.TcpIpAddress);
                        sw.Stop();
                        item.ElapsedMs = sw.ElapsedMilliseconds;
                        item.Status = ok ? DiagnosticStatus.Pass : DiagnosticStatus.Fail;
                        item.Detail = ok ? "OPT SDK 按 SN 连接成功，已安全断开" : $"OPT SDK 连接失败 (错误码: {errCode})";
                        item.Suggestion = ok ? "光源正常" : "请确认 OPT 控制器 SN 填写正确、已上电且网卡在同一网段。";
                        return item;
                    }
                    catch (DllNotFoundException ex)
                    {
                        sw.Stop();
                        item.ElapsedMs = sw.ElapsedMilliseconds;
                        item.Status = DiagnosticStatus.Warning;
                        item.Detail = $"缺少 OPTController.dll ({ex.Message})";
                        item.Suggestion = "请把本工具放在主程序目录运行，或先用 Ping/TCP 验证 OPT 网口连通性。";
                        return item;
                    }
                    catch (Exception ex)
                    {
                        sw.Stop();
                        item.ElapsedMs = sw.ElapsedMilliseconds;
                        item.Status = DiagnosticStatus.Fail;
                        item.Detail = ex.Message;
                        item.Suggestion = "请核对 OPT 控制器 SN 与网络连接。";
                        return item;
                    }
                }

                // DBS / RedLight / WhiteLight / LTS TCP 光源均走 Ping + TCP 端口实测
                return await TestPingAndTcpAsync("光源", name, light.TcpIpAddress, light.TcpPort, 1800, cachedAdapters);
            });
        }

        public Task<DiagnosticItem> TestSerialPortAsync(string category, string name, int portNumber, int baudRate = 9600)
        {
            return Task.Run(() =>
            {
                var sw = Stopwatch.StartNew();
                var portName = $"COM{portNumber}";
                var item = new DiagnosticItem { Category = category, Name = name, Target = $"{portName} ({baudRate} bps)" };

                var existingPorts = SerialPort.GetPortNames();
                if (!existingPorts.Any(p => string.Equals(p, portName, StringComparison.OrdinalIgnoreCase)))
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Fail;
                    var available = existingPorts.Length > 0 ? string.Join(", ", existingPorts) : "无";
                    item.Detail = $"系统未检测到 {portName}（当前可用串口: {available}）";
                    item.Suggestion = $"请检查 USB 转串口线是否插好、设备管理器驱动是否正常，或将串口号改为实际 COM 号（当前可用: {available}）。";
                    return item;
                }

                try
                {
                    using var sp = new SerialPort(portName, baudRate > 0 ? baudRate : 9600);
                    sp.Open();
                    sp.Close();
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Pass;
                    item.Detail = $"{portName} 存在且可正常打开/释放";
                    item.Suggestion = "串口硬件通道正常";
                }
                catch (UnauthorizedAccessException)
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Fail;
                    item.Detail = $"{portName} 访问被拒绝（可能正被其他程序占用）";
                    item.Suggestion = $"请关闭正在占用 {portName} 的主程序或串口调试助手后重试。";
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Fail;
                    item.Detail = $"{portName} 打开失败: {ex.Message}";
                    item.Suggestion = "请检查串口参数（波特率等）及驱动状态。";
                }

                return item;
            });
        }

        public Task<DiagnosticItem> TestEapLocalBindingAsync(EAPConfigInfo eap, IReadOnlyList<NetworkAdapterInfo>? cachedAdapters = null)
        {
            return Task.Run(() =>
            {
                var sw = Stopwatch.StartNew();
                var item = new DiagnosticItem
                {
                    Category = "EAP/SECS",
                    Name = "EAP 本机 IP 与端口检查",
                    Target = $"{eap.LocalIP}:{eap.LocalPort} (DeviceID={eap.DeviceID})"
                };

                var adapters = cachedAdapters ?? GetLocalNetworkAdapters();
                var localIp = eap.LocalIP?.Trim() ?? string.Empty;
                if (!IPAddress.TryParse(localIp, out var ipAddr))
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Fail;
                    item.Detail = $"本机 IP 格式无效：'{localIp}'";
                    item.Suggestion = "请填写有效的 IPv4 地址（例如 127.0.0.1 或本机网口静态 IP）。";
                    return item;
                }

                if (eap.LocalPort < 1 || eap.LocalPort > 65535)
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Fail;
                    item.Detail = $"本机端口号超出有效范围：{eap.LocalPort}";
                    item.Suggestion = "请将 EAP LocalPort 设为 1 ~ 65535 之间的合法端口（常用 5000）。";
                    return item;
                }

                bool isLocal = localIp == "127.0.0.1" || localIp == "0.0.0.0"
                    || adapters.Any(a => string.Equals(a.IpAddress, localIp, StringComparison.OrdinalIgnoreCase));

                if (!isLocal)
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Fail;
                    item.Detail = $"配置的本机 IP ({localIp}) 不属于当前工控机任何网卡";
                    var validIps = adapters.Where(a => NetworkConfigService.IsValidIpv4(a.IpAddress)).Select(a => a.IpAddress).ToList();
                    var ips = validIps.Count > 0 ? string.Join(", ", validIps) : "无";
                    item.Suggestion = $"请将 EAP LocalIP 修改为当前工控机的实际网口 IP（本机现有: {ips}）。";
                    return item;
                }

                try
                {
                    var listener = new TcpListener(ipAddr, eap.LocalPort);
                    listener.Start();
                    listener.Stop();
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Pass;
                    item.Detail = $"本机 IP 有效，端口 {eap.LocalPort} 空闲可监听";
                    item.Suggestion = "EAP 本机监听配置正常";
                }
                catch (SocketException ex)
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Warning;
                    item.Detail = $"本机 IP 有效，但端口 {eap.LocalPort} 已被占用 ({ex.Message})";
                    item.Suggestion = "如果主程序正在运行则属正常；否则请检查是否有其他进程占用了该端口。";
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Fail;
                    item.Detail = ex.Message;
                    item.Suggestion = "请检查 EAP LocalIP 格式与端口号范围。";
                }

                return item;
            });
        }

        public DiagnosticItem TestDirectoryWritable(string name, string path)
        {
            var sw = Stopwatch.StartNew();
            var item = new DiagnosticItem
            {
                Category = "路径与权限",
                Name = name,
                Target = string.IsNullOrWhiteSpace(path) ? "(未配置)" : path
            };

            if (string.IsNullOrWhiteSpace(path))
            {
                item.Status = DiagnosticStatus.Fail;
                item.Detail = "路径未配置";
                item.Suggestion = "请在“通用与硬件开关”中填写有效路径";
                return item;
            }

            try
            {
                if (!Directory.Exists(path))
                {
                    sw.Stop();
                    item.ElapsedMs = sw.ElapsedMilliseconds;
                    item.Status = DiagnosticStatus.Warning;
                    item.Detail = "目录不存在";
                    item.Suggestion = "请点击“检查 / 创建目录”或在对应磁盘新建该目录（共享路径需先确认网络凭证）。";
                    return item;
                }

                var testFile = Path.Combine(path, $".deploy_probe_{Guid.NewGuid():N}.tmp");
                File.WriteAllText(testFile, "ok");
                File.Delete(testFile);
                sw.Stop();
                item.ElapsedMs = sw.ElapsedMilliseconds;
                item.Status = DiagnosticStatus.Pass;
                item.Detail = "目录存在且可正常读写";
                item.Suggestion = "路径正常";
            }
            catch (Exception ex)
            {
                sw.Stop();
                item.ElapsedMs = sw.ElapsedMilliseconds;
                item.Status = DiagnosticStatus.Fail;
                item.Detail = $"目录不可读写: {ex.Message}";
                item.Suggestion = "请检查磁盘是否存在、文件夹写权限、或共享目录网络连接。";
            }

            return item;
        }

        public string BuildTextReport(
            DatabaseConnectionSettings dbSettings,
            CommonConfigInfo common,
            IReadOnlyList<NetworkAdapterInfo> adapters,
            IReadOnlyList<SerialPortInfo> ports,
            IReadOnlyList<DiagnosticItem> items)
        {
            var sb = new StringBuilder();
            sb.AppendLine("============================================================");
            sb.AppendLine($"AOI 机台部署诊断报告  生成时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("============================================================");
            sb.AppendLine($"机台名称: {common.DeviceName}   客户: {common.Customer}   Map格式: {common.MapFormat}");
            sb.AppendLine($"MySQL: {dbSettings.Host}:{dbSettings.Port} ({dbSettings.BaseDatabase})");
            sb.AppendLine($"主程序配置文件: {dbSettings.MainConfigPath}");
            sb.AppendLine();
            sb.AppendLine("【本机网卡】");
            foreach (var nic in adapters)
                sb.AppendLine($"  - {nic.Name}: {nic.IpAddress} / {nic.SubnetMask} [{nic.Status}] ({nic.Description})");
            sb.AppendLine();
            sb.AppendLine("【本机串口】");
            sb.AppendLine("  " + (ports.Count > 0 ? string.Join(", ", ports.Select(p => p.PortName)) : "无可用串口"));
            sb.AppendLine();
            sb.AppendLine($"【诊断明细】共 {items.Count} 项 | 通过: {items.Count(i => i.Status == DiagnosticStatus.Pass)} | 警告: {items.Count(i => i.Status == DiagnosticStatus.Warning)} | 失败: {items.Count(i => i.Status == DiagnosticStatus.Fail)}");
            sb.AppendLine("------------------------------------------------------------");
            foreach (var it in items)
            {
                sb.AppendLine($"[{it.StatusText}] [{it.Category}] {it.Name} -> {it.Target} ({it.ElapsedMs}ms)");
                sb.AppendLine($"    详情: {it.Detail}");
                if (!string.IsNullOrWhiteSpace(it.Suggestion))
                    sb.AppendLine($"    建议: {it.Suggestion}");
            }
            return sb.ToString();
        }

        private static string SuggestSameSubnetIp(string targetIp)
        {
            var parts = targetIp.Split('.');
            if (parts.Length == 4)
            {
                var last = parts[3] == "10" ? "20" : "10";
                return $"{parts[0]}.{parts[1]}.{parts[2]}.{last}";
            }
            return "与目标同网段的静态 IP";
        }
    }
}

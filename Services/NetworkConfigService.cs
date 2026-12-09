using JZNB.AOI.InitDB.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;

namespace JZNB.AOI.InitDB.Services
{
    public class NetshResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    /// <summary>
    /// 工控机 Windows 网卡静态 IP / 多网段辅助 IP / DHCP 配置服务
    /// </summary>
    public class NetworkConfigService
    {
        public static bool IsRunAsAdministrator()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        public static bool RestartAsAdministrator()
        {
            try
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath)) return false;
                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = true,
                    Verb = "runas"
                });
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static readonly char[] InvalidAdapterNameChars = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];

        private static readonly string[] NonWiredKeywords =
        [
            "bluetooth", "蓝牙", "personal area network",
            "wi-fi", "wifi", "wlan", "wireless", "802.11",
            "virtual", "hyper-v", "vethernet", "vmware", "virtualbox",
            "tap-windows", "wintun", "tailscale", "wireguard", "zerotier",
            "npcap", "loopback", "pseudo", "wan miniport", "teredo", "isatap"
        ];

        /// <summary>
        /// 判断网卡是否为物理有线以太网口（过滤 Wi-Fi、蓝牙、虚拟网卡等）
        /// </summary>
        public static bool IsWiredEthernetAdapter(NetworkInterface nic)
        {
            var isEthernetType = nic.NetworkInterfaceType is
                NetworkInterfaceType.Ethernet or
                NetworkInterfaceType.FastEthernetT or
                NetworkInterfaceType.FastEthernetFx or
                NetworkInterfaceType.GigabitEthernet or
                NetworkInterfaceType.Ethernet3Megabit;

            if (!isEthernetType)
                return false;

            var combined = $"{nic.Name} {nic.Description}";
            foreach (var keyword in NonWiredKeywords)
            {
                if (combined.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// 获取本机全部以太网/无线网卡及已配置的 IPv4 地址（包含未插网线或暂无 IP 的物理网卡）
        /// </summary>
        public List<NetworkAdapterInfo> GetAllManageableAdapters()
        {
            var result = new List<NetworkAdapterInfo>();
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                        continue;

                    var isWired = IsWiredEthernetAdapter(nic);
                    var ipProps = nic.GetIPProperties();
                    bool isDhcp = false;
                    try
                    {
                        isDhcp = ipProps.GetIPv4Properties()?.IsDhcpEnabled ?? false;
                    }
                    catch { }

                    var gateway = ipProps.GatewayAddresses
                        .FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? string.Empty;

                    var ipv4List = ipProps.UnicastAddresses
                        .Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork)
                        .ToList();

                    if (ipv4List.Count == 0)
                    {
                        result.Add(new NetworkAdapterInfo
                        {
                            Id = nic.Id,
                            Name = nic.Name,
                            Description = nic.Description,
                            IpAddress = "(未分配 IP)",
                            SubnetMask = "-",
                            Gateway = gateway,
                            IsDhcpEnabled = isDhcp,
                            Status = nic.OperationalStatus.ToString(),
                            IsWiredEthernet = isWired
                        });
                    }
                    else
                    {
                        foreach (var ua in ipv4List)
                        {
                            result.Add(new NetworkAdapterInfo
                            {
                                Id = nic.Id,
                                Name = nic.Name,
                                Description = nic.Description,
                                IpAddress = ua.Address.ToString(),
                                SubnetMask = ua.IPv4Mask?.ToString() ?? "255.255.255.0",
                                Gateway = gateway,
                                IsDhcpEnabled = isDhcp,
                                Status = nic.OperationalStatus.ToString(),
                                IsWiredEthernet = isWired
                            });
                        }
                    }
                }
            }
            catch
            {
                // 忽略个别虚拟网卡异常
            }
            return result;
        }

        public static bool IsValidIpv4(string? ip)
        {
            if (string.IsNullOrWhiteSpace(ip)) return false;
            return IPAddress.TryParse(ip.Trim(), out var addr) && addr.AddressFamily == AddressFamily.InterNetwork;
        }

        public static string? ValidateNewAdapterName(string? newName, string currentName, IEnumerable<NetworkAdapterInfo> allAdapters)
        {
            var trimmed = newName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmed))
                return "网卡新名称不能为空。";

            if (trimmed.Length > 64)
                return "网卡新名称长度不能超过 64 个字符。";

            if (trimmed.IndexOfAny(InvalidAdapterNameChars) >= 0)
                return "网卡名称不能包含 \\ / : * ? \" < > | 等特殊字符。";

            var conflict = allAdapters.Any(a =>
                !string.Equals(a.Name, currentName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(a.Name, trimmed, StringComparison.OrdinalIgnoreCase));

            if (conflict)
                return $"系统中已存在名为 [{trimmed}] 的其他网卡，请更换一个名称。";

            return null;
        }

        public async Task<NetshResult> SetStaticIpAsync(string interfaceName, string ip, string mask, string? gateway, string? newName = null)
        {
            if (string.IsNullOrWhiteSpace(interfaceName))
                return new NetshResult { Success = false, Message = "请先选择要修改的网卡。" };
            if (!IsValidIpv4(ip))
                return new NetshResult { Success = false, Message = $"IP 地址格式无效：{ip}" };
            if (!IsValidIpv4(mask))
                return new NetshResult { Success = false, Message = $"子网掩码格式无效：{mask}" };
            if (!string.IsNullOrWhiteSpace(gateway) && !IsValidIpv4(gateway))
                return new NetshResult { Success = false, Message = $"默认网关格式无效：{gateway}" };

            var trimmedOldName = interfaceName.Trim();
            var trimmedNewName = string.IsNullOrWhiteSpace(newName) ? trimmedOldName : newName.Trim();
            var needRename = !string.Equals(trimmedOldName, trimmedNewName, StringComparison.Ordinal);

            var gwPart = !string.IsNullOrWhiteSpace(gateway) ? $" gateway={gateway.Trim()}" : string.Empty;
            var ipArgs = $"interface ipv4 set address name=\"{trimmedOldName}\" source=static addr={ip.Trim()} mask={mask.Trim()}{gwPart}";

            if (!needRename)
            {
                return await RunNetshAsync(ipArgs, $"已将网卡 [{trimmedOldName}] 设置为静态 IP {ip.Trim()} / {mask.Trim()}");
            }

            if (IsRunAsAdministrator())
            {
                var ipRes = await RunNetshAsync(ipArgs, $"IP 已设为 {ip.Trim()} / {mask.Trim()}");
                if (!ipRes.Success)
                    return ipRes;

                var renameArgs = $"interface set interface name=\"{trimmedOldName}\" newname=\"{trimmedNewName}\"";
                var renameRes = await RunNetshAsync(renameArgs,
                    $"已将网卡 [{trimmedOldName}] 重命名为 [{trimmedNewName}]，并设置静态 IP {ip.Trim()} / {mask.Trim()}");
                if (!renameRes.Success)
                {
                    return new NetshResult
                    {
                        Success = false,
                        Message = $"静态 IP ({ip.Trim()}) 已设置成功，但网卡重命名失败：\n{renameRes.Message}"
                    };
                }

                return renameRes;
            }
            else
            {
                // 非管理员模式：通过单次 UAC 提权的 PowerShell 脚本依次完成“设静态 IP + 重命名”，避免弹出两次 UAC
                var script = BuildElevatedSetIpAndRenameScript(trimmedOldName, trimmedNewName, ip.Trim(), mask.Trim(), gateway?.Trim());
                return await RunElevatedPowerShellAsync(
                    script,
                    $"已将网卡 [{trimmedOldName}] 重命名为 [{trimmedNewName}]，并设置静态 IP {ip.Trim()} / {mask.Trim()}");
            }
        }

        public Task<NetshResult> RenameAdapterAsync(string interfaceName, string newName)
        {
            if (string.IsNullOrWhiteSpace(interfaceName))
                return Task.FromResult(new NetshResult { Success = false, Message = "请先选择要重命名的网卡。" });
            if (string.IsNullOrWhiteSpace(newName))
                return Task.FromResult(new NetshResult { Success = false, Message = "请输入新的网卡名称。" });

            var trimmedOldName = interfaceName.Trim();
            var trimmedNewName = newName.Trim();
            if (string.Equals(trimmedOldName, trimmedNewName, StringComparison.Ordinal))
                return Task.FromResult(new NetshResult { Success = true, Message = $"网卡名称未变化（当前即为 [{trimmedOldName}]）。" });

            var args = $"interface set interface name=\"{trimmedOldName}\" newname=\"{trimmedNewName}\"";
            return RunNetshAsync(args, $"已将网卡 [{trimmedOldName}] 重命名为 [{trimmedNewName}]");
        }

        public Task<NetshResult> RemoveIpAsync(string interfaceName, string ip)
        {
            if (string.IsNullOrWhiteSpace(interfaceName))
                return Task.FromResult(new NetshResult { Success = false, Message = "请先选择网卡。" });
            if (!IsValidIpv4(ip))
                return Task.FromResult(new NetshResult { Success = false, Message = $"无效的 IP 地址：{ip}" });

            var args = $"interface ipv4 delete address name=\"{interfaceName}\" addr={ip.Trim()}";
            return RunNetshAsync(args, $"已从网卡 [{interfaceName}] 删除 IP {ip.Trim()}");
        }

        public Task<NetshResult> SetDhcpAsync(string interfaceName)
        {
            if (string.IsNullOrWhiteSpace(interfaceName))
                return Task.FromResult(new NetshResult { Success = false, Message = "请先选择网卡。" });

            var args = $"interface ipv4 set address name=\"{interfaceName}\" source=dhcp";
            return RunNetshAsync(args, $"已将网卡 [{interfaceName}] 恢复为自动获取 (DHCP)");
        }

        private static string EscapePowerShellSingleQuoted(string value)
            => value.Replace("'", "''");

        private static string BuildElevatedSetIpAndRenameScript(
            string oldName, string newName, string ip, string mask, string? gateway)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"$oldName = '{EscapePowerShellSingleQuoted(oldName)}'");
            sb.AppendLine($"$newName = '{EscapePowerShellSingleQuoted(newName)}'");
            if (!string.IsNullOrWhiteSpace(gateway))
            {
                sb.AppendLine($"& netsh interface ipv4 set address \"name=$oldName\" source=static addr={ip} mask={mask} gateway={gateway}");
            }
            else
            {
                sb.AppendLine($"& netsh interface ipv4 set address \"name=$oldName\" source=static addr={ip} mask={mask}");
            }
            sb.AppendLine("if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }");
            sb.AppendLine("& netsh interface set interface \"name=$oldName\" \"newname=$newName\"");
            sb.AppendLine("exit $LASTEXITCODE");
            return sb.ToString();
        }

        private static Task<NetshResult> RunElevatedPowerShellAsync(string script, string successMsg)
        {
            return Task.Run(() =>
            {
                try
                {
                    var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                    var psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encoded}",
                        UseShellExecute = true,
                        Verb = "runas",
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    using var proc = Process.Start(psi);
                    if (proc == null)
                        return new NetshResult { Success = false, Message = "未能启动管理员权限进程。" };

                    proc.WaitForExit(15000);
                    if (proc.ExitCode == 0)
                        return new NetshResult { Success = true, Message = successMsg };

                    return new NetshResult
                    {
                        Success = false,
                        Message = $"修改失败 (ExitCode={proc.ExitCode})。\n常见原因：IP 与其他网卡冲突、新网卡名已被占用或包含非法字符。建议点击右上角“管理员重启”以查看详细系统报错。"
                    };
                }
                catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
                {
                    return new NetshResult { Success = false, Message = "已取消管理员权限授权（UAC），未修改网卡配置。" };
                }
                catch (Exception ex)
                {
                    return new NetshResult { Success = false, Message = $"执行网卡配置异常：{ex.Message}" };
                }
            });
        }

        private static Task<NetshResult> RunNetshAsync(string arguments, string successMsg)
        {
            return Task.Run(() =>
            {
                try
                {
                    if (IsRunAsAdministrator())
                    {
                        var psi = new ProcessStartInfo
                        {
                            FileName = "netsh",
                            Arguments = arguments,
                            UseShellExecute = false,
                            RedirectStandardOutput = true,
                            RedirectStandardError = true,
                            CreateNoWindow = true
                        };

                        using var proc = Process.Start(psi);
                        if (proc == null)
                            return new NetshResult { Success = false, Message = "无法启动 netsh 进程。" };

                        var stdout = proc.StandardOutput.ReadToEnd();
                        var stderr = proc.StandardError.ReadToEnd();
                        proc.WaitForExit(10000);

                        if (proc.ExitCode == 0)
                            return new NetshResult { Success = true, Message = successMsg };

                        var errText = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
                        return new NetshResult
                        {
                            Success = false,
                            Message = $"修改失败 (ExitCode={proc.ExitCode})：{errText.Trim()}"
                        };
                    }
                    else
                    {
                        // 未以管理员身份运行时，自动触发 Windows UAC 提权执行 netsh
                        var psi = new ProcessStartInfo
                        {
                            FileName = "netsh",
                            Arguments = arguments,
                            UseShellExecute = true,
                            Verb = "runas",
                            WindowStyle = ProcessWindowStyle.Hidden
                        };
                        using var proc = Process.Start(psi);
                        if (proc == null)
                            return new NetshResult { Success = false, Message = "未能启动管理员权限进程。" };

                        proc.WaitForExit(10000);
                        if (proc.ExitCode == 0)
                            return new NetshResult { Success = true, Message = successMsg };

                        return new NetshResult
                        {
                            Success = false,
                            Message = $"修改失败 (ExitCode={proc.ExitCode})。\n常见原因：该 IP 与其他网卡冲突、新网卡名已被占用或网口已禁用。建议点击右上角“管理员重启”查看详细报错。"
                        };
                    }
                }
                catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
                {
                    return new NetshResult { Success = false, Message = "已取消管理员权限授权（UAC），未修改网卡配置。" };
                }
                catch (Exception ex)
                {
                    return new NetshResult { Success = false, Message = $"执行网卡配置异常：{ex.Message}" };
                }
            });
        }
    }
}

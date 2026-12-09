using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JZNB.AOI.InitDB.Models;
using JZNB.AOI.InitDB.Services;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace JZNB.AOI.InitDB.ViewModels
{
    public partial class NetworkConfigViewModel : PageViewModelBase
    {
        private readonly NetworkConfigService _networkService;
        private string? _lastSelectedAdapterId;

        [ObservableProperty]
        private bool showOnlyWiredAdapters = true;

        [ObservableProperty]
        private NetworkAdapterInfo? selectedAdapter;

        [ObservableProperty]
        private string editNicName = string.Empty;

        [ObservableProperty]
        private string editNewNicName = string.Empty;

        [ObservableProperty]
        private string editNicIp = "10.0.0.10";

        [ObservableProperty]
        private string editNicMask = "255.255.255.0";

        [ObservableProperty]
        private string editNicGateway = string.Empty;

        [ObservableProperty]
        private string linkChangeBannerText = string.Empty;

        [ObservableProperty]
        private NicLinkChangeKind linkChangeBannerKind = NicLinkChangeKind.None;

        [ObservableProperty]
        private string activePresetLabel = string.Empty;

        public ObservableCollection<NetworkAdapterInfo> DisplayAdapters { get; } = new();

        public bool HasLinkChangeBanner => !string.IsNullOrWhiteSpace(LinkChangeBannerText);
        public bool HasActivePreset => !string.IsNullOrWhiteSpace(ActivePresetLabel);

        public string ApplyStaticButtonText =>
            !string.IsNullOrWhiteSpace(EditNicName) &&
            !string.IsNullOrWhiteSpace(EditNewNicName) &&
            !string.Equals(EditNicName.Trim(), EditNewNicName.Trim(), StringComparison.Ordinal)
                ? "设为静态 IP 并重命名"
                : "设为静态 IP";

        public NetworkConfigViewModel(DeployWorkspaceState workspace, NetworkConfigService networkService)
            : base(
                workspace,
                "工控机网卡 IP 配置",
                "支持拔插网线实时定位有线网口，一键设置静态 IP 并同步重命名 Windows 网卡，无需进控制面板")
        {
            _networkService = networkService;
            Workspace.LocalEnvRefreshed += OnLocalEnvRefreshed;
            RebuildDisplayAdapters(null, null, null);
        }

        partial void OnShowOnlyWiredAdaptersChanged(bool value)
        {
            RebuildDisplayAdapters(EditNicName, SelectedAdapter?.IpAddress, null);
        }

        partial void OnEditNicNameChanged(string value)
        {
            OnPropertyChanged(nameof(ApplyStaticButtonText));
        }

        partial void OnEditNewNicNameChanged(string value)
        {
            OnPropertyChanged(nameof(ApplyStaticButtonText));
        }

        partial void OnLinkChangeBannerTextChanged(string value)
        {
            OnPropertyChanged(nameof(HasLinkChangeBanner));
        }

        partial void OnActivePresetLabelChanged(string value)
        {
            OnPropertyChanged(nameof(HasActivePreset));
        }

        private void OnLocalEnvRefreshed(string? preferredNicName, string? preferredIp, string? changedAdapterId)
        {
            RebuildDisplayAdapters(preferredNicName, preferredIp, changedAdapterId);
        }

        private void RebuildDisplayAdapters(string? preferredNicName, string? preferredIp, string? changedAdapterId)
        {
            var prevNicName = !string.IsNullOrWhiteSpace(preferredNicName) ? preferredNicName : EditNicName;
            var prevIp = !string.IsNullOrWhiteSpace(preferredIp) ? preferredIp : SelectedAdapter?.IpAddress;
            var prevAdapterId = _lastSelectedAdapterId;

            var query = Workspace.LocalAdapters.AsEnumerable();
            if (ShowOnlyWiredAdapters)
                query = query.Where(a => a.IsWiredEthernet);

            var sorted = query
                .OrderByDescending(a => a.LinkChangeSequence)
                .ThenByDescending(a => a.IsUp)
                .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            DisplayAdapters.Clear();
            foreach (var item in sorted)
                DisplayAdapters.Add(item);

            // 1. 若检测到网口拔插变化，优先自动选中刚变化的网口并提示
            if (!string.IsNullOrWhiteSpace(changedAdapterId))
            {
                var changedItem = DisplayAdapters.FirstOrDefault(a =>
                    string.Equals(a.Id, changedAdapterId, StringComparison.OrdinalIgnoreCase));

                if (changedItem != null)
                {
                    SelectedAdapter = changedItem;
                    LinkChangeBannerKind = changedItem.LinkChangeKind;
                    var actionText = changedItem.LinkChangeKind == NicLinkChangeKind.Connected ? "刚刚接入" : "刚刚断开";
                    var timeText = changedItem.LinkChangedAt.HasValue ? $" ({changedItem.LinkChangedAt:HH:mm:ss})" : string.Empty;
                    LinkChangeBannerText = $"检测到网线拔插：[{changedItem.Name}] {actionText}{timeText}，已置顶并自动选中";
                    return;
                }
            }

            // 2. 否则尽量保持原有选中项（优先按名称+IP，其次按网卡 Id）
            NetworkAdapterInfo? matched = null;
            if (!string.IsNullOrWhiteSpace(prevNicName))
            {
                matched = DisplayAdapters.FirstOrDefault(a =>
                    string.Equals(a.Name, prevNicName, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(prevIp) &&
                    string.Equals(a.IpAddress, prevIp, StringComparison.OrdinalIgnoreCase))
                    ?? DisplayAdapters.FirstOrDefault(a =>
                        string.Equals(a.Name, prevNicName, StringComparison.OrdinalIgnoreCase));
            }

            if (matched == null && !string.IsNullOrWhiteSpace(prevAdapterId))
            {
                matched = DisplayAdapters.FirstOrDefault(a =>
                    string.Equals(a.Id, prevAdapterId, StringComparison.OrdinalIgnoreCase));
            }

            if (matched != null)
                SelectedAdapter = matched;
        }

        partial void OnSelectedAdapterChanged(NetworkAdapterInfo? value)
        {
            if (value == null) return;
            _lastSelectedAdapterId = value.Id;
            EditNicName = value.Name;

            // 如果用户先点击了常用设备预设，再拔插或选择目标网口，则保留已套用的预设 IP 和新名称
            if (!HasActivePreset)
            {
                EditNewNicName = value.Name;
                if (NetworkConfigService.IsValidIpv4(value.IpAddress))
                    EditNicIp = value.IpAddress;
                if (NetworkConfigService.IsValidIpv4(value.SubnetMask))
                    EditNicMask = value.SubnetMask;
                EditNicGateway = value.Gateway;
            }
        }

        [RelayCommand]
        private void RefreshLocalEnv()
            => Workspace.RefreshLocalEnv(EditNicName, SelectedAdapter?.IpAddress);

        [RelayCommand]
        private void ClearLinkChangeBanner()
        {
            LinkChangeBannerText = string.Empty;
            LinkChangeBannerKind = NicLinkChangeKind.None;
            Workspace.ClearNicLinkHistory();
        }

        [RelayCommand]
        private void ClearActivePreset()
        {
            ActivePresetLabel = string.Empty;
            if (SelectedAdapter != null)
            {
                EditNewNicName = SelectedAdapter.Name;
                if (NetworkConfigService.IsValidIpv4(SelectedAdapter.IpAddress))
                    EditNicIp = SelectedAdapter.IpAddress;
                if (NetworkConfigService.IsValidIpv4(SelectedAdapter.SubnetMask))
                    EditNicMask = SelectedAdapter.SubnetMask;
                EditNicGateway = SelectedAdapter.Gateway;
            }
        }

        [RelayCommand]
        private void ApplyNicPreset(string preset)
        {
            switch (preset)
            {
                case "ACS":
                    ApplyPresetValues("ACS", "10.0.0.10", "255.255.255.0", "ACS 控制器");
                    break;
                case "EFEM":
                    ApplyPresetValues("EFEM", "192.168.0.10", "255.255.255.0", "EFEM");
                    break;
                case "STIL":
                    ApplyPresetValues("STIL", "192.168.81.10", "255.255.255.0", "STIL 传感器");
                    break;
                case "MIC":
                    ApplyPresetValues("MIC", "192.168.137.20", "255.255.255.0", "MIC 传感器");
                    break;
                case "CHR":
                    ApplyPresetValues("CHR", "192.168.170.10", "255.255.255.0", "CHR 传感器");
                    break;
                case "WLI":
                    ApplyPresetValues("WLI-干涉仪", "192.168.1.50", "255.255.255.0", "WLI/干涉仪");
                    break;
                case "RED_LIGHT":
                    ApplyPresetValues("红光光源", "192.168.0.8", "255.255.255.0", "红光光源");
                    break;
                case "WHITE_LIGHT":
                    ApplyPresetValues("白光光源", "192.168.0.3", "255.255.255.0", "白光光源");
                    break;
            }
        }

        private void ApplyPresetValues(string suggestedName, string ip, string mask, string label)
        {
            EditNewNicName = suggestedName;
            EditNicIp = ip;
            EditNicMask = mask;
            EditNicGateway = string.Empty;
            ActivePresetLabel = $"已套用预设：{label}（新网卡名：{suggestedName}，拔插或切换网口时保留此预设）";
            Workspace.StatusMessage = $"已填入 {label} 预设：网卡新名称 [{suggestedName}]，IP {ip} / {mask}";
        }

        [RelayCommand]
        private async Task SetStaticIpAsync()
        {
            if (string.IsNullOrWhiteSpace(EditNicName))
            {
                MessageBox.Show("请先在上方网口列表中选中要配置的网卡（或直接拔插网线自动定位）。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var targetNic = EditNicName.Trim();
            var targetNewName = string.IsNullOrWhiteSpace(EditNewNicName) ? targetNic : EditNewNicName.Trim();
            var needRename = !string.Equals(targetNic, targetNewName, StringComparison.Ordinal);

            if (needRename)
            {
                var nameError = NetworkConfigService.ValidateNewAdapterName(targetNewName, targetNic, Workspace.LocalAdapters);
                if (nameError != null)
                {
                    MessageBox.Show(nameError, "网卡名称无效", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            var targetIp = EditNicIp.Trim();
            var targetMask = EditNicMask.Trim();
            var targetGateway = EditNicGateway.Trim();

            var renameInfo = needRename ? $"网卡改名: {targetNic}  →  {targetNewName}\n" : $"目标网卡: {targetNic}（名称不变）\n";
            var confirm = MessageBox.Show(
                $"确定应用以下网卡配置吗？\n\n{renameInfo}IPv4 地址: {targetIp}\n子网掩码: {targetMask}\n默认网关: {(string.IsNullOrWhiteSpace(targetGateway) ? "(不设置)" : targetGateway)}\n\n注意：如果是远程桌面连接的网卡，修改 IP 可能导致远程断开！",
                needRename ? "确认修改静态 IP 并重命名" : "确认修改静态 IP",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            var busyText = needRename
                ? $"正在配置网卡 [{targetNic}] → [{targetNewName}] ({targetIp})..."
                : $"正在修改网卡 [{targetNic}] 静态 IP ({targetIp})...";

            await Workspace.RunBusyAsync(busyText, async () =>
            {
                var res = await _networkService.SetStaticIpAsync(targetNic, targetIp, targetMask, targetGateway, targetNewName);
                if (res.Success)
                {
                    ActivePresetLabel = string.Empty;
                    var finalName = needRename ? targetNewName : targetNic;
                    await Workspace.WaitAndRefreshAdaptersAsync(
                        list => list.Any(a => string.Equals(a.Name, finalName, StringComparison.OrdinalIgnoreCase)
                                           && string.Equals(a.IpAddress, targetIp, StringComparison.OrdinalIgnoreCase)
                                           && string.Equals(a.SubnetMask, targetMask, StringComparison.OrdinalIgnoreCase)),
                        finalName,
                        targetIp,
                        maxWaitMs: 5000);
                }
                else
                {
                    Workspace.RefreshLocalEnv(targetNic, targetIp);
                }
                Workspace.StatusMessage = res.Message;
                MessageBox.Show(res.Message, res.Success ? "配置成功" : "配置失败", MessageBoxButton.OK,
                    res.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
            });
        }

        [RelayCommand]
        private async Task RenameAdapterAsync()
        {
            if (string.IsNullOrWhiteSpace(EditNicName))
            {
                MessageBox.Show("请先在上方网口列表中选中要重命名的网卡。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var targetNic = EditNicName.Trim();
            var targetNewName = EditNewNicName.Trim();
            var nameError = NetworkConfigService.ValidateNewAdapterName(targetNewName, targetNic, Workspace.LocalAdapters);
            if (nameError != null)
            {
                MessageBox.Show(nameError, "网卡名称无效", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.Equals(targetNic, targetNewName, StringComparison.Ordinal))
            {
                MessageBox.Show($"网卡当前名称已经是 [{targetNic}]，请先在“网卡新名称”中输入新名字。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var confirm = MessageBox.Show(
                $"确定将 Windows 网卡 [{targetNic}] 重命名为 [{targetNewName}] 吗？\n（不修改当前 IP 地址）",
                "确认重命名网卡",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            await Workspace.RunBusyAsync($"正在将网卡 [{targetNic}] 重命名为 [{targetNewName}]...", async () =>
            {
                var res = await _networkService.RenameAdapterAsync(targetNic, targetNewName);
                if (res.Success)
                {
                    ActivePresetLabel = string.Empty;
                    await Workspace.WaitAndRefreshAdaptersAsync(
                        list => list.Any(a => string.Equals(a.Name, targetNewName, StringComparison.OrdinalIgnoreCase)),
                        targetNewName,
                        maxWaitMs: 4000);
                }
                else
                {
                    Workspace.RefreshLocalEnv(targetNic);
                }
                Workspace.StatusMessage = res.Message;
                MessageBox.Show(res.Message, res.Success ? "重命名成功" : "重命名失败", MessageBoxButton.OK,
                    res.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
            });
        }

        [RelayCommand]
        private async Task RemoveSelectedIpAsync()
        {
            if (SelectedAdapter == null || !NetworkConfigService.IsValidIpv4(SelectedAdapter.IpAddress))
            {
                MessageBox.Show("请先在上方网口列表中选中一条有效的 IPv4 记录。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var targetNic = SelectedAdapter.Name;
            var removedIp = SelectedAdapter.IpAddress;
            var confirm = MessageBox.Show(
                $"确定从网卡 [{targetNic}] 删除 IP 地址 {removedIp} 吗？",
                "确认删除 IP",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            await Workspace.RunBusyAsync($"正在删除 IP {removedIp}...", async () =>
            {
                var res = await _networkService.RemoveIpAsync(targetNic, removedIp);
                if (res.Success)
                {
                    await Workspace.WaitAndRefreshAdaptersAsync(
                        list => !list.Any(a => string.Equals(a.Name, targetNic, StringComparison.OrdinalIgnoreCase)
                                            && string.Equals(a.IpAddress, removedIp, StringComparison.OrdinalIgnoreCase)),
                        targetNic);
                }
                else
                {
                    Workspace.RefreshLocalEnv(targetNic);
                }
                Workspace.StatusMessage = res.Message;
                MessageBox.Show(res.Message, res.Success ? "删除成功" : "删除失败", MessageBoxButton.OK,
                    res.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
            });
        }

        [RelayCommand]
        private async Task SetDhcpAsync()
        {
            if (string.IsNullOrWhiteSpace(EditNicName))
            {
                MessageBox.Show("请先在上方网口列表中选中要恢复 DHCP 的网卡。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var targetNic = EditNicName.Trim();
            var confirm = MessageBox.Show(
                $"确定将网卡 [{targetNic}] 恢复为自动获取 IP (DHCP) 吗？该网卡上所有手动设置的静态 IP 将被清除。",
                "确认恢复 DHCP",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            await Workspace.RunBusyAsync($"正在将网卡 [{targetNic}] 恢复为 DHCP...", async () =>
            {
                var res = await _networkService.SetDhcpAsync(targetNic);
                if (res.Success)
                {
                    ActivePresetLabel = string.Empty;
                    await Workspace.WaitAndRefreshAdaptersAsync(
                        list => list.Any(a => string.Equals(a.Name, targetNic, StringComparison.OrdinalIgnoreCase)
                                           && a.IsDhcpEnabled),
                        targetNic,
                        maxWaitMs: 5000);
                }
                else
                {
                    Workspace.RefreshLocalEnv(targetNic);
                }
                Workspace.StatusMessage = res.Message;
                MessageBox.Show(res.Message, res.Success ? "操作成功" : "操作失败", MessageBoxButton.OK,
                    res.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
            });
        }

        [RelayCommand]
        private void RestartAsAdmin()
        {
            if (NetworkConfigService.RestartAsAdministrator())
            {
                Application.Current.Shutdown();
            }
            else
            {
                Workspace.StatusMessage = "已取消以管理员身份重启。";
            }
        }
    }
}

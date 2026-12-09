using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;

namespace JZNB.AOI.InitDB.Models
{
    public enum DiagnosticStatus
    {
        Pending,
        Pass,
        Warning,
        Fail,
        Skipped
    }

    public partial class DiagnosticItem : ObservableObject
    {
        [ObservableProperty] private string category = string.Empty;
        [ObservableProperty] private string name = string.Empty;
        [ObservableProperty] private string target = string.Empty;
        [ObservableProperty] private DiagnosticStatus status = DiagnosticStatus.Pending;
        [ObservableProperty] private long elapsedMs;
        [ObservableProperty] private string detail = string.Empty;
        [ObservableProperty] private string suggestion = string.Empty;

        public string StatusText => Status switch
        {
            DiagnosticStatus.Pass => "通过",
            DiagnosticStatus.Warning => "警告",
            DiagnosticStatus.Fail => "失败",
            DiagnosticStatus.Skipped => "已跳过",
            _ => "待检测"
        };

        partial void OnStatusChanged(DiagnosticStatus value) => OnPropertyChanged(nameof(StatusText));
    }

    public enum NicLinkChangeKind
    {
        None,
        Connected,
        Disconnected
    }

    public partial class NetworkAdapterInfo : ObservableObject
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string IpAddress { get; set; } = string.Empty;
        public string SubnetMask { get; set; } = string.Empty;
        public string Gateway { get; set; } = string.Empty;
        public bool IsDhcpEnabled { get; set; }
        public string Status { get; set; } = string.Empty;
        public bool IsWiredEthernet { get; set; }

        [ObservableProperty]
        private NicLinkChangeKind linkChangeKind = NicLinkChangeKind.None;

        [ObservableProperty]
        private DateTime? linkChangedAt;

        [ObservableProperty]
        private long linkChangeSequence;

        [ObservableProperty]
        private bool isBlinking;

        public bool IsUp => string.Equals(Status, "Up", StringComparison.OrdinalIgnoreCase);
        public string StatusDisplay => IsUp ? "已连接" : "未连接";
        public bool HasActivityBadge => LinkChangeKind != NicLinkChangeKind.None;
        public string ActivityBadgeText => LinkChangeKind switch
        {
            NicLinkChangeKind.Connected => LinkChangedAt.HasValue ? $"刚刚接入 {LinkChangedAt:HH:mm:ss}" : "刚刚接入",
            NicLinkChangeKind.Disconnected => LinkChangedAt.HasValue ? $"刚刚断开 {LinkChangedAt:HH:mm:ss}" : "刚刚断开",
            _ => string.Empty
        };

        public string DhcpText => IsDhcpEnabled ? "自动 (DHCP)" : "静态 IP";
        public string Display => $"{IpAddress} / {SubnetMask} ({Name})";

        partial void OnLinkChangeKindChanged(NicLinkChangeKind value)
        {
            OnPropertyChanged(nameof(HasActivityBadge));
            OnPropertyChanged(nameof(ActivityBadgeText));
        }

        partial void OnLinkChangedAtChanged(DateTime? value)
        {
            OnPropertyChanged(nameof(ActivityBadgeText));
        }
    }

    public class SerialPortInfo
    {
        public string PortName { get; set; } = string.Empty;
        public int PortNumber { get; set; }
        public string Description { get; set; } = string.Empty;
    }

    public class DiscoveredCameraItem
    {
        public string Brand { get; set; } = string.Empty;
        public string ModelName { get; set; } = string.Empty;
        public string SerialNumber { get; set; } = string.Empty;
        public string DeviceId { get; set; } = string.Empty;
        public string VendorName { get; set; } = string.Empty;
        public uint CardIndex { get; set; }
        public uint CameraIndex { get; set; }
        public string TransportLayerType { get; set; } = string.Empty;
        public bool IsAvailable { get; set; } = true;
    }

    public class TableInitResult
    {
        public string Database { get; set; } = string.Empty;
        public string TableName { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class MachineDeployTemplate
    {
        public string TemplateVersion { get; set; } = "1.0";
        public DateTime ExportedAt { get; set; } = DateTime.Now;
        public string MachineTag { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

        public CommonConfigInfo? CommonConfig { get; set; }
        public List<EFEMConfigInfo> EfemConfigs { get; set; } = new();
        public List<EAPConfigInfo> EapConfigs { get; set; } = new();
        public List<LightInfo> LightInfos { get; set; } = new();
        public List<TurretConfig> TurretConfigs { get; set; } = new();
        public List<BopixelCameraConfig> BopixelCameras { get; set; } = new();
        public List<HKCameraConfig> HkCameras { get; set; } = new();
        public List<DahengCameraConfig> DahengCameras { get; set; } = new();
        public List<ToupCameraConfig> ToupCameras { get; set; } = new();
    }
}

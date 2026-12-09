using CommunityToolkit.Mvvm.ComponentModel;
using JZNB.AOI.InitDB.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace JZNB.AOI.InitDB.Services
{
    /// <summary>
    /// 跨页面共享工作区状态（统一承载机台配置集合、操作日志、忙碌状态与实时网卡监听）
    /// </summary>
    public partial class DeployWorkspaceState : ObservableObject, IDisposable
    {
        private readonly DeployDatabaseService _dbService;
        private readonly HardwareDiagnosticService _diagService;
        private readonly NetworkConfigService _networkService;
        private readonly object _nicDebounceLock = new();
        private CancellationTokenSource? _nicDebounceCts;
        private readonly CancellationTokenSource _monitorCts = new();
        private readonly Dictionary<string, string> _nicStatusSnapshot = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, (NicLinkChangeKind Kind, DateTime ChangedAt, long Sequence)> _nicLinkHistory = new(StringComparer.OrdinalIgnoreCase);
        private bool _hasBaselineSnapshot;
        private long _linkChangeSeq;
        private volatile string _lastPolledSignature = string.Empty;
        private volatile bool _hasActiveBlinking;
        private static readonly TimeSpan BlinkDuration = TimeSpan.FromSeconds(10);
        private bool _disposed;

        public bool HasLoadedFromDb { get; private set; }

        public bool IsAdmin => NetworkConfigService.IsRunAsAdministrator();
        public string AdminBadgeText => IsAdmin ? "管理员权限 · 可直接修改网卡" : "普通权限 · 改网卡时将弹出 UAC 授权";

        public DatabaseConnectionSettings DbSettings { get; } = new();

        [ObservableProperty]
        private CommonConfigInfo commonConfig = new();

        [ObservableProperty]
        private bool isBusy;

        [ObservableProperty]
        private string statusMessage = "就绪：正在加载配置...";

        [ObservableProperty]
        private string logText = string.Empty;

        [ObservableProperty]
        private string nicLastRefreshText = "实时拔插监听已开启";

        public ObservableCollection<EFEMConfigInfo> EfemConfigs { get; } = new();
        public ObservableCollection<EAPConfigInfo> EapConfigs { get; } = new();
        public ObservableCollection<LightInfo> LightInfos { get; } = new();
        public ObservableCollection<TurretConfig> TurretConfigs { get; } = new();
        public ObservableCollection<BopixelCameraConfig> BopixelCameras { get; } = new();
        public ObservableCollection<HKCameraConfig> HkCameras { get; } = new();
        public ObservableCollection<DahengCameraConfig> DahengCameras { get; } = new();
        public ObservableCollection<ToupCameraConfig> ToupCameras { get; } = new();
        public ObservableCollection<DiscoveredCameraItem> DiscoveredCameras { get; } = new();
        public ObservableCollection<NetworkAdapterInfo> LocalAdapters { get; } = new();
        public ObservableCollection<SerialPortInfo> LocalSerialPorts { get; } = new();
        public ObservableCollection<DiagnosticItem> DiagnosticItems { get; } = new();

        public event Action<string?, string?, string?>? LocalEnvRefreshed;
        public event Action<int>? NavigateRequested;

        public DeployWorkspaceState(
            DeployDatabaseService dbService,
            HardwareDiagnosticService diagService,
            NetworkConfigService networkService)
        {
            _dbService = dbService;
            _diagService = diagService;
            _networkService = networkService;

            DbSettings.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(DatabaseConnectionSettings.Host)
                    or nameof(DatabaseConnectionSettings.Port)
                    or nameof(DatabaseConnectionSettings.UserId)
                    or nameof(DatabaseConnectionSettings.Password)
                    or nameof(DatabaseConnectionSettings.BaseDatabase)
                    or nameof(DatabaseConnectionSettings.MainConfigPath))
                {
                    HasLoadedFromDb = false;
                }
            };

            NetworkChange.NetworkAddressChanged += OnSystemNetworkChanged;
            NetworkChange.NetworkAvailabilityChanged += OnSystemNetworkAvailabilityChanged;

            InitializeOnStartup();
            StartNicLinkMonitorLoop();
        }

        partial void OnStatusMessageChanged(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var line = $"[{DateTime.Now:HH:mm:ss}] {value}";
            LogText = string.IsNullOrEmpty(LogText) ? line : $"{LogText}{Environment.NewLine}{line}";
        }

        public void ClearLog()
        {
            LogText = string.Empty;
        }

        public void RequestNavigate(int pageIndex)
        {
            NavigateRequested?.Invoke(pageIndex);
        }

        private void InitializeOnStartup()
        {
            DbSettings.LocalConfigPath = AppConfigHelper.GetLocalConfigPath();
            DbSettings.MainConfigPath = AppConfigHelper.DetectMainConfigPath();

            var sourcePath = !string.IsNullOrWhiteSpace(DbSettings.MainConfigPath)
                ? DbSettings.MainConfigPath
                : DbSettings.LocalConfigPath;

            var settings = AppConfigHelper.ReadAppSettings(sourcePath);
            settings.TryGetValue("BaseDBConnStr", out var baseConn);
            settings.TryGetValue("JobDBConnStr", out var jobConn);
            settings.TryGetValue("LogDBConnStr", out var logConn);
            DbSettings.ParseFromConnectionString(baseConn, jobConn, logConn);

            RefreshLocalEnv();
        }

        public void RefreshLocalEnv(string? preferredNicName = null, string? preferredIp = null)
        {
            var adapters = _networkService.GetAllManageableAdapters();
            var ports = _diagService.GetLocalSerialPorts();
            ApplyAdaptersToUi(adapters, ports, preferredNicName, preferredIp, isManualOrActionRefresh: true);
            NicLastRefreshText = $"实时拔插监听中 · 最近刷新 {DateTime.Now:HH:mm:ss}";
            StatusMessage = $"本机环境已刷新：检测到 {LocalAdapters.Count} 条网卡 IP 记录、{LocalSerialPorts.Count} 个可用串口。";
        }

        public void ClearNicLinkHistory()
        {
            _nicLinkHistory.Clear();
            _hasActiveBlinking = false;
            foreach (var nic in LocalAdapters)
            {
                nic.LinkChangeKind = NicLinkChangeKind.None;
                nic.LinkChangedAt = null;
                nic.LinkChangeSequence = 0;
                nic.IsBlinking = false;
            }
            LocalEnvRefreshed?.Invoke(null, null, null);
        }

        public async Task WaitAndRefreshAdaptersAsync(
            Func<List<NetworkAdapterInfo>, bool> isApplied,
            string targetNicName,
            string? targetIp = null,
            int maxWaitMs = 4000)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(maxWaitMs);
            List<NetworkAdapterInfo> latest = new();

            while (DateTime.UtcNow < deadline)
            {
                latest = await Task.Run(() => _networkService.GetAllManageableAdapters());
                if (isApplied(latest))
                    break;
                await Task.Delay(250);
            }

            var ports = await Task.Run(() => _diagService.GetLocalSerialPorts());
            ApplyAdaptersToUi(latest, ports, targetNicName, targetIp, isManualOrActionRefresh: true);
            NicLastRefreshText = $"实时拔插监听中 · 最近刷新 {DateTime.Now:HH:mm:ss}";
        }

        private static string BuildAdaptersSignature(IReadOnlyList<NetworkAdapterInfo> adapters)
        {
            return string.Join(";",
                adapters
                    .OrderBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(a => a.IpAddress, StringComparer.OrdinalIgnoreCase)
                    .Select(a => $"{a.Id}|{a.Name}|{a.Status}|{a.IpAddress}|{a.SubnetMask}|{a.Gateway}|{a.IsDhcpEnabled}"));
        }

        private string? ApplyAdaptersToUi(
            IReadOnlyList<NetworkAdapterInfo> adapters,
            IReadOnlyList<SerialPortInfo> ports,
            string? preferredNicName,
            string? preferredIp,
            bool isManualOrActionRefresh = false)
        {
            var now = DateTime.Now;
            var changedAdapters = new List<(NetworkAdapterInfo Adapter, NicLinkChangeKind Kind)>();

            // 按物理网卡 Id 去重检测 Up / Down 拔插状态变化
            var uniqueById = adapters
                .Where(a => !string.IsNullOrWhiteSpace(a.Id))
                .GroupBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();

            if (_hasBaselineSnapshot)
            {
                foreach (var nic in uniqueById)
                {
                    var isNowUp = nic.IsUp;
                    if (_nicStatusSnapshot.TryGetValue(nic.Id, out var prevStatus))
                    {
                        var wasUp = string.Equals(prevStatus, "Up", StringComparison.OrdinalIgnoreCase);
                        if (wasUp != isNowUp)
                        {
                            var kind = isNowUp ? NicLinkChangeKind.Connected : NicLinkChangeKind.Disconnected;
                            _nicLinkHistory[nic.Id] = (kind, now, ++_linkChangeSeq);
                            changedAdapters.Add((nic, kind));
                        }
                    }
                    else
                    {
                        // 新插入的 USB 网卡等设备
                        var kind = isNowUp ? NicLinkChangeKind.Connected : NicLinkChangeKind.Disconnected;
                        _nicLinkHistory[nic.Id] = (kind, now, ++_linkChangeSeq);
                        changedAdapters.Add((nic, kind));
                    }
                }
            }

            _nicStatusSnapshot.Clear();
            foreach (var nic in uniqueById)
                _nicStatusSnapshot[nic.Id] = nic.Status;
            _hasBaselineSnapshot = true;

            var anyBlinking = false;
            foreach (var nic in adapters)
            {
                if (!string.IsNullOrWhiteSpace(nic.Id) && _nicLinkHistory.TryGetValue(nic.Id, out var hist))
                {
                    nic.LinkChangeKind = hist.Kind;
                    nic.LinkChangedAt = hist.ChangedAt;
                    nic.LinkChangeSequence = hist.Sequence;
                    nic.IsBlinking = (now - hist.ChangedAt) < BlinkDuration;
                    if (nic.IsBlinking)
                        anyBlinking = true;
                }
            }
            _hasActiveBlinking = anyBlinking;
            _lastPolledSignature = BuildAdaptersSignature(adapters);

            LocalAdapters.Clear();
            foreach (var nic in adapters)
                LocalAdapters.Add(nic);

            LocalSerialPorts.Clear();
            foreach (var port in ports)
                LocalSerialPorts.Add(port);

            // 若有拔插变化，优先选取刚变化的有线网口
            var primaryChanged = changedAdapters
                .OrderByDescending(x => x.Adapter.IsWiredEthernet)
                .ThenByDescending(x => x.Kind == NicLinkChangeKind.Connected)
                .FirstOrDefault();

            var changedAdapterId = primaryChanged.Adapter?.Id;

            if (!isManualOrActionRefresh && changedAdapters.Count > 0 && !IsBusy)
            {
                var summary = string.Join("、", changedAdapters.Select(x =>
                    $"[{x.Adapter.Name}] {(x.Kind == NicLinkChangeKind.Connected ? "刚刚接入" : "刚刚断开")}"));
                StatusMessage = $"检测到网口拔插变化：{summary} ({now:HH:mm:ss})";
            }

            LocalEnvRefreshed?.Invoke(preferredNicName, preferredIp, changedAdapterId);
            return changedAdapterId;
        }

        private void StartNicLinkMonitorLoop()
        {
            var token = _monitorCts.Token;
            _ = Task.Run(async () =>
            {
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(800));
                try
                {
                    while (await timer.WaitForNextTickAsync(token))
                    {
                        if (_disposed || IsBusy) continue;

                        var adapters = _networkService.GetAllManageableAdapters();
                        var sig = BuildAdaptersSignature(adapters);
                        var changed = !string.Equals(sig, _lastPolledSignature, StringComparison.Ordinal);

                        if (changed)
                        {
                            var ports = _diagService.GetLocalSerialPorts();
                            var dispatcher = Application.Current?.Dispatcher;
                            if (dispatcher == null || dispatcher.HasShutdownStarted) continue;

                            _ = dispatcher.BeginInvoke(() =>
                            {
                                if (_disposed) return;
                                var changedId = ApplyAdaptersToUi(adapters, ports, null, null);
                                NicLastRefreshText = $"实时拔插监听中 · 最近刷新 {DateTime.Now:HH:mm:ss}";
                                if (changedId == null && !IsBusy)
                                    StatusMessage = $"检测到本机网卡配置变化，已实时刷新 ({DateTime.Now:HH:mm:ss})";
                            });
                        }
                        else if (_hasActiveBlinking)
                        {
                            var dispatcher = Application.Current?.Dispatcher;
                            if (dispatcher == null || dispatcher.HasShutdownStarted) continue;

                            _ = dispatcher.BeginInvoke(() =>
                            {
                                if (_disposed) return;
                                var now = DateTime.Now;
                                var stillBlinking = false;
                                foreach (var nic in LocalAdapters)
                                {
                                    if (!nic.IsBlinking) continue;
                                    if (!nic.LinkChangedAt.HasValue || (now - nic.LinkChangedAt.Value) >= BlinkDuration)
                                        nic.IsBlinking = false;
                                    else
                                        stillBlinking = true;
                                }
                                _hasActiveBlinking = stillBlinking;
                            });
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    // 退出时取消
                }
                catch
                {
                    // 忽略瞬态轮询异常
                }
            }, token);
        }

        private void OnSystemNetworkChanged(object? sender, EventArgs e)
            => ScheduleRealtimeNicRefresh("检测到系统 IP/网段变化，已实时刷新");

        private void OnSystemNetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
            => ScheduleRealtimeNicRefresh("检测到网线/网卡状态变化，已实时刷新");

        private void ScheduleRealtimeNicRefresh(string reason)
        {
            if (_disposed) return;
            CancellationToken token;
            lock (_nicDebounceLock)
            {
                _nicDebounceCts?.Cancel();
                _nicDebounceCts?.Dispose();
                _nicDebounceCts = new CancellationTokenSource();
                token = _nicDebounceCts.Token;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(300, token);
                    var adapters = _networkService.GetAllManageableAdapters();
                    var sig = BuildAdaptersSignature(adapters);
                    if (string.Equals(sig, _lastPolledSignature, StringComparison.Ordinal))
                        return;

                    var ports = _diagService.GetLocalSerialPorts();
                    if (token.IsCancellationRequested || _disposed) return;

                    var dispatcher = Application.Current?.Dispatcher;
                    if (dispatcher == null || dispatcher.HasShutdownStarted) return;

                    _ = dispatcher.BeginInvoke(() =>
                    {
                        if (_disposed) return;
                        var changedId = ApplyAdaptersToUi(adapters, ports, null, null);
                        NicLastRefreshText = $"实时拔插监听中 · 最近刷新 {DateTime.Now:HH:mm:ss}";
                        if (changedId == null && !IsBusy)
                            StatusMessage = $"{reason} ({DateTime.Now:HH:mm:ss})";
                    });
                }
                catch (OperationCanceledException)
                {
                    // 防抖取消，忽略
                }
            });
        }

        public async Task TryAutoLoadFromDatabaseAsync()
        {
            if (IsBusy || _disposed) return;
            IsBusy = true;
            StatusMessage = $"正在自动连接并读取数据库 ({DbSettings.Host}/{DbSettings.BaseDatabase})...";
            try
            {
                await LoadFromDatabaseCoreAsync();
            }
            catch (Exception ex)
            {
                StatusMessage = $"自动读取数据库未成功（{ex.Message}），请先在“数据库与初始化”核对连接或执行安全初始化。";
            }
            finally
            {
                IsBusy = false;
            }
        }

        public async Task LoadFromDatabaseAsync()
        {
            await RunBusyAsync("正在从数据库加载全部机台配置...", LoadFromDatabaseCoreAsync);
        }

        public async Task LoadFromDatabaseCoreAsync()
        {
            var data = await _dbService.LoadAllConfigsAsync(DbSettings);
            CommonConfig = data.CommonConfig;

            ReplaceCollection(EfemConfigs, data.EfemConfigs);
            ReplaceCollection(EapConfigs, data.EapConfigs);
            ReplaceCollection(LightInfos, data.LightInfos);
            ReplaceCollection(TurretConfigs, data.TurretConfigs);
            ReplaceCollection(BopixelCameras, data.BopixelCameras);
            ReplaceCollection(HkCameras, data.HkCameras);
            ReplaceCollection(DahengCameras, data.DahengCameras);
            ReplaceCollection(ToupCameras, data.ToupCameras);
            HasLoadedFromDb = true;

            StatusMessage = $"配置加载成功：EFEM({EfemConfigs.Count}) / EAP({EapConfigs.Count}) / 光源({LightInfos.Count}) / 转塔({TurretConfigs.Count}) / 相机({BopixelCameras.Count + HkCameras.Count + DahengCameras.Count + ToupCameras.Count})";
        }

        public async Task SaveAllToDatabaseAsync()
        {
            await RunBusyAsync("正在保存全部配置到数据库...", async () =>
            {
                var payload = BuildLoadedPayload();
                await _dbService.SaveAllConfigsAsync(DbSettings, payload);
                StatusMessage = $"保存成功 ({DateTime.Now:HH:mm:ss})：已将全部配置写入 MySQL ({DbSettings.Host}/{DbSettings.BaseDatabase})。";
                MessageBox.Show("全部配置已成功保存到数据库！",
                    "保存成功", MessageBoxButton.OK, MessageBoxImage.Information);
            });
        }

        public LoadedDeployConfig BuildLoadedPayload()
        {
            return new LoadedDeployConfig
            {
                CommonConfig = CommonConfig,
                EfemConfigs = EfemConfigs.ToList(),
                EapConfigs = EapConfigs.ToList(),
                LightInfos = LightInfos.ToList(),
                TurretConfigs = TurretConfigs.ToList(),
                BopixelCameras = BopixelCameras.ToList(),
                HkCameras = HkCameras.ToList(),
                DahengCameras = DahengCameras.ToList(),
                ToupCameras = ToupCameras.ToList()
            };
        }

        public async Task RunBusyAsync(string busyText, Func<Task> action)
        {
            if (IsBusy) return;
            IsBusy = true;
            StatusMessage = busyText;
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                StatusMessage = $"操作失败: {ex.Message}";
                MessageBox.Show($"操作发生异常：\n{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsBusy = false;
            }
        }

        public void AddOrUpdateDiagnostic(DiagnosticItem item)
        {
            var existing = DiagnosticItems.FirstOrDefault(x => x.Category == item.Category && x.Name == item.Name);
            if (existing != null)
            {
                var idx = DiagnosticItems.IndexOf(existing);
                DiagnosticItems[idx] = item;
            }
            else
            {
                DiagnosticItems.Add(item);
            }
        }

        public static void ShowSingleDiagMessage(DiagnosticItem item)
        {
            var icon = item.Status switch
            {
                DiagnosticStatus.Pass => MessageBoxImage.Information,
                DiagnosticStatus.Warning => MessageBoxImage.Warning,
                _ => MessageBoxImage.Error
            };
            MessageBox.Show(
                $"目标: {item.Target}\n状态: {item.StatusText} ({item.ElapsedMs}ms)\n详情: {item.Detail}\n\n排查建议:\n{item.Suggestion}",
                $"{item.Category} - {item.Name}",
                MessageBoxButton.OK,
                icon);
        }

        public static void ReplaceCollection<T>(ObservableCollection<T> collection, IEnumerable<T> items)
        {
            collection.Clear();
            foreach (var item in items)
                collection.Add(item);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            NetworkChange.NetworkAddressChanged -= OnSystemNetworkChanged;
            NetworkChange.NetworkAvailabilityChanged -= OnSystemNetworkAvailabilityChanged;
            try
            {
                _monitorCts.Cancel();
                _monitorCts.Dispose();
            }
            catch { }
            lock (_nicDebounceLock)
            {
                _nicDebounceCts?.Cancel();
                _nicDebounceCts?.Dispose();
                _nicDebounceCts = null;
            }
        }
    }
}

using CommunityToolkit.Mvvm.Input;
using JZNB.AOI.InitDB.Models;
using JZNB.AOI.InitDB.Services;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace JZNB.AOI.InitDB.ViewModels
{
    public partial class DatabaseInitViewModel : PageViewModelBase
    {
        private readonly DeployDatabaseService _dbService;

        public DatabaseConnectionSettings DbSettings => Workspace.DbSettings;
        public ObservableCollection<TableInitResult> TableInitResults { get; } = new();

        public DatabaseInitViewModel(DeployWorkspaceState workspace, DeployDatabaseService dbService)
            : base(
                workspace,
                "数据库与安全初始化",
                "配置 MySQL 连接参数，支持非破坏式全量安全建库补表（Base / Job / Log）")
        {
            _dbService = dbService;
        }

        [RelayCommand]
        private async Task TestDbConnectionAsync()
        {
            await Workspace.RunBusyAsync("正在测试 MySQL 连接...", async () =>
            {
                var item = await _dbService.TestConnectionAsync(DbSettings);
                Workspace.AddOrUpdateDiagnostic(item);
                Workspace.StatusMessage = $"[{item.StatusText}] {item.Detail}";
                if (item.Status == DiagnosticStatus.Fail)
                {
                    MessageBox.Show($"{item.Detail}\n\n排查建议：\n{item.Suggestion}",
                        "MySQL 连接失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                else
                {
                    MessageBox.Show($"{item.Detail}\n\n{item.Suggestion}",
                        "MySQL 连接测试", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            });
        }

        [RelayCommand]
        private async Task SafeInitDatabaseAsync()
        {
            await Workspace.RunBusyAsync("正在执行非破坏式安全建库/补表...", async () =>
            {
                var results = await _dbService.SafeInitDatabaseAsync(DbSettings);
                TableInitResults.Clear();
                foreach (var r in results)
                    TableInitResults.Add(r);

                var failed = results.Count(r => !r.Success);
                Workspace.StatusMessage = failed == 0
                    ? $"安全初始化完成：共检查/创建 {results.Count} 项，全部成功（未删除任何旧数据）。"
                    : $"安全初始化结束：{results.Count - failed} 成功，{failed} 失败，请查看下方列表。";

                if (failed == 0)
                {
                    await Workspace.LoadFromDatabaseCoreAsync();
                }
            });
        }

        [RelayCommand]
        private Task LoadFromDatabaseAsync()
            => Workspace.LoadFromDatabaseAsync();
    }
}

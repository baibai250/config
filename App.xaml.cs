using JZNB.AOI.InitDB.Services;
using JZNB.AOI.InitDB.ViewModels;
using JZNB.AOI.InitDB.Views;
using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace JZNB.AOI.InitDB
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            RegisterGlobalExceptionHandlers();
            base.OnStartup(e);

            // Composition Root：统一组装服务层、共享工作区状态、各页面 ViewModel 与主壳窗口
            var dbService = new DeployDatabaseService();
            var diagService = new HardwareDiagnosticService();
            var cameraService = new CameraDiscoveryService();
            var networkService = new NetworkConfigService();

            var workspace = new DeployWorkspaceState(dbService, diagService, networkService);

            var databaseInitVm = new DatabaseInitViewModel(workspace, dbService);
            var commonConfigVm = new CommonConfigViewModel(workspace);
            var deviceCommVm = new DeviceCommViewModel(workspace, diagService);
            var cameraConfigVm = new CameraConfigViewModel(workspace, cameraService);
            var networkConfigVm = new NetworkConfigViewModel(workspace, networkService);
            var diagnosticsVm = new DiagnosticsViewModel(workspace, dbService, diagService, cameraService);

            var mainVm = new MainViewModel(
                workspace,
                databaseInitVm,
                commonConfigVm,
                deviceCommVm,
                cameraConfigVm,
                networkConfigVm,
                diagnosticsVm);

            var mainWindow = new MainWindow(mainVm);
            MainWindow = mainWindow;
            mainWindow.Show();
        }

        private void RegisterGlobalExceptionHandlers()
        {
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        }

        private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            CrashLogService.WriteCrash("DispatcherUnhandledException", e.Exception);
            e.Handled = true;
            MessageBox.Show(
                $"界面线程发生未处理异常，程序已拦截防止闪退：\n\n{e.Exception.Message}\n\n详细堆栈已写入：\n{CrashLogService.CrashLogPath}",
                "异常拦截",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }

        private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var ex = e.ExceptionObject as Exception;
            CrashLogService.WriteCrash($"AppDomain.UnhandledException (IsTerminating={e.IsTerminating})", ex);
            if (ex != null)
            {
                try
                {
                    MessageBox.Show(
                        $"程序发生严重异常：\n\n{ex.Message}\n\n详细堆栈已写入：\n{CrashLogService.CrashLogPath}",
                        "严重异常",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
                catch { }
            }
        }

        private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            CrashLogService.WriteCrash("TaskScheduler.UnobservedTaskException", e.Exception);
            e.SetObserved();
        }
    }
}

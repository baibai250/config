using JZNB.AOI.InitDB.ViewModels;
using System;
using System.Windows;
using System.Windows.Controls;

namespace JZNB.AOI.InitDB.Views
{
    /// <summary>
    /// AOI 机台初始化配置与故障诊断主壳窗口
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel;

        public MainWindow(MainViewModel viewModel)
        {
            InitializeComponent();
            _viewModel = viewModel;
            DataContext = _viewModel;
            Loaded += OnWindowLoaded;
            Closed += OnWindowClosed;
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnWindowLoaded;
            _ = _viewModel.TryAutoLoadFromDatabaseAsync();
        }

        private void OnWindowClosed(object? sender, EventArgs e)
        {
            Closed -= OnWindowClosed;
            _viewModel.Dispose();
        }

        private void LogBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (sender is TextBox tb)
            {
                tb.CaretIndex = tb.Text.Length;
                tb.ScrollToEnd();
            }
        }
    }
}

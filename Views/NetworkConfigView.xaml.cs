using System.Windows.Controls;

namespace JZNB.AOI.InitDB.Views
{
    public partial class NetworkConfigView : UserControl
    {
        public NetworkConfigView()
        {
            InitializeComponent();
        }

        private void AdapterGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (AdapterGrid.SelectedItem != null)
            {
                AdapterGrid.ScrollIntoView(AdapterGrid.SelectedItem);
            }
        }
    }
}

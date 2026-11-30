using System.Windows;
using System.Windows.Controls;
using KeyRemap.ViewModels;

namespace KeyRemap.Views
{
    public partial class KeyboardManagerPage : Page
    {
        public KeyboardManagerPage()
        {
            InitializeComponent();
            this.DataContext = AppState.Instance;
        }

        private void RemapKey_Click(object sender, RoutedEventArgs e)
        {
            var dialog = RemapDialog.ForNewLayout();
            dialog.Owner = Window.GetWindow(this);
            dialog.ShowDialog();
        }

        private void LayoutSettings_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new LayoutManagerDialog
            {
                Owner = Window.GetWindow(this)
            };
            dialog.ShowDialog();
        }
    }
}

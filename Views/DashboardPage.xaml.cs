using System.Windows;
using System.Windows.Controls;
using KeyRemap.ViewModels;

namespace KeyRemap.Views
{
    public partial class DashboardPage : Page
    {
        public DashboardPage()
        {
            InitializeComponent();
            this.DataContext = AppState.Instance;
        }

        private void KeyboardManagerCard_Click(object sender, RoutedEventArgs e)
        {
            if (Application.Current.MainWindow is MainWindow mainWindow)
            {
                mainWindow.NavigateToKeyboardManager();
            }
        }

        private void MouseScrollCard_Click(object sender, RoutedEventArgs e)
        {
            if (Application.Current.MainWindow is MainWindow mainWindow)
            {
                mainWindow.NavigateToMouseScroll();
            }
        }

        private void ToggleSwitch_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
        }
    }
}

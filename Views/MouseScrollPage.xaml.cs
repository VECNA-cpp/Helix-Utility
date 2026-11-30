using System.Windows.Controls;
using KeyRemap.ViewModels;

namespace KeyRemap.Views
{
    public partial class MouseScrollPage : Page
    {
        public MouseScrollPage()
        {
            InitializeComponent();
            this.DataContext = AppState.Instance;
        }
    }
}

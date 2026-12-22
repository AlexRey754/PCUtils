using System.Windows.Controls;

namespace PCUtils.App;

public partial class SystemView : UserControl
{
    public SystemView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (DataContext is SystemViewModel viewModel)
            {
                await viewModel.EnsureLoadedAsync();
            }
        };
    }
}

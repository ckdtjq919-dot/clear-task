using System.Windows.Controls;

namespace ClearTask.App.Controls;

public partial class ProcessWorkspace : UserControl
{
    public ProcessWorkspace()
    {
        InitializeComponent();
    }

    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }
}

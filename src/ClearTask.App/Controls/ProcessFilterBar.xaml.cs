using System.Windows.Controls;

namespace ClearTask.App.Controls;

public partial class ProcessFilterBar : UserControl
{
    public ProcessFilterBar()
    {
        InitializeComponent();
    }

    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }
}

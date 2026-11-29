using System.Windows.Automation;
using System.Windows.Controls;

namespace Guardian.UI;

public partial class OptimizerView : UserControl
{
    public OptimizerView() => InitializeComponent();

    private void ChangeSection(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(sender, e.Source) && DataContext is OptimizerViewModel model &&
            sender is TabControl { SelectedItem: TabItem item })
            model.SetSection(AutomationProperties.GetAutomationId(item));
    }
}

using System.Windows;
using System.Windows.Controls;

namespace WorldExplorer.Views;

/// <summary>
/// The Story Flags tab of Executable Tuning (DataContext: StoryFlagsModel). Everything is edited in the model; this only passes the
/// "Use quest01 to quest20" button on to it.
/// </summary>
public partial class StoryFlagsView : UserControl
{
    public StoryFlagsView()
    {
        InitializeComponent();
    }

    private void UseDefaults_Click(object sender, RoutedEventArgs e)
    {
        (DataContext as StoryFlagsModel)?.UseDefaultNames();
        namesBox.Focus();
    }
}

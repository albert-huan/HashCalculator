using System.Windows.Controls;

namespace HashCalculator
{
    public partial class FileExtensionFilterCtrl : UserControl
    {
        internal FileExtensionFilterCtrl(FileExtensionFilter model)
        {
            this.DataContext = model;
            this.InitializeComponent();
        }
    }
}

using System.Windows;

namespace MihomoManager.Views
{
    public partial class ConfirmDialog : Window
    {
        public ConfirmDialog(string title, string message, string detail = null, string confirmText = "确认执行", bool isInfoOnly = false)
        {
            InitializeComponent();
            TitleText.Text = title;
            MessageText.Text = message;
            ConfirmBtn.Content = confirmText;

            if (!string.IsNullOrWhiteSpace(detail))
            {
                DetailBox.Visibility = Visibility.Visible;
                DetailText.Text = detail;
            }

            if (isInfoOnly)
            {
                CancelBtn.Visibility = Visibility.Collapsed;
                ConfirmBtn.Content = "知道了";
            }
        }

        private void ConfirmBtn_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }

        private void CancelBtn_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        public static bool ShowConfirm(Window owner, string title, string message, string detail = null, string confirmText = "确认执行")
        {
            var dlg = new ConfirmDialog(title, message, detail, confirmText, false)
            {
                Owner = owner
            };
            return dlg.ShowDialog() == true;
        }

        public static void ShowInfo(Window owner, string title, string message, string detail = null)
        {
            var dlg = new ConfirmDialog(title, message, detail, "知道了", true)
            {
                Owner = owner
            };
            dlg.ShowDialog();
        }
    }
}

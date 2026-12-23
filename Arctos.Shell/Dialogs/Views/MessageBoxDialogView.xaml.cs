using System.Drawing;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Arctos.Wpf.Controls;
using Screen = System.Windows.Forms.Screen;

namespace Arctos.Shell.Dialogs
{
    public partial class MessageBoxDialogView : MetroWindow
    {
        public MessageBoxDialogView()
        {
            InitializeComponent();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            var referenceWindow = Owner ?? this;
            var workArea = Screen.FromHandle(new WindowInteropHelper(referenceWindow).Handle).WorkingArea;
            var dpi = VisualTreeHelper.GetDpi(referenceWindow);
            MaxWidth = workArea.Width / dpi.DpiScaleX;
            MaxHeight = workArea.Height / dpi.DpiScaleY;
            MinWidth = Math.Min(MinWidth, MaxWidth);

            var icon = (DataContext as MessageBoxDialogVM)?.MessageImage switch
            {
                MessageBoxImage.Information => SystemIcons.Information,
                MessageBoxImage.Warning => SystemIcons.Warning,
                MessageBoxImage.Error => SystemIcons.Error,
                MessageBoxImage.Question => SystemIcons.Question,
                _ => null
            };
            if (icon is not null)
            {
                MessageIcon.Source = Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                MessageIcon.Visibility = Visibility.Visible;
            }
        }
    }
}

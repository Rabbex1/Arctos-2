namespace Arctos.Wpf.Dialogs
{
    internal static class FileDialogPresentation
    {
        public static bool Show(Microsoft.Win32.FileDialog dialog, bool restoreDirectory)
        {
            // Preserve the current directory on both acceptance and cancellation.
            var originalDirectory = restoreDirectory ? Environment.CurrentDirectory : null;
            try
            {
                return dialog.ShowDialog() == true;
            }
            finally
            {
                if (originalDirectory != null && Environment.CurrentDirectory != originalDirectory)
                    Environment.CurrentDirectory = originalDirectory;
            }
        }
    }
}

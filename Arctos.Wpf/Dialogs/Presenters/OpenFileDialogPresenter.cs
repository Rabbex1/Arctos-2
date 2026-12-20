using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace Arctos.Wpf.Dialogs
{
    public class OpenFileDialogPresenter : IDialogPresenter<OpenFileDialogVM>
    {
        public void Show(OpenFileDialogVM vm)
        {
            var dlg = new OpenFileDialog
            {
                Multiselect = vm.MultiSelect,
                ReadOnlyChecked = vm.ReadOnlyChecked,
                ShowReadOnly = vm.ShowReadOnly,
                Filter = vm.Filter ?? string.Empty,
                InitialDirectory = vm.InitialDirectory ?? string.Empty,
                Title = vm.Title ?? string.Empty,
                ValidateNames = vm.ValidateNames
            };

            if (!string.IsNullOrEmpty(vm.FileName))
                dlg.FileName = vm.FileName;

            vm.RaiseDialogOpening();
            vm.Result = FileDialogPresentation.Show(dlg, vm.RestoreDirectory);

            vm.MultiSelect = dlg.Multiselect;
            vm.ReadOnlyChecked = dlg.ReadOnlyChecked;
            vm.ShowReadOnly = dlg.ShowReadOnly;
            vm.FileName = dlg.FileName;
            vm.FileNames = dlg.FileNames;
            vm.Filter = dlg.Filter;
            vm.InitialDirectory = dlg.InitialDirectory;
            vm.SafeFileName = dlg.SafeFileName;
            vm.SafeFileNames = dlg.SafeFileNames;
            vm.Title = dlg.Title;
            vm.ValidateNames = dlg.ValidateNames;

            vm.RaiseDialogClosing(new CloseDialogArgs { Result = vm.Result ? DialogResult.Ok : DialogResult.Cancel });
        }
    }
}

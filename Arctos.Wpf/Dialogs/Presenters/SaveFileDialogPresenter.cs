using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace Arctos.Wpf.Dialogs
{
    public class SaveFileDialogPresenter : IDialogPresenter<SaveFileDialogVM>
    {
        public void Show(SaveFileDialogVM vm)
        {
            var dlg = new SaveFileDialog
            {
                AddExtension = vm.AddExtension,
                CheckFileExists = vm.CheckFileExists,
                CheckPathExists = vm.CheckPathExists,
                Filter = vm.Filter ?? string.Empty,
                FilterIndex = vm.FilterIndex,
                InitialDirectory = vm.InitialDirectory ?? string.Empty,
                OverwritePrompt = vm.OverwritePrompt,
                Title = vm.Title ?? string.Empty,
                ValidateNames = vm.ValidateNames
            };

            if (!string.IsNullOrEmpty(vm.FileName))
                dlg.FileName = vm.FileName;

            vm.RaiseDialogOpening();
            vm.Result = FileDialogPresentation.Show(dlg, vm.RestoreDirectory);

            vm.AddExtension = dlg.AddExtension;
            vm.CheckFileExists = dlg.CheckFileExists;
            vm.CheckPathExists = dlg.CheckPathExists;
            vm.FileName = dlg.FileName;
            vm.Filter = dlg.Filter;
            vm.FilterIndex = dlg.FilterIndex;
            vm.InitialDirectory = dlg.InitialDirectory;
            vm.OverwritePrompt = dlg.OverwritePrompt;
            vm.Title = dlg.Title;
            vm.ValidateNames = dlg.ValidateNames;

            vm.RaiseDialogClosing(new CloseDialogArgs { Result = vm.Result ? DialogResult.Ok : DialogResult.Cancel });
        }
    }
}

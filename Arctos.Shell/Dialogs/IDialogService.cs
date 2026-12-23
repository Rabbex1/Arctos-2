using System;
using System.Collections.ObjectModel;
using System.Windows;
using Arctos.Wpf.Dialogs;

namespace Arctos.Shell.Dialogs
{
    public interface IDialogService
    {
        public ObservableCollection<IDialogBaseVM> Dialogs { get; }
        public bool Show(IDialogBaseVM dialog);
        public DialogResult ShowMessageBox(string text, string caption, MessageBoxButton buttons, MessageBoxImage icon);
        public DialogResult ShowMessageBox(IMessageBoxVM content, string caption, MessageBoxButton buttons, MessageBoxImage icon);
    }
}

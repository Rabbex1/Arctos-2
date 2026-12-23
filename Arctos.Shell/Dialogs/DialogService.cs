using Arctos.Wpf.Dialogs;
using System;
using Arctos.Wpf.Helpers;
using System.Collections.ObjectModel;
using System.Windows;

namespace Arctos.Shell.Dialogs
{
    public class DialogService : IDialogService
    {
        public ObservableCollection<IDialogBaseVM> Dialogs { get; } = [];

        public bool Show(IDialogBaseVM dialog)
        {
            if (dialog is ICommonDialogVM common)
                return common.Show(Dialogs);
            Dialogs.Add(dialog);
            return true;
        }

        public DialogResult ShowMessageBox(string text, string caption, MessageBoxButton buttons, MessageBoxImage icon)
        {
            return ShowMessageBoxCore(text ?? string.Empty, caption, buttons, icon);
        }

        public DialogResult ShowMessageBox(IMessageBoxVM content, string caption, MessageBoxButton buttons, MessageBoxImage icon)
        {
            ArgumentNullException.ThrowIfNull(content);
            return ShowMessageBoxCore(content, caption, buttons, icon);
        }

        private DialogResult ShowMessageBoxCore(object content, string caption, MessageBoxButton buttons, MessageBoxImage icon)
        {
            var result = DialogResult.Close;
            UiHelper.Thread(() =>
            {
                var dialog = new MessageBoxDialogVM(content, caption, buttons, icon);
                var opened = false;
                dialog.DialogOpening += (_, _) => opened = true;
                dialog.DialogClosing += (_, args) => result = args.Result;

                try
                {
                    Show(dialog);
                    if (!opened)
                        throw new InvalidOperationException("The message box requires a window bound to the dialog collection and the Arctos Shell dialog resources.");
                }
                finally
                {
                    Dialogs.Remove(dialog);
                }
            });
            return result;
        }
    }
}

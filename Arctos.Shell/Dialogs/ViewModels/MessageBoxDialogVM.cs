using System.Windows;
using System.Windows.Input;
using Arctos.Wpf.Dialogs;

namespace Arctos.Shell.Dialogs
{
    public sealed class MessageBoxDialogVM : DialogVM
    {
        private readonly MessageBoxButton _buttonSet;

        public object Content { get; }
        public MessageBoxImage MessageImage { get; }
        public bool IsPlainText => Content is string;
        public bool CanClose => _buttonSet != MessageBoxButton.YesNo;
        public IReadOnlyList<ButtonDefinition> Buttons { get; }

        internal MessageBoxDialogVM(object content, string caption, MessageBoxButton buttons, MessageBoxImage icon)
        {
            Content = content;
            Caption = caption ?? string.Empty;
            MessageImage = icon;
            IsModal = true;
            _buttonSet = buttons;

            Buttons = buttons switch
            {
                MessageBoxButton.OK =>
                    [new("OK", OkCommand, IsDefault: true, IsCancel: true)],
                MessageBoxButton.OKCancel =>
                    [new("OK", OkCommand, IsDefault: true),
                     new("Cancel", CancelCommand, IsCancel: true)],
                MessageBoxButton.YesNo =>
                    [new("Yes", YesCommand, IsDefault: true),
                     new("No", NoCommand)],
                MessageBoxButton.YesNoCancel =>
                    [new("Yes", YesCommand, IsDefault: true),
                     new("No", NoCommand),
                     new("Cancel", CancelCommand, IsCancel: true)],
                _ => throw new ArgumentOutOfRangeException(nameof(buttons))
            };
        }

        public override void RequestClose()
        {
            switch (_buttonSet)
            {
                case MessageBoxButton.OK:
                    OnOk();
                    break;
                case MessageBoxButton.OKCancel:
                case MessageBoxButton.YesNoCancel:
                    OnCancel();
                    break;
            }
        }

        public sealed record ButtonDefinition(
            string Label,
            ICommand Command,
            bool IsDefault = false,
            bool IsCancel = false);
    }
}

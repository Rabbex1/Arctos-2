using CommunityToolkit.Mvvm.ComponentModel;

namespace Arctos.Shell.Logging
{
    public sealed class LogSession : ObservableObject
    {
        public string Id { get; }
        public string DisplayName { get; }
        public DateTimeOffset OpenedAt { get; }
        public ILogStore Store { get; }

        private ILogViewContext _context;
        public ILogViewContext Context
        {
            get => _context;
            internal set => SetProperty(ref _context, value);
        }

        private DateTimeOffset? _closedAt;
        public DateTimeOffset? ClosedAt
        {
            get => _closedAt;
            internal set
            {
                if (SetProperty(ref _closedAt, value))
                    OnPropertyChanged(nameof(Label));
            }
        }

        internal string Caption { get; }
        public string Label => ClosedAt is { } closed
            ? $"{Caption} · Closed {closed.ToLocalTime():HH:mm}"
            : Caption;

        internal LogSession(string id, string displayName, DateTimeOffset openedAt,
            ILogStore store, ILogViewContext context, string caption)
        {
            Id = id;
            DisplayName = displayName;
            OpenedAt = openedAt;
            Store = store;
            _context = context;
            Caption = caption;
        }
    }
}

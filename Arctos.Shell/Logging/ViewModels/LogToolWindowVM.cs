using System.ComponentModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Data;
using Arctos.Shell.Toolbar;
using Arctos.Shell.ToolWindows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Arctos.Shell.Logging
{
    public partial class LogToolWindowVM : ToolWindowVM
    {
        //--------------------------------------------------------------------------------------------------------------------------------------
        #region Fields

        private readonly ILogSessionRegistry _sessions;
        private string _selectedSessionId = string.Empty;
        private ILogViewContext _subscribedContext;
        private readonly Dictionary<LogLevel, ToolbarButtonVM> _levelButtons = [];

        #endregion Fields

        //--------------------------------------------------------------------------------------------------------------------------------------
        #region Properties

        public CompositeCollection SessionChoices { get; }

        // The empty key selects follow mode. Registered sessions always have nonempty IDs.
        public string SelectedSessionId
        {
            get => _selectedSessionId;
            set
            {
                if (value == null || value == _selectedSessionId)
                    return;

                var session = value.Length == 0 ? _sessions.ActiveSession : _sessions.Sessions.First(s => s.Id == value);
                _selectedSessionId = value;
                DisplaySession(session);
                RaisePropertyChanged();
            }
        }

        public LogSession VisibleSession { get; private set; }

        public ILogStore LogStore => VisibleSession.Store;

        public ICollectionView LogsView { get; private set; }

        public ILogViewContext CurrentContext => _subscribedContext;

        public bool HasFieldFilters => !string.IsNullOrWhiteSpace(CurrentContext.ScopeFilter) ||
                                       !string.IsNullOrWhiteSpace(CurrentContext.EventFilter) ||
                                       !string.IsNullOrWhiteSpace(CurrentContext.CategoryFilter);

        [ObservableProperty]
        private LogEntry? _selectedEntry;

        #endregion Properties

        //--------------------------------------------------------------------------------------------------------------------------------------
        #region Constructor

        public LogToolWindowVM(ILogStore logStore, ILogViewService logViewService, ILogSessionRegistry? sessions = null)
            : base("Log")
        {
            _sessions = sessions ?? new LogSessionRegistry(logStore, logViewService);
            VisibleSession = _sessions.ActiveSession;
            _subscribedContext = VisibleSession.Context;
            SessionChoices =
            [
                new { Id = string.Empty, Label = "Follow active tab" },
                new CollectionContainer { Collection = _sessions.Sessions }
            ];

            ToolBar = new ToolbarVM(null);
            AddLevelButton(LogLevel.Trace, value => CurrentContext.ShowTrace = value);
            AddLevelButton(LogLevel.Debug, value => CurrentContext.ShowDebug = value);
            AddLevelButton(LogLevel.Information, value => CurrentContext.ShowInformation = value);
            AddLevelButton(LogLevel.Warning, value => CurrentContext.ShowWarning = value);
            AddLevelButton(LogLevel.Error, value => CurrentContext.ShowError = value);
            AddLevelButton(LogLevel.Critical, value => CurrentContext.ShowCritical = value);

            LogsView = CreateLogsView();
            _sessions.PropertyChanged += RegistryPropertyChanged;
            ((INotifyCollectionChanged)_sessions.Sessions).CollectionChanged += SessionsChanged;
            VisibleSession.PropertyChanged += SessionPropertyChanged;
            _subscribedContext.PropertyChanged += CurrentContextPropertyChanged;
        }

        #endregion Constructor

        //--------------------------------------------------------------------------------------------------------------------------------------
        #region Commands

        [RelayCommand]
        private void Clear()
        {
            SelectedEntry = null;
            LogStore.Clear();
        }

        [RelayCommand]
        private void CopySelected()
        {
            if (SelectedEntry == null || !LogsView.Contains(SelectedEntry))
                return;

            Clipboard.SetText(FormatEntry(SelectedEntry));
        }

        [RelayCommand]
        private void CopyVisible()
        {
            var visibleEntries = LogsView
                .Cast<LogEntry>()
                .Select(FormatEntry)
                .ToList();

            if (visibleEntries.Count == 0)
                return;

            Clipboard.SetText(string.Join(Environment.NewLine, visibleEntries));
        }

        #endregion Commands

        //--------------------------------------------------------------------------------------------------------------------------------------
        #region Methods

        private void AddLevelButton(LogLevel level, Action<bool> setVisible)
        {
            var button = new ToolbarButtonVM(ToolBar)
            {
                DisplayName = level.ToString(),
                ToolTip = $"Show {level} entries",
                Icon = level == LogLevel.Information ? "ArctosShell:LogInfoIcon" : $"ArctosShell:Log{level}Icon",
                IsCheckable = true,
                IsChecked = IsLevelVisible(level)
            };
            button.OnExecute = () => setVisible(button.IsChecked);
            _levelButtons.Add(level, button);
            ToolBar!.AddChild(button);
        }

        private bool FilterEntry(object obj)
        {
            if (obj is not LogEntry entry)
                return false;

            if (!IsLevelVisible(entry.Level))
                return false;

            if (!string.IsNullOrWhiteSpace(CurrentContext.ScopeFilter) &&
                !ContainsIgnoreCase(entry.Scope, CurrentContext.ScopeFilter))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(CurrentContext.CategoryFilter) &&
                !ContainsIgnoreCase(entry.Category, CurrentContext.CategoryFilter))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(CurrentContext.EventFilter) &&
                !ContainsIgnoreCase(entry.Event, CurrentContext.EventFilter))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(CurrentContext.TextFilter) &&
                !MatchesTextFilter(entry, CurrentContext.TextFilter))
            {
                return false;
            }

            return true;
        }

        private bool IsLevelVisible(LogLevel level)
        {
            return level switch
            {
                LogLevel.Trace => CurrentContext.ShowTrace,
                LogLevel.Debug => CurrentContext.ShowDebug,
                LogLevel.Information => CurrentContext.ShowInformation,
                LogLevel.Warning => CurrentContext.ShowWarning,
                LogLevel.Error => CurrentContext.ShowError,
                LogLevel.Critical => CurrentContext.ShowCritical,
                _ => true
            };
        }

        private static bool MatchesTextFilter(LogEntry entry, string textFilter)
        {
            return ContainsIgnoreCase(entry.Message, textFilter) ||
                   ContainsIgnoreCase(entry.Category, textFilter) ||
                   ContainsIgnoreCase(entry.Event, textFilter) ||
                   ContainsIgnoreCase(entry.Scope, textFilter) ||
                   ContainsIgnoreCase(entry.Details, textFilter) ||
                   ContainsIgnoreCase(entry.ExceptionText, textFilter);
        }

        private static bool ContainsIgnoreCase(string? text, string filter)
        {
            return !string.IsNullOrWhiteSpace(text) &&
                   text.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void CurrentContextPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            RefreshContext();
        }

        private void RefreshContext()
        {
            foreach (var (level, button) in _levelButtons)
                button.IsChecked = IsLevelVisible(level);

            LogsView.Refresh();
            RaisePropertyChanged(nameof(CurrentContext));
            RaisePropertyChanged(nameof(HasFieldFilters));
        }

        private static string FormatEntry(LogEntry entry)
        {
            var builder = new StringBuilder();
            builder.Append(entry.Timestamp.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture));
            builder.Append(" [");
            builder.Append(entry.Level);
            builder.Append("] ");

            if (!string.IsNullOrWhiteSpace(entry.Scope))
            {
                builder.Append(entry.Scope);
                builder.Append(" | ");
            }

            builder.Append(entry.Event);
            builder.Append(" | ");
            builder.Append(entry.Category);
            builder.Append(": ");
            builder.Append(entry.Message);

            var detailsText = entry.DetailsText;
            if (detailsText.Length > 0)
            {
                builder.AppendLine();
                builder.Append(detailsText);
            }

            return builder.ToString();
        }

        private ListCollectionView CreateLogsView()
        {
            return new ListCollectionView(LogStore.Entries) { Filter = FilterEntry };
        }

        private void RegistryPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ILogSessionRegistry.ActiveSession) && SelectedSessionId.Length == 0)
                DisplaySession(_sessions.ActiveSession);
        }

        private void SessionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems?.Contains(VisibleSession) == true)
                SelectedSessionId = string.Empty;
        }

        private void DisplaySession(LogSession session)
        {
            if (ReferenceEquals(VisibleSession, session))
                return;

            SelectedEntry = null;
            VisibleSession.PropertyChanged -= SessionPropertyChanged;
            _subscribedContext.PropertyChanged -= CurrentContextPropertyChanged;
            ((ListCollectionView)LogsView).DetachFromSourceCollection();

            VisibleSession = session;
            VisibleSession.PropertyChanged += SessionPropertyChanged;
            _subscribedContext = session.Context;
            _subscribedContext.PropertyChanged += CurrentContextPropertyChanged;
            LogsView = CreateLogsView();
            RaisePropertyChanged(nameof(VisibleSession));
            RaisePropertyChanged(nameof(LogStore));
            RaisePropertyChanged(nameof(LogsView));
            RefreshContext();
        }

        private void SessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(LogSession.Context))
                return;

            _subscribedContext.PropertyChanged -= CurrentContextPropertyChanged;
            _subscribedContext = VisibleSession.Context;
            _subscribedContext.PropertyChanged += CurrentContextPropertyChanged;
            RefreshContext();
        }

        #endregion Methods
    }
}

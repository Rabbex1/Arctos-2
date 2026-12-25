using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Arctos.Shell.Logging
{
    public sealed class LogSessionRegistry : ObservableObject, ILogSessionRegistry
    {
        public const string ApplicationId = "application";
        private readonly ObservableCollection<LogSession> _sessions = [];
        private LogSession _activeSession;

        public ReadOnlyObservableCollection<LogSession> Sessions { get; }
        public LogSession ApplicationSession { get; }

        public LogSession ActiveSession
        {
            get => _activeSession;
            private set => SetProperty(ref _activeSession, value);
        }

        public LogSessionRegistry(ILogStore applicationStore, ILogViewService viewService)
        {
            ApplicationSession = new LogSession(ApplicationId, "Application", DateTimeOffset.Now,
                applicationStore, viewService.CurrentContext, "Application");
            _activeSession = ApplicationSession;
            _sessions.Add(ApplicationSession);
            Sessions = new ReadOnlyObservableCollection<LogSession>(_sessions);

            // Existing hosts can still change the application log's view through ILogViewService.
            viewService.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(ILogViewService.CurrentContext))
                    ApplicationSession.Context = viewService.CurrentContext;
            };
        }

        public LogSession Register(string id, string displayName, DateTimeOffset openedAt,
            ILogStore? store = null, ILogViewContext? context = null)
        {
            Application.Current?.Dispatcher.VerifyAccess();
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
            if (_sessions.Any(s => s.Id == id))
                throw new ArgumentException("This log session ID is already registered.", nameof(id));
            if (store != null && _sessions.Any(s => ReferenceEquals(s.Store.Entries, store.Entries)))
                throw new ArgumentException("Each session requires its own log store.", nameof(store));
            if (context != null && _sessions.Any(s => ReferenceEquals(s.Context, context)))
                throw new ArgumentException("Each session requires its own view context.", nameof(context));

            var caption = $"{displayName} · {openedAt.ToLocalTime():HH:mm}";
            // A closed run still owns its original caption when the same device reopens.
            if (_sessions.Any(s => s.Caption == caption))
                caption += $" · {id}";

            var session = new LogSession(id, displayName, openedAt, store ?? new LogStore(),
                context ?? new LogViewContext(), caption);
            _sessions.Insert(1, session);
            return session;
        }

        public void SetActiveSession(string? id)
        {
            Application.Current?.Dispatcher.VerifyAccess();
            ActiveSession = _sessions.FirstOrDefault(s => s.Id == id && s.ClosedAt == null) ?? ApplicationSession;
        }

        public void Close(string id, DateTimeOffset closedAt)
        {
            Application.Current?.Dispatcher.VerifyAccess();
            var session = GetRequiredHostSession(id);
            session.ClosedAt ??= closedAt;
            if (ActiveSession == session)
                ActiveSession = ApplicationSession;
        }

        public LogSession Reopen(string id)
        {
            Application.Current?.Dispatcher.VerifyAccess();
            var session = GetRequiredHostSession(id);
            session.ClosedAt = null;
            return session;
        }

        public bool Remove(string id)
        {
            Application.Current?.Dispatcher.VerifyAccess();
            var session = GetHostSession(id);
            if (session == null)
                return false;

            if (ActiveSession == session)
                ActiveSession = ApplicationSession;
            return _sessions.Remove(session);
        }

        private LogSession GetRequiredHostSession(string id)
        {
            return GetHostSession(id) ?? throw new KeyNotFoundException($"Unknown log session '{id}'.");
        }

        private LogSession? GetHostSession(string id)
        {
            if (id == ApplicationId)
                throw new ArgumentException("The application log is permanent.", nameof(id));

            return _sessions.FirstOrDefault(s => s.Id == id);
        }
    }
}

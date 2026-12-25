using System.Collections.ObjectModel;
using System.ComponentModel;

namespace Arctos.Shell.Logging
{
    /// <summary>
    /// Manage sessions on the WPF UI thread. Writers retain their own session's store.
    /// </summary>
    public interface ILogSessionRegistry : INotifyPropertyChanged
    {
        ReadOnlyObservableCollection<LogSession> Sessions { get; }
        LogSession ApplicationSession { get; }
        LogSession ActiveSession { get; }

        /// <summary>Supply a unique ID for each run and a store and context independent of the document.</summary>
        LogSession Register(string id, string displayName, DateTimeOffset openedAt,
            ILogStore? store = null, ILogViewContext? context = null);

        /// <summary>Pass null for a tab without a log.</summary>
        void SetActiveSession(string? id);

        /// <summary>Retain the session for viewing after its host has closed.</summary>
        void Close(string id, DateTimeOffset closedAt);

        /// <summary>Reopen a retained session in place. Activation is a separate host decision.</summary>
        LogSession Reopen(string id);

        bool Remove(string id);
    }
}

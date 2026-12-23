using System.Windows;
using Microsoft.Xaml.Behaviors;
using Arctos.Wpf.Controls;
using Arctos.Wpf.Utilities;
using System.ComponentModel;
using System.Configuration;
using System.Diagnostics;

namespace Arctos.Wpf.Behaviors
{
    public class WindowLayoutBehaviour : Behavior<MetroWindow>
    {
        private readonly IWindowLayoutSettings _layoutSettings;
        private WindowState _startupState;
        private WindowLayout? _closingLayout;

        public WindowLayoutBehaviour() : this(new WindowLayoutSettings()) { }

        internal WindowLayoutBehaviour(IWindowLayoutSettings layoutSettings)
        {
            _layoutSettings = layoutSettings;
        }

        protected override void OnAttached()
        {
            base.OnAttached();
            var window = AssociatedObject;
            window.Closing += OnClosing;
            window.Closed += OnClosed;

            if (window.IsInitialized)
                ApplyStartupBounds();
            else
                window.Initialized += OnInitialized;

            if (window.IsLoaded)
                window.WindowState = _startupState;
            else
                window.Loaded += OnLoaded;
        }

        protected override void OnDetaching()
        {
            var window = AssociatedObject;
            window.Initialized -= OnInitialized;
            window.Loaded -= OnLoaded;
            window.Closing -= OnClosing;
            window.Closed -= OnClosed;
            _closingLayout = null;
            base.OnDetaching();
        }

        private void OnInitialized(object? sender, EventArgs e)
        {
            AssociatedObject.Initialized -= OnInitialized;
            ApplyStartupBounds();
        }

        private void ApplyStartupBounds()
        {
            var layout = ReadLayout();
            _startupState = layout?.State ?? WindowState.Normal;
            var bounds = GetStartupBounds(layout);
            var window = AssociatedObject;
            window.WindowState = WindowState.Normal;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = bounds.Left;
            window.Top = bounds.Top;
            window.Width = bounds.Width;
            window.Height = bounds.Height;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            var window = AssociatedObject;
            window.Loaded -= OnLoaded;
            // Apply maximization after WPF has placed the normal window on the saved monitor.
            window.WindowState = _startupState;
        }

        private WindowLayout? ReadLayout()
        {
            try { return _layoutSettings.Layout; }
            catch (ConfigurationErrorsException error)
            {
                Trace.TraceWarning($"Could not read the window layout. {error.Message}");
                return null;
            }
        }

        private static Rect GetStartupBounds(WindowLayout? layout)
        {
            if (layout is { Width: > 0, Height: > 0 } &&
                double.IsFinite(layout.Left) && double.IsFinite(layout.Top) &&
                double.IsFinite(layout.Width) && double.IsFinite(layout.Height))
            {
                var savedBounds = new Rect(layout.Left, layout.Top, layout.Width, layout.Height);
                var desktop = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                    SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
                if (desktop.IntersectsWith(savedBounds))
                    return savedBounds;
            }

            var workArea = SystemParameters.WorkArea;
            return new Rect(workArea.Left + workArea.Width * 0.1, workArea.Top + workArea.Height * 0.1,
                workArea.Width * 0.8, workArea.Height * 0.8);
        }

        private void OnClosing(object? sender, CancelEventArgs e)
        {
            var window = AssociatedObject;
            var bounds = window.RestoreBounds;
            _closingLayout = bounds.IsEmpty ? null : new WindowLayout
            {
                Left = bounds.Left,
                Top = bounds.Top,
                Width = bounds.Width,
                Height = bounds.Height,
                State = window.WindowState
            };
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            if (_closingLayout is not { } layout)
                return;

            try
            {
                _layoutSettings.Layout = layout;
                _layoutSettings.Save();
            }
            catch (ConfigurationErrorsException error)
            {
                Trace.TraceWarning($"Could not save the window layout. {error.Message}");
            }
        }
    }
}

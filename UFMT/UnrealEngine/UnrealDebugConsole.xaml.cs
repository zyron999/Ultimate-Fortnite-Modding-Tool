using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace UFMT.UnrealEngine
{
    public sealed partial class UnrealDebugConsole : Window
    {
        private const int MaxPendingLines = 10000;
        private const int MaxVisibleLines = 10000;
        private const int MaxVisibleChunks = 1000;
        private const int MaxLinesPerRefresh = 400;
        private const int LinesPerChunk = 20;

        private readonly ObservableCollection<LogChunk> _chunks = new();
        private readonly Queue<string> _pendingLines = new();
        private readonly object _pendingLock = new();
        private readonly DispatcherQueueTimer _timer;
        private bool _closed;
        private int _skippedLines;
        private int _visibleLines;
        private bool _scrollScheduled;

        // Each chunk renders up to 20 lines in one element
        private sealed class LogChunk
        {
            internal string Text { get; }
            internal int LineCount { get; }

            internal LogChunk(string text, int lineCount)
            {
                Text = text;
                LineCount = lineCount;
            }

            public override string ToString() => Text;
        }

        public UnrealDebugConsole()
        {
            InitializeComponent();
            Output.ItemsSource = _chunks;

            if (Microsoft.UI.Windowing.AppWindowTitleBar.IsCustomizationSupported())
            {
                var titleBar = this.AppWindow.TitleBar;
                titleBar.BackgroundColor = Colors.Black;
                titleBar.ForegroundColor = Colors.White;
                titleBar.InactiveBackgroundColor = Colors.Black;
                titleBar.InactiveForegroundColor = Colors.Gray;
                titleBar.ButtonBackgroundColor = Colors.Black;
                titleBar.ButtonForegroundColor = Colors.White;
                titleBar.ButtonInactiveBackgroundColor = Colors.Black;
                titleBar.ButtonInactiveForegroundColor = Colors.Gray;
                titleBar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(255, 45, 45, 45);
                titleBar.ButtonHoverForegroundColor = Colors.White;
                titleBar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(255, 65, 65, 65);
                titleBar.ButtonPressedForegroundColor = Colors.White;
            }

            this.AppWindow.Resize(new Windows.Graphics.SizeInt32(1000, 600));

            _timer = this.DispatcherQueue.CreateTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(150);
            _timer.IsRepeating = true;
            _timer.Tick += (_, _) => FlushLines();

            this.Closed += (_, _) =>
            {
                _timer.Stop();

                lock (_pendingLock)
                {
                    _closed = true;
                    _pendingLines.Clear();
                }
            };

            _timer.Start();
        }

        private void Output_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (!args.InRecycleQueue &&
                args.Item is LogChunk chunk &&
                args.ItemContainer.ContentTemplateRoot is TextBlock textBlock)
            {
                textBlock.Text = chunk.Text;
            }
        }

        internal void AddLine(string line)
        {
            lock (_pendingLock)
            {
                if (_closed)
                    return;

                if (_pendingLines.Count >= MaxPendingLines)
                {
                    _pendingLines.Dequeue();
                    _skippedLines++;
                }

                _pendingLines.Enqueue(line);
            }
        }

        private void FlushLines()
        {
            var lines = new List<string>(MaxLinesPerRefresh + 1);

            lock (_pendingLock)
            {
                if (_closed)
                    return;

                if (_skippedLines > 0)
                {
                    lines.Add($"[Live view skipped {_skippedLines} older lines; see the full log file.]");
                    _skippedLines = 0;
                }

                for (int i = 0; i < MaxLinesPerRefresh && _pendingLines.Count > 0; i++)
                    lines.Add(_pendingLines.Dequeue());
            }

            if (lines.Count == 0)
                return;

            for (int i = 0; i < lines.Count; i += LinesPerChunk)
            {
                int count = Math.Min(LinesPerChunk, lines.Count - i);
                var chunk = new LogChunk(string.Join("\n", lines.GetRange(i, count)), count);

                while (_chunks.Count > 0 &&
                       (_visibleLines + count > MaxVisibleLines ||
                        _chunks.Count >= MaxVisibleChunks))
                {
                    _visibleLines -= _chunks[0].LineCount;
                    _chunks.RemoveAt(0);
                }

                _chunks.Add(chunk);
                _visibleLines += count;
            }

            if (!_scrollScheduled)
            {
                _scrollScheduled = true;

                if (!this.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
                {
                    _scrollScheduled = false;

                    if (!_closed && _chunks.Count > 0)
                        Output.ScrollIntoView(_chunks[_chunks.Count - 1]);
                }))
                {
                    _scrollScheduled = false;
                }
            }
        }
    }
}

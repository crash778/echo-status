using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace DiscordLyricsStatus
{
    public sealed class LyricEvent
    {
        public LyricLine Previous { get; set; }
        public LyricLine Current { get; set; }
        public LyricLine Next { get; set; }
        public int Index { get; set; }
        public int Total { get; set; }
    }

    /// <summary>
    /// Agenda a exibicao de cada verso no instante exato da musica, com suporte a restart em seeks.
    /// </summary>
    public sealed class LyricScheduler
    {
        private readonly List<LyricLine> _lyrics;
        private readonly Action<LyricEvent> _onLineChange;
        private readonly int _offsetMs;
        private readonly object _lock = new object();
        private CancellationTokenSource _cts;

        public LyricScheduler(List<LyricLine> lyrics, Action<LyricEvent> onLineChange, int offsetMs = 0)
        {
            _lyrics = lyrics ?? new List<LyricLine>();
            _onLineChange = onLineChange;
            _offsetMs = offsetMs;
        }

        private LyricEvent BuildEvent(int idx)
        {
            return new LyricEvent
            {
                Previous = idx > 0 ? _lyrics[idx - 1] : null,
                Current = _lyrics[idx],
                Next = idx + 1 < _lyrics.Count ? _lyrics[idx + 1] : null,
                Index = idx,
                Total = _lyrics.Count
            };
        }

        public void Start(long progressMs)
        {
            CancellationToken token;
            lock (_lock)
            {
                StopInternal();
                _cts = new CancellationTokenSource();
                token = _cts.Token;
            }

            long startUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            int lastPassedIdx = -1;
            int futureCount = 0;

            for (int i = 0; i < _lyrics.Count; i++)
            {
                long effectiveTime = Math.Max(0, _lyrics[i].TimeMs + _offsetMs);
                if (effectiveTime <= progressMs)
                {
                    lastPassedIdx = i;
                }
                else
                {
                    futureCount++;
                }
            }

            if (lastPassedIdx >= 0)
            {
                int capturedIdx = lastPassedIdx;
                Task.Run(delegate
                {
                    if (!token.IsCancellationRequested)
                    {
                        _onLineChange(BuildEvent(capturedIdx));
                    }
                });
            }
            else if (_lyrics.Count > 0 && futureCount > 0)
            {
                ConsoleUi.Log("Aguardando o primeiro verso da letra...");
            }

            int startNextIdx = lastPassedIdx + 1;
            if (startNextIdx < _lyrics.Count)
            {
                ScheduleSequential(startNextIdx, progressMs, startUtcMs, token);
            }
        }

        private void ScheduleSequential(int firstIdx, long baseProgressMs, long startUtcMs, CancellationToken token)
        {
            Task.Run(async delegate
            {
                try
                {
                    for (int i = firstIdx; i < _lyrics.Count && !token.IsCancellationRequested; i++)
                    {
                        long effectiveTime = Math.Max(0, _lyrics[i].TimeMs + _offsetMs);
                        long targetDelay = effectiveTime - baseProgressMs;
                        long elapsedSinceStart = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - startUtcMs;
                        long remaining = targetDelay - elapsedSinceStart;

                        while (remaining > 0 && !token.IsCancellationRequested)
                        {
                            int step = (int)Math.Min(remaining, 3600000);
                            await Task.Delay(step, token);
                            elapsedSinceStart = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - startUtcMs;
                            remaining = targetDelay - elapsedSinceStart;
                        }

                        if (token.IsCancellationRequested) break;
                        _onLineChange(BuildEvent(i));
                    }
                }
                catch (TaskCanceledException)
                {
                }
                catch (Exception ex)
                {
                    ConsoleUi.Log("Erro no agendador: " + ex.Message);
                }
            });
        }

        public void Restart(long newProgressMs)
        {
            ConsoleUi.Log(string.Format("Ressincronizando letra em {0:F1}s", newProgressMs / 1000.0));
            Start(newProgressMs);
        }

        public void Stop()
        {
            lock (_lock)
            {
                StopInternal();
            }
        }

        private void StopInternal()
        {
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch { }
                try { _cts.Dispose(); } catch { }
                _cts = null;
            }
        }
    }
}

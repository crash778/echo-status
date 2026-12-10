import { useCallback, useEffect, useState } from 'react'
import { BarChart3, Clock, Disc3, Gamepad2, Headphones, Mic2, RefreshCw, Sparkles, Trash2, Trophy } from 'lucide-react'
import { api } from '@/lib/api'
import { formatListeningDuration } from '@/lib/formatDuration'
import { useEcho } from '@/context/EchoContext'
import type { PlayHistoryItem, WrappedArtistItem, WrappedGameItem } from '@/types/echo'

export function WrappedPage() {
  const { lang, notify, refreshState } = useEcho()
  const isEn = lang === 'en'

  const [loading, setLoading] = useState(true)
  const [totalPlays, setTotalPlays] = useState(0)
  const [uniqueTracks, setUniqueTracks] = useState(0)
  const [uniqueArtists, setUniqueArtists] = useState(0)
  const [totalListeningMs, setTotalListeningMs] = useState(0)
  const [totalGameMs, setTotalGameMs] = useState(0)
  const [topTracks, setTopTracks] = useState<PlayHistoryItem[]>([])
  const [topArtists, setTopArtists] = useState<WrappedArtistItem[]>([])
  const [topGames, setTopGames] = useState<WrappedGameItem[]>([])

  const loadWrapped = useCallback(async () => {
    setLoading(true)
    try {
      const res = await api.getPlayHistory()
      if (res.ok && res.data.ok) {
        setTotalPlays(res.data.totalPlays || 0)
        setUniqueTracks(res.data.totalUniqueTracks || 0)
        setUniqueArtists(res.data.totalUniqueArtists || 0)
        setTotalListeningMs(res.data.totalListeningMs || 0)
        setTotalGameMs(res.data.totalGameMs || 0)
        setTopTracks(res.data.topTracks || res.data.items || [])
        setTopArtists(res.data.topArtists || [])
        setTopGames(res.data.topGames || [])
      }
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => {
    void loadWrapped()
    const id = window.setInterval(() => void loadWrapped(), 15000)
    return () => window.clearInterval(id)
  }, [loadWrapped])

  const maxTrackScore = Math.max(
    1,
    ...topTracks.map((t) => ((t.listenedMs || 0) > 0 ? t.listenedMs || 0 : t.count)),
  )
  const maxArtistScore = Math.max(
    1,
    ...topArtists.map((a) => (a.listenedMs > 0 ? a.listenedMs : a.count)),
  )
  const maxGameScore = Math.max(1, ...topGames.map((g) => g.playedMs))

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <div className="flex items-center gap-2">
            <Sparkles size={18} className="texto-neon" />
            <h1 className="text-lg font-bold text-white">Echo Wrapped</h1>
          </div>
          <p className="mt-1 text-xs text-neutral-400">
            {isEn
              ? 'Personal stats built from your real listening sessions, favorite artists, and detected games.'
              : 'Seu resumo pessoal calculado em tempo real: horas ouvindo música, top artistas, faixas e jogos.'}
          </p>
        </div>

        <div className="flex items-center gap-2">
          <button
            type="button"
            onClick={async () => {
              const r = await api.removePlayHistoryTrack('', true)
              if (r.ok) {
                notify(
                  isEn
                    ? `Cleaned ${r.data.removedCount || 0} video/non-music entries.`
                    : `${r.data.removedCount || 0} vídeo(s)/não-música removidos do Wrapped.`,
                  'ok',
                )
                await loadWrapped()
                await refreshState()
              }
            }}
            className="flex items-center gap-1.5 rounded-xl border border-red-500/25 bg-red-500/10 px-3 py-1.5 text-xs font-medium text-red-200 hover:bg-red-500/20"
          >
            <Trash2 size={13} />
            <span>{isEn ? 'Clean Videos' : 'Limpar Vídeos'}</span>
          </button>
          <button
            type="button"
            onClick={() => void loadWrapped()}
            className="flex items-center gap-1.5 rounded-xl border border-white/10 bg-white/5 px-3 py-1.5 text-xs font-medium text-neutral-200 hover:bg-white/10"
          >
            <RefreshCw size={13} className={loading ? 'animate-spin' : ''} />
            <span>{isEn ? 'Refresh' : 'Atualizar'}</span>
          </button>
        </div>
      </div>

      {/* Resumo Principal */}
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <div className="echo-card rounded-2xl p-4 space-y-1">
          <div className="flex items-center gap-1.5 text-[11px] uppercase tracking-wider text-neutral-500">
            <Clock size={12} className="texto-neon" />
            <span>{isEn ? 'Time Listening' : 'Tempo Ouvindo'}</span>
          </div>
          <div className="font-mono-geist text-2xl font-bold text-white">
            {formatListeningDuration(totalListeningMs, isEn)}
          </div>
          <div className="text-[11px] text-neutral-500">
            {totalPlays.toLocaleString()} {isEn ? 'total plays' : 'reproduções totais'}
          </div>
        </div>

        <div className="echo-card rounded-2xl p-4 space-y-1">
          <div className="flex items-center gap-1.5 text-[11px] uppercase tracking-wider text-neutral-500">
            <Disc3 size={12} className="text-emerald-400" />
            <span>{isEn ? 'Unique Tracks' : 'Músicas Únicas'}</span>
          </div>
          <div className="font-mono-geist text-2xl font-bold text-emerald-300">
            {uniqueTracks.toLocaleString()}
          </div>
          <div className="text-[11px] text-neutral-500">
            {topTracks[0]
              ? `#1: ${topTracks[0].trackName || topTracks[0].trackId}`
              : isEn ? 'Waiting for music...' : 'Toque uma música'}
          </div>
        </div>

        <div className="echo-card rounded-2xl p-4 space-y-1">
          <div className="flex items-center gap-1.5 text-[11px] uppercase tracking-wider text-neutral-500">
            <Mic2 size={12} className="text-sky-400" />
            <span>{isEn ? 'Top Artist' : 'Artista #1'}</span>
          </div>
          <div className="truncate text-lg font-bold text-sky-300">
            {topArtists[0]?.artistName || '—'}
          </div>
          <div className="text-[11px] text-neutral-500">
            {uniqueArtists} {isEn ? 'artists tracked' : 'artistas registrados'}
          </div>
        </div>

        <div className="echo-card rounded-2xl p-4 space-y-1">
          <div className="flex items-center gap-1.5 text-[11px] uppercase tracking-wider text-neutral-500">
            <Gamepad2 size={12} className="text-amber-400" />
            <span>{isEn ? 'Time in Games' : 'Tempo em Jogos'}</span>
          </div>
          <div className="font-mono-geist text-2xl font-bold text-amber-300">
            {formatListeningDuration(totalGameMs, isEn)}
          </div>
          <div className="text-[11px] text-neutral-500 truncate">
            {topGames[0]
              ? `#1: ${topGames[0].gameName}`
              : isEn ? 'Detected automatically' : 'Detectado automaticamente'}
          </div>
        </div>
      </div>

      {/* Rankings Lado a Lado */}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
        {/* Top Musicas */}
        <section className="echo-card rounded-2xl p-5 space-y-3">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 text-xs font-semibold text-white">
              <Headphones size={15} className="texto-neon" />
              <span>{isEn ? 'Most Played Tracks' : 'Músicas Mais Ouvidas'}</span>
            </div>
            <span className="font-mono-geist text-[10px] text-neutral-500">
              Top {topTracks.length}
            </span>
          </div>

          {topTracks.length === 0 ? (
            <div className="rounded-xl border border-dashed border-white/10 p-6 text-center text-xs text-neutral-500">
              {isEn
                ? 'Play tracks in Spotify/YouTube/Browser while EchoStatus runs to build your ranking.'
                : 'Ouça músicas no Spotify/navegador com o EchoStatus aberto para preencher seu ranking.'}
            </div>
          ) : (
            <div className="space-y-2.5 max-h-[360px] overflow-y-auto pr-1">
              {topTracks.map((tr, idx) => {
                const score = (tr.listenedMs || 0) > 0 ? tr.listenedMs || 0 : tr.count
                const pct = Math.max(6, Math.round((score / maxTrackScore) * 100))
                return (
                  <div key={tr.trackId} className="group rounded-xl border border-white/10 bg-black/50 p-3 space-y-1.5">
                    <div className="flex items-center justify-between gap-2 text-xs">
                      <div className="flex items-center gap-2 min-w-0">
                        <span className="flex h-5 w-5 shrink-0 items-center justify-center rounded-md bg-white/10 font-mono-geist text-[10px] font-bold text-white">
                          {idx + 1}
                        </span>
                        <div className="min-w-0">
                          <div className="truncate font-semibold text-white">
                            {tr.trackName || tr.trackId}
                          </div>
                          {tr.artistName && (
                            <div className="truncate text-[10px] text-neutral-400">{tr.artistName}</div>
                          )}
                        </div>
                      </div>
                      <div className="flex items-center gap-2 shrink-0">
                        <div className="text-right font-mono-geist text-[11px]">
                          <div className="font-bold text-emerald-300">
                            {(tr.listenedMs || 0) > 0
                              ? formatListeningDuration(tr.listenedMs || 0, isEn)
                              : `${tr.count}x`}
                          </div>
                          <div className="text-[10px] text-neutral-500">{tr.count}x</div>
                        </div>
                        <button
                          type="button"
                          title={isEn ? 'Remove item' : 'Remover do Wrapped'}
                          onClick={async () => {
                            const r = await api.removePlayHistoryTrack(tr.trackId)
                            if (r.ok) {
                              notify(isEn ? 'Removed from Wrapped.' : 'Removido do Echo Wrapped.', 'ok')
                              await loadWrapped()
                              await refreshState()
                            }
                          }}
                          className="opacity-55 group-hover:opacity-100 rounded-lg p-1 text-neutral-400 hover:bg-red-500/15 hover:text-red-300 transition-opacity"
                        >
                          <Trash2 size={13} />
                        </button>
                      </div>
                    </div>
                    <div className="h-1.5 w-full overflow-hidden rounded-full bg-white/10">
                      <div className="h-full bg-emerald-500/80" style={{ width: `${pct}%` }} />
                    </div>
                  </div>
                )
              })}
            </div>
          )}
        </section>

        {/* Top Artistas + Top Jogos */}
        <div className="space-y-4">
          <section className="echo-card rounded-2xl p-5 space-y-3">
            <div className="flex items-center gap-2 text-xs font-semibold text-white">
              <Trophy size={15} className="text-sky-400" />
              <span>{isEn ? 'Top Artists' : 'Artistas Mais Ouvidos'}</span>
            </div>

            {topArtists.length === 0 ? (
              <div className="rounded-xl border border-dashed border-white/10 p-5 text-center text-xs text-neutral-500">
                {isEn ? 'No artist listening stats recorded yet.' : 'Nenhum artista registrado ainda.'}
              </div>
            ) : (
              <div className="space-y-2 max-h-48 overflow-y-auto pr-1">
                {topArtists.map((a, idx) => {
                  const score = a.listenedMs > 0 ? a.listenedMs : a.count
                  const pct = Math.max(8, Math.round((score / maxArtistScore) * 100))
                  return (
                    <div key={a.artistName} className="group space-y-1">
                      <div className="flex items-center justify-between gap-2 text-xs">
                        <span className="truncate font-medium text-white">
                          <span className="mr-2 font-mono-geist text-[10px] text-neutral-500">#{idx + 1}</span>
                          {a.artistName}
                        </span>
                        <div className="flex items-center gap-1.5 shrink-0">
                          <span className="font-mono-geist text-[11px] text-sky-300">
                            {a.listenedMs > 0 ? formatListeningDuration(a.listenedMs, isEn) : `${a.count}x`} · {a.count}x
                          </span>
                          <button
                            type="button"
                            title={isEn ? 'Remove artist/channel from Wrapped' : 'Remover artista/canal do Wrapped'}
                            onClick={async () => {
                              const r = await api.removePlayHistoryArtist(a.artistName)
                              if (r.ok) {
                                notify(
                                  isEn ? `Removed ${a.artistName} from Wrapped.` : `${a.artistName} removido do Echo Wrapped.`,
                                  'ok',
                                )
                                await loadWrapped()
                                await refreshState()
                              }
                            }}
                            className="opacity-55 group-hover:opacity-100 rounded-md p-1 text-neutral-400 hover:bg-red-500/15 hover:text-red-300 transition-opacity"
                          >
                            <Trash2 size={12} />
                          </button>
                        </div>
                      </div>
                      <div className="h-1.5 w-full overflow-hidden rounded-full bg-white/10">
                        <div className="h-full bg-sky-500/80" style={{ width: `${pct}%` }} />
                      </div>
                    </div>
                  )
                })}
              </div>
            )}
          </section>

          <section className="echo-card rounded-2xl p-5 space-y-3">
            <div className="flex items-center gap-2 text-xs font-semibold text-white">
              <BarChart3 size={15} className="text-amber-400" />
              <span>{isEn ? 'Top Detected Games' : 'Jogos Registrados'}</span>
            </div>

            {topGames.length === 0 ? (
              <div className="rounded-xl border border-dashed border-white/10 p-5 text-center text-xs text-neutral-500">
                {isEn ? 'Open any supported game with EchoStatus active.' : 'Quando um jogo for detectado, o tempo aparece aqui.'}
              </div>
            ) : (
              <div className="space-y-2 max-h-44 overflow-y-auto pr-1">
                {topGames.map((g, idx) => {
                  const pct = Math.max(8, Math.round((g.playedMs / maxGameScore) * 100))
                  return (
                    <div key={g.gameName} className="space-y-1">
                      <div className="flex items-center justify-between text-xs">
                        <span className="truncate font-medium text-white">
                          <span className="mr-2 font-mono-geist text-[10px] text-neutral-500">#{idx + 1}</span>
                          {g.gameName}
                        </span>
                        <span className="shrink-0 font-mono-geist text-[11px] text-amber-300">
                          {formatListeningDuration(g.playedMs, isEn)}
                        </span>
                      </div>
                      <div className="h-1.5 w-full overflow-hidden rounded-full bg-white/10">
                        <div className="h-full bg-amber-500/80" style={{ width: `${pct}%` }} />
                      </div>
                    </div>
                  )
                })}
              </div>
            )}
          </section>
        </div>
      </div>
    </div>
  )
}

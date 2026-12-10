import { api } from '@/lib/api'
import { type Lang, loadSavedLang } from '@/lib/i18n'
import {
  getSoundVolume,
  isSoundMuted,
  loadCustomSounds,
  replaceCustomSounds,
  setSoundMuted,
  setSoundVolume,
  type SoundPadItem,
} from '@/lib/soundboard'
import {
  loadKeywordAlertsConfig,
  saveKeywordAlertsConfig,
  type KeywordAlertsConfig,
} from '@/lib/keywordAlerts'
import type { EchoState, HotkeyConfig, RpcConfig, ThemeConfig } from '@/types/echo'

export interface CloudSyncBundle {
  v: 1
  lang: Lang
  theme: ThemeConfig
  hotkeys: HotkeyConfig
  autoPrune30Days?: boolean
  soundboard: {
    volume: number
    muted: boolean
    custom: SoundPadItem[]
  }
  chatPrefs?: {
    roomCode: string
    relayBaseUrl: string
    nickname: string
    shareNowPlaying: boolean
  }
  rpcConfig?: RpcConfig
  keywordAlerts?: KeywordAlertsConfig
}

function normalizeTheme(cfg: ThemeConfig): ThemeConfig {
  return {
    PresetName: String(cfg.PresetName || ''),
    AccentHex: String(cfg.AccentHex || ''),
    SecondaryHex: String(cfg.SecondaryHex || ''),
    BackgroundHex: String(cfg.BackgroundHex || ''),
    TextHex: String(cfg.TextHex || ''),
    CaptionHex: String(cfg.CaptionHex || ''),
    RgbMode: Boolean(cfg.RgbMode),
    RgbSpeed: Number(cfg.RgbSpeed ?? 4),
    StealthMode: Boolean(cfg.StealthMode),
    AutoPauseMinutes: Number(cfg.AutoPauseMinutes ?? 0),
    PlayCounterInStatus: Boolean(cfg.PlayCounterInStatus),
    TimezoneInStatus: Boolean(cfg.TimezoneInStatus),
    VisualizerInStatus: Boolean(cfg.VisualizerInStatus),
    AutoTranslateLyrics: Boolean(cfg.AutoTranslateLyrics),
    AutoTranslateChineseOnly: Boolean(cfg.AutoTranslateChineseOnly ?? true),
    AutoTranslateChat: Boolean(cfg.AutoTranslateChat ?? true),
    ChatTranslateLang: cfg.ChatTranslateLang === 'en' ? 'en' : 'pt',
    EcoMode: Boolean(cfg.EcoMode),
    LyricOffsetMs: Number(cfg.LyricOffsetMs ?? 0),
    AutoMuteInCall: Boolean(cfg.AutoMuteInCall ?? true),
    AutoPauseStatusInCall: Boolean(cfg.AutoPauseStatusInCall ?? false),
    CallDuckPercent: Number(cfg.CallDuckPercent ?? 0),
  }
}

function normalizeHotkeys(hk: Partial<HotkeyConfig>): HotkeyConfig {
  return {
    toggleMicMute: String(hk.toggleMicMute || 'Alt+Shift+M'),
    panicKey: String(hk.panicKey ?? 'Alt+Shift+P'),
  }
}

export async function collectCloudSyncBundle(
  state: EchoState,
  lang?: Lang,
): Promise<{ bundle: CloudSyncBundle; json: string }> {
  const [hotkeys, rpcStatus] = await Promise.all([
    window.electronAPI.hotkeys.get(),
    window.electronAPI.rpc?.getStatus() ?? Promise.resolve(null),
  ])
  const custom = loadCustomSounds().map((s) => ({
    id: String(s.id),
    label: String(s.label || ''),
    emoji: String(s.emoji || '🔊'),
    builtin: false,
    customAudioData: String(s.customAudioData || ''),
  }))
  const bundle: CloudSyncBundle = {
    v: 1,
    lang: lang ?? loadSavedLang(),
    theme: normalizeTheme(state.config),
    hotkeys: normalizeHotkeys(hotkeys),
    soundboard: {
      volume: Number(getSoundVolume().toFixed(2)),
      muted: isSoundMuted(),
      custom,
    },
    ...(state.chat
      ? {
          chatPrefs: {
            roomCode: String(state.chat.roomCode || ''),
            relayBaseUrl: String(state.chat.relayBaseUrl || ''),
            nickname: String(state.chat.nickname || ''),
            shareNowPlaying: Boolean(state.chat.shareNowPlaying),
          },
        }
      : {}),
    ...(rpcStatus?.config ? { rpcConfig: rpcStatus.config } : {}),
    keywordAlerts: loadKeywordAlertsConfig(),
  }
  return { bundle, json: JSON.stringify(bundle) }
}

export async function applyCloudSyncBundle(
  bundleJson: string,
  opts: {
    setLang: (lang: Lang) => void
  },
): Promise<{ lang: Lang }> {
  const parsed = JSON.parse(bundleJson) as Partial<CloudSyncBundle>
  if (!parsed || parsed.v !== 1) {
    throw new Error('Formato de backup incompativel.')
  }
  const nextLang: Lang = parsed.lang === 'en' ? 'en' : 'pt'
  opts.setLang(nextLang)

  if (parsed.theme && typeof parsed.theme === 'object') {
    await api.updateConfig(normalizeTheme(parsed.theme))
  }
  if (parsed.hotkeys && typeof parsed.hotkeys === 'object') {
    await window.electronAPI.hotkeys.update(normalizeHotkeys(parsed.hotkeys))
  }
  if (parsed.soundboard && typeof parsed.soundboard === 'object') {
    if (typeof parsed.soundboard.volume === 'number') {
      setSoundVolume(parsed.soundboard.volume)
    }
    if (typeof parsed.soundboard.muted === 'boolean') {
      setSoundMuted(parsed.soundboard.muted)
    }
    if (Array.isArray(parsed.soundboard.custom)) {
      replaceCustomSounds(parsed.soundboard.custom)
    }
  }
  if (parsed.chatPrefs && typeof parsed.chatPrefs === 'object') {
    await api.updateChatConfig({
      roomCode: parsed.chatPrefs.roomCode,
      relayBaseUrl: parsed.chatPrefs.relayBaseUrl,
      nickname: parsed.chatPrefs.nickname,
      shareNowPlaying: parsed.chatPrefs.shareNowPlaying,
    })
  }
  if (parsed.rpcConfig && typeof parsed.rpcConfig === 'object') {
    await window.electronAPI.rpc?.updateConfig(parsed.rpcConfig)
  }
  if (parsed.keywordAlerts && typeof parsed.keywordAlerts === 'object') {
    saveKeywordAlertsConfig(parsed.keywordAlerts)
  }
  return { lang: nextLang }
}

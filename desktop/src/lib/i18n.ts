export type Lang = 'pt' | 'en'

export const STORAGE_LANG_KEY = 'echostatus.lang'

export function loadSavedLang(): Lang {
  try {
    const raw = localStorage.getItem(STORAGE_LANG_KEY)
    return raw === 'en' ? 'en' : 'pt'
  } catch {
    return 'pt'
  }
}

export function saveLang(lang: Lang): void {
  try {
    localStorage.setItem(STORAGE_LANG_KEY, lang)
  } catch {
    // ignore storage failures
  }
}

export interface TranslationTree {
  loading: {
    connecting: string
  }
  login: {
    subtitle: string
    userLabel: string
    userPlaceholder: string
    passLabel: string
    submit: string
    invalidFallback: string
    bridgeError: string
    tipLabel: string
    tipBodyPrefix: string
    tipBodySuffix: string
    minimize: string
    close: string
  }
  routes: Record<string, string>
  sidebar: {
    subtitle: string
    expandMenu: string
    collapseMenu: string
    sections: {
      principal: string
      staff: string
      personalizacao: string
      sistema: string
    }
    openCmd: string
    discordProfiles: string
    manageAccounts: string
    noAccount: string
    waitingProfile: string
  }
  topbar: {
    search: string
    noAccount: string
    paused: string
    syncing: string
    online: string
    disconnected: string
    lockSession: string
    hideToTray: string
    minimize: string
    maximize: string
    closeCompletely: string
  }
  palette: {
    placeholder: string
    empty: string
    closeLabel: string
    groupNav: string
    groupActions: string
    pauseSync: string
    resumeSync: string
    resyncNow: string
    sendToBackground: string
    enableEco: string
    disableEco: string
    openCmd: string
    lockSession: string
  }
  picker: {
    title: string
    subtitle: string
    savedProfileFallback: string
    manageAccounts: string
    close: string
  }
  overview: {
    existingStatusTitle: string
    currentStatusLabel: string
    existingStatusDesc: string
    clearAndStart: string
    noAccountsTitle: string
    noAccountsDesc: string
    addAccount: string
    chooseAccountTitle: string
    chooseAccountDesc: (count: number) => string
    chooseAccountBtn: string
    playsCount: (n: number) => string
    pausedBadge: string
    noTrack: string
    noTrackHint: string
    resume: string
    pause: string
    resync: string
    clearStatus: string
    sendToBackground: string
    liveSyncTitle: string
    viewFullLyrics: string
    syncPaused: string
    waitingVerse: string
    syncedLines: (n: number) => string
    trackWaitMode: string
    discordUpdates: string
    allTimePlays: (n: number) => string
    cpuSaver: string
    cpuSaverHint: string
    enabled: string
    disabled: string
    translatorTitle: string
    autoLabel: string
    originalLabel: string
    autoPauseIn: (time: string) => string
    clickToToggle: string
    recentActivity: string
    noLogsYet: string
  }
  lyrics: {
    title: string
    subtitle: string
    translationBadge: (on: boolean) => string
    resync: string
    offsetTitle: string
    saving: string
    offsetHint: string
    resetOffset: string
    timelineFallback: string
    lineSingular: string
    linePlural: string
    emptyTitle: string
    emptyHint: string
    sourceBadge: (label: string) => string
    customSavedBadge: string
    removeCustomBtn: string
    finderTitle: string
    finderSubtitle: string
    tabSearch: string
    tabCustom: string
    searchTrackLabel: string
    searchTrackPlaceholder: string
    searchArtistLabel: string
    searchArtistPlaceholder: string
    searchBtn: string
    searchingBtn: string
    searchEmptyHint: string
    searchNoResults: string
    syncedTag: string
    autoSyncTag: string
    applyToProfile: string
    applying: string
    customTargetLabel: (track: string) => string
    customNoTrackHint: string
    customLoadCurrent: string
    customPlaceholder: string
    customSaveBtn: string
    customHint: string
    notFoundAlert: {
      assistantBadge: string
      title: string
      message: (track: string) => string
      searchBtn: string
      pasteBtn: string
      closeBtn: string
    }
  }
  chat: {
    title: string
    subtitle: string
    connectedBadge: string
    reconnectingBadge: string
    encryptedBadge: string
    privateRoomBadge: string
    presetsLabel: string
    copyInviteBtn: string
    roomSettingsBtn: string
    roomCodeLabel: string
    roomCodePlaceholder: string
    roomPasswordLabel: string
    roomPasswordPlaceholder: string
    joinRoomBtn: string
    nicknameLabel: string
    nicknamePlaceholder: string
    relayUrlLabel: string
    relayResetBtn: string
    shareTrackLabel: string
    shareTrackDesc: string
    savePrefsBtn: string
    emptyTitle: string
    emptyDesc: string
    sendingAs: (name: string, track?: string) => string
    messagePlaceholder: string
    sendBtn: string
    youTag: string
    translateChipOn: (lang: string) => string
    translateChipOff: string
    translatedOriginalTag: (lang: string) => string
  }
  chatMod: {
    membersBtn: string
    membersTitle: string
    manageBtn: string
    myRoleLabel: string
    roleDono: string
    roleAdm: string
    roleStaff: string
    roleMember: string
    removeRole: string
    roomLockedBanner: string
    mutedBanner: string
    bannedBanner: string
    slowModeBanner: (sec: number) => string
    lockRoom: string
    unlockRoom: string
    clearChat: string
    confirmClear: string
    slowModeLabel: string
    slowOff: string
    watchingTitle: (name: string) => string
    connectingPeer: string
    livePeer: string
    recordFriendBtn: string
    stopRecordFriendBtn: string
    watchBtn: string
    liveShareBadge: string
    mute5m: string
    mute60m: string
    mutePerm: string
    unmute: string
    kick: string
    ban: string
    unban: string
    warn: string
    warnPlaceholder: string
    changeNick: string
    nickPlaceholder: string
    apply: string
    roleLabel: string
    shareMyScreen: string
    stopMyScreen: string
    deleteMessage: string
  }
  screen: {
    title: string
    subtitle: string
    folderLabel: string
    openFolder: string
    refreshSources: string
    allSources: string
    monitorsTab: string
    windowsTab: string
    qualityLabel: string
    fpsLabel: string
    pcAudio: string
    micAudio: string
    startPreview: string
    stopCapture: string
    startRec: string
    stopRec: string
    takePrint: string
    shareInRoom: string
    stopShare: string
    liveInRoomBadge: string
    noPreviewTitle: string
    noPreviewDesc: string
    sourcesTitle: string
    sourcesEmpty: string
    recordingsTitle: string
    recordingsEmpty: string
    openFile: string
    deleteFile: string
  }
  accounts: {
    title: string
    subtitle: string
    addTitle: string
    profileLabel: string
    profilePlaceholder: string
    tokenLabel: string
    tokenPlaceholder: string
    save: string
    savedProfiles: (count: number) => string
    emptyState: string
    activeBadge: string
    noCachedUsername: string
    activate: string
    confirm: string
    removeTooltip: string
  }
  appearance: {
    title: string
    subtitle: string
    galleryTitle: string
    presets: Record<string, { name: string; description: string }>
    hexRgbTitle: string
    accentLabel: string
    glowLabel: string
    rgbTitle: string
    rgbSubtitle: string
    rgbOn: string
    rgbOff: string
    rgbSpeed: string
    applyCustom: string
    extrasTitle: string
    extrasSubtitle: string
    playCounterTitle: string
    playCounterDesc: string
    timezoneTitle: string
    timezoneDesc: string
    visualizerTitle: string
    visualizerDesc: string
    activePill: string
    hiddenPill: string
  }
  settings: {
    title: string
    subtitle: string
    startupTitle: string
    startupDesc: string
    startupOn: string
    startupOff: string
    ecoTitle: string
    ecoDesc: string
    ecoOn: string
    ecoOff: string
    stealthTitle: string
    stealthDesc: string
    stealthOn: string
    stealthOff: string
    chatTranslateTitle: string
    chatTranslateDesc: string
    chatTranslateOn: string
    chatTranslateOff: string
    chatLangLabel: string
    autoPauseTitle: string
    currentLabel: string
    disabled: string
    customPlaceholder: string
    setBtn: string
    cmdTitle: string
    cmdDesc: string
    cmdBtn: string
    sessionTitle: string
    sessionDesc: string
    lockBtn: string
    quitBtn: string
    updateSectionTitle: string
    updateSectionDesc: string
    updateRepoLabel: string
    updateRepoPlaceholder: string
    updateSaveRepoBtn: string
    updateCheckBtn: string
    updateAutoCheckLabel: string
    updateApplyBtn: string
    updateSecurityNote: string
    updatePhaseDisabled: string
    updatePhaseIdle: string
    updatePhaseChecking: string
    updatePhaseUptodate: string
    updatePhaseDownloading: string
    updatePhaseReady: string
    updatePhaseError: string
    updateReadyBanner: (ver: string) => string
    updateRestartShort: string
    syncSectionTitle: string
    syncSectionDesc: string
    syncPrivacyBadge: string
    syncFolderLabel: string
    syncNoFolder: string
    syncPickFolderBtn: string
    syncPasswordLabel: string
    syncPasswordPlaceholderNew: string
    syncPasswordPlaceholderSaved: string
    syncSaveBtn: string
    syncAutoLabel: string
    syncPushBtn: string
    syncPullBtn: string
    syncForgetBtn: string
    syncStatusReady: string
    syncStatusPending: string
    syncRemoteStamp: (dt: string) => string
    syncLocalStamp: (dt: string) => string
    syncNoRemoteFile: string
    callSectionTitle: string
    callSectionDesc: string
    callSoundboardToggle: string
    callStatusPauseToggle: string
    callVolumeLabel: string
    callMuteZero: string
    callActiveBadge: (src: string) => string
    callIdleBadge: string
  }
  logs: {
    title: string
    subtitle: string
    tabChangelog: string
    tabHistory: string
    tabErrors: string
    statsTitle: string
    statsSummary: (plays: number, tracks: number) => string
    emptyHistory: string
    errorsTitle: string
    refresh: string
    clear: string
    emptyErrors: string
  }
  profile: {
    title: string
    subtitle: string
    noActiveTitle: string
    noActiveDesc: string
    goAccounts: string
    modeDiscord: string
    modeCustom: string
    discordModeTitle: string
    discordModeDesc: string
    customModeTitle: string
    customModeDesc: string
    displayNameLabel: string
    displayNamePlaceholder: string
    handleLabel: string
    handlePlaceholder: string
    aboutTitle: string
    bioEmpty: string
    uploadAvatar: string
    uploadBanner: string
    bannerColorLabel: string
    bioLabel: string
    bioPlaceholder: string
    saveProfile: string
    syncDiscord: string
    restoreDiscord: string
    customActiveBadge: string
    discordActiveBadge: string
    connectedBadge: string
    disconnectedBadge: string
    editFromSidebar: string
  }
  help: {
    langPt: string
    langEn: string
    loginUser: string
    loginPass: string
    loginEye: string
    loginSubmit: string
    loginMinimize: string
    loginClose: string
    navOverview: string
    navStatus: string
    navLyrics: string
    navProfile: string
    navChat: string
    navScreen: string
    navMonitor: string
    navAppearance: string
    navRpc: string
    navCloner: string
    navPackage: string
    navAccounts: string
    navSettings: string
    navLogs: string
    sidebarToggle: string
    sidebarOpenCmd: string
    sidebarAccountBtn: string
    sidebarEditProfile: string
    sidebarManageAccounts: string
    topSearch: string
    topStatusPill: string
    topLock: string
    topTray: string
    topMinimize: string
    topMaximize: string
    topClose: string
    ovPauseResume: string
    ovResync: string
    ovClearStatus: string
    ovBackground: string
    ovClearBlocked: string
    ovFullLyrics: string
    ovEcoCard: string
    ovTranslatorCard: string
    lyrTranslatorBtn: string
    lyrResync: string
    lyrOffsetSlider: string
    lyrOffsetStep: string
    lyrRemoveCustom: string
    lyrTabSearch: string
    lyrTabCustom: string
    lyrSearchTitle: string
    lyrSearchArtist: string
    lyrSearchBtn: string
    lyrApplyCandidate: string
    lyrLoadCurrent: string
    lyrCustomTextarea: string
    lyrSaveCustom: string
    notFoundSearch: string
    notFoundPaste: string
    notFoundDismiss: string
    profModeDiscord: string
    profModeCustom: string
    profSyncDiscord: string
    profClearCustom: string
    profUploadAvatar: string
    profUploadBanner: string
    profBannerColor: string
    profDisplayName: string
    profHandle: string
    profBio: string
    profSaveCustom: string
    accNameInput: string
    accTokenInput: string
    accSaveBtn: string
    accActivateBtn: string
    accRemoveBtn: string
    appPresetCard: string
    appAccentHex: string
    appSecondaryHex: string
    appRgbToggle: string
    appRgbSpeed: string
    appSaveColors: string
    appExtraCounter: string
    appExtraTimezone: string
    appExtraVisualizer: string
    setStartup: string
    setEco: string
    setStealth: string
    setChatTranslate: string
    setChatTranslateLang: string
    setAutoPausePreset: string
    setAutoPauseCustom: string
    setOpenCmd: string
    setLock: string
    setQuit: string
    logTabChangelog: string
    logTabHistory: string
    logTabErrors: string
    logRefresh: string
    logClear: string
    chatPresetRoom: string
    chatCopyInvite: string
    chatSettingsToggle: string
    chatRoomInput: string
    chatPasswordInput: string
    chatJoinRoomBtn: string
    chatNicknameInput: string
    chatRelayInput: string
    chatShareTrackBtn: string
    chatSavePrefsBtn: string
    chatMessageInput: string
    chatSendBtn: string
    chatAutoTranslatePill: string
    chatMembersBtn: string
    chatLockBtn: string
    chatSlowMode: string
    chatClearBtn: string
    chatRoleSelect: string
    chatModAction: string
    chatDeleteMsg: string
    screenRefreshSources: string
    screenOpenFolder: string
    screenStartRec: string
    screenStopRec: string
    screenSnapshot: string
    screenShareLive: string
    screenWatchFriend: string
    screenRecFriend: string
    setUpdateRepo: string
    setUpdateCheck: string
    setUpdateAuto: string
    setUpdateApply: string
    setSyncFolder: string
    setSyncSave: string
    setSyncAuto: string
    setSyncPush: string
    setSyncPull: string
    setSyncForget: string
    rpcToggle: string
    rpcRestart: string
    rpcSave: string
    rpcLookupApp: string
    setCallMute: string
    setCallPause: string
    setCallVolume: string
  }
  toasts: {
    accountConnected: (name: string) => string
    accountSelectError: string
    switchedTo: (name: string) => string
    openCmdDone: string
    openCmdFail: string
    syncPaused: string
    syncResumed: string
    resyncDone: string
    statusCleared: string
    statusClearFail: string
    ecoOn: string
    ecoOff: string
    transOn: string
    transOff: string
    offsetSaved: (ms: number) => string
    fillAccountAndToken: string
    accountSaved: (name: string) => string
    tokenInvalid: string
    accountRemoved: (name: string) => string
    accountRemoveError: string
    themeApplied: (label: string) => string
    customColorsApplied: string
    statusFormatUpdated: string
    startupEnabled: string
    startupDisabled: string
    stealthOn: string
    stealthOff: string
    autoPauseOff: string
    autoPauseSet: (mins: number) => string
    timerSaved: string
    configError: string
    logsCleared: string
      profileSaved: string
      profileSynced: string
      profileRestored: string
      profileModeDiscord: string
      profileModeCustom: string
      profileError: string
      lyricsApplied: (source: string, lines: number) => string
      lyricsRemoved: string
      lyricsSearchEmpty: string
      lyricsActionFail: string
      lyricsPasteEmpty: string
      lyricsLoadedToEditor: string
      chatJoined: (room: string) => string
      chatInviteCopied: string
      chatPrefsSaved: string
      chatEmptyMsg: string
      chatSendFail: string
      chatTransOn: string
      chatTransOff: string
      chatTransLangSet: (lang: string) => string
      updateConfigSaved: string
      updateInvalidRepo: string
      updateUpToDate: (ver: string) => string
      updateReady: (ver: string) => string
      updateErrorToast: string
      syncConfigured: string
      syncPushed: string
      syncPulled: string
      syncAutoPulled: string
      syncForgotten: string
      syncMissingFields: string
      rpcSaved: string
      rpcEnabled: string
      rpcDisabled: string
      rpcRestarted: string
      rpcError: string
      callSaved: string
  }
}

export const STRINGS: Record<Lang, TranslationTree> = {
  pt: {
    loading: {
      connecting: 'Conectando ao EchoStatus...',
    },
    login: {
      subtitle: 'Autenticacao obrigatoria para acessar o painel e iniciar a sincronia.',
      userLabel: 'Usuario',
      userPlaceholder: 'Digite seu usuario...',
      passLabel: 'Senha',
      submit: 'Entrar',
      invalidFallback: 'Credenciais invalidas. Tente novamente.',
      bridgeError: 'Falha ao comunicar com o motor local do EchoStatus.',
      tipLabel: 'Dica:',
      tipBodyPrefix: 'o atalho',
      tipBodySuffix: 'abre mais rápido e consome bem menos memória RAM do PC do que este menu visual.',
      minimize: 'Minimizar',
      close: 'Fechar',
    },
    routes: {
      '/': 'Visão Geral',
      '/wrapped': 'Echo Wrapped',
      '/status': 'Painel de Status',
      '/letras': 'Letras & Tradutor',
      '/perfil': 'Meu Perfil',
      '/chat': 'Chat Comunidade',
      '/monitor': 'Monitor de Calls',
      '/staff-logs': 'Logs da Staff',
      '/aparencia': 'Aparência & Temas',
      '/rpc': 'Rich Presence',
      '/clonagem': 'Clonador & Ferramentas',
      '/pacote': 'Analisador ZIP Discord',
      '/contas': 'Contas Discord',
      '/configuracoes': 'Configurações',
      '/logs': 'Changelog & Logs',
      '/dev-lab': 'Dev Lab (Exclusivo DEV)',
    },
    sidebar: {
      subtitle: 'v2.8.0 Desktop',
      expandMenu: 'Expandir menu',
      collapseMenu: 'Recolher menu',
      sections: {
        principal: 'Principal',
        staff: 'Staff & Logs',
        personalizacao: 'Personalização',
        sistema: 'Conta & Sistema',
      },
      openCmd: 'Abrir versão CMD',
      discordProfiles: 'Perfis Discord',
      manageAccounts: 'Gerenciar contas',
      noAccount: 'Nenhuma conta',
      waitingProfile: 'Aguardando perfil',
    },
    topbar: {
      search: 'Buscar...',
      noAccount: 'Sem conta',
      paused: 'Pausado',
      syncing: 'Sincronizando',
      online: 'Online',
      disconnected: 'Desconectado',
      lockSession: 'Bloquear sessão',
      hideToTray: 'Minimizar para bandeja do relógio',
      minimize: 'Minimizar',
      maximize: 'Maximizar',
      closeCompletely: 'Fechar EchoStatus por completo',
    },
    palette: {
      placeholder: 'Buscar páginas ou comandos do EchoStatus...',
      empty: 'Nenhum comando encontrado.',
      closeLabel: 'Fechar busca',
      groupNav: 'Navegação',
      groupActions: 'Ações Rápidas',
      pauseSync: 'Pausar Sincronia',
      resumeSync: 'Retomar Sincronia',
      resyncNow: 'Ressincronizar Letra Atual',
      sendToBackground: 'Enviar para Segundo Plano',
      enableEco: 'Ativar Modo Economia de CPU',
      disableEco: 'Desativar Modo Economia de CPU',
      openCmd: 'Abrir Versão CMD',
      lockSession: 'Bloquear Sessão',
    },
    picker: {
      title: 'Selecionar Conta Discord',
      subtitle: 'Escolha com qual perfil iniciar a sincronia',
      savedProfileFallback: 'Perfil Discord salvo',
      manageAccounts: 'Gerenciar contas',
      close: 'Fechar',
    },
    overview: {
      existingStatusTitle: 'Status próprio detectado no Discord',
      currentStatusLabel: 'Status atual:',
      existingStatusDesc: 'O EchoStatus pausou para não sobrescrever seu status manualmente.',
      clearAndStart: 'Limpar Status e Iniciar',
      noAccountsTitle: 'Nenhuma conta Discord cadastrada',
      noAccountsDesc: 'Adicione seu token em Contas Discord para iniciar a sincronização de letras.',
      addAccount: 'Adicionar conta',
      chooseAccountTitle: 'Escolha uma conta para começar',
      chooseAccountDesc: (c) => `Você tem ${c} contas salvas no cofre.`,
      chooseAccountBtn: 'Escolher conta',
      playsCount: (n) => `${n}x ouvida`,
      pausedBadge: 'Pausado',
      noTrack: 'Nenhuma música tocando no momento',
      noTrackHint: 'Inicie uma faixa no Spotify, navegador ou player do Windows',
      resume: 'Retomar',
      pause: 'Pausar',
      resync: 'Ressincronizar',
      clearStatus: 'Limpar Status',
      sendToBackground: 'Segundo Plano',
      liveSyncTitle: 'Sincronia ao Vivo',
      viewFullLyrics: 'Ver letra completa',
      syncPaused: 'Sincronização pausada',
      waitingVerse: 'Aguardando verso...',
      syncedLines: (n) => `${n} linhas sincronizadas`,
      trackWaitMode: 'Modo faixa / espera',
      discordUpdates: 'Updates Discord',
      allTimePlays: (n) => `Total histórico: ${n} plays`,
      cpuSaver: 'Economia de CPU',
      cpuSaverHint: 'Reduz ciclos em 2º plano',
      enabled: 'Ativado',
      disabled: 'Desativado',
      translatorTitle: 'Tradutor (PT-BR)',
      autoLabel: 'Automático',
      originalLabel: 'Original',
      autoPauseIn: (t) => `Auto-pausa em ${t}`,
      clickToToggle: 'Clique para alternar',
      recentActivity: 'Atividade Recente do Motor',
      noLogsYet: 'Aguardando eventos de reprodução...',
    },
    lyrics: {
      title: 'Letras & Tradutor',
      subtitle: 'Ajuste fino de sincronia em milissegundos e tradução automática para Português.',
      translationBadge: (on) => `Tradução PT: ${on ? 'ON' : 'OFF'}`,
      resync: 'Ressincronizar',
      offsetTitle: 'Atraso / Adiantamento (Offset)',
      saving: '(salvando...)',
      offsetHint: 'Negativo = adianta verso · Positivo = atrasa verso',
      resetOffset: 'Reset 0ms',
      timelineFallback: 'Linha do Tempo da Letra',
      lineSingular: 'linha',
      linePlural: 'linhas',
      emptyTitle: 'Nenhuma letra sincronizada carregada no momento.',
      emptyHint: 'Dê play em uma faixa para visualizar cada verso com horário em tempo real.',
      sourceBadge: (label) => `Fonte: ${label}`,
      customSavedBadge: 'Salva no Perfil',
      removeCustomBtn: 'Remover Letra Salva',
      finderTitle: 'Buscar em Outras Fontes & Letra Manual',
      finderSubtitle: 'Consulta LRCLIB, KuGou, NetEase e Lyrics.ovh ou permite colar a letra para exibir no Discord.',
      tabSearch: 'Buscar Online',
      tabCustom: 'Colar / Editar Letra',
      searchTrackLabel: 'Música',
      searchTrackPlaceholder: 'Nome da faixa...',
      searchArtistLabel: 'Artista',
      searchArtistPlaceholder: 'Nome do artista...',
      searchBtn: 'Buscar em Fontes',
      searchingBtn: 'Buscando...',
      searchEmptyHint: 'Clique em "Buscar em Fontes" para procurar versões .lrc ou texto de outros provedores.',
      searchNoResults: 'Nenhuma letra encontrada com esse termo. Tente simplificar o nome ou cole manualmente na aba ao lado.',
      syncedTag: 'Sincronizada .lrc',
      autoSyncTag: 'Auto-Sync',
      applyToProfile: 'Colocar no Perfil',
      applying: 'Aplicando...',
      customTargetLabel: (track) => `Salvar letra personalizada para: ${track}`,
      customNoTrackHint: 'Dê play na música desejada no player para vincular e exibir esta letra no perfil do Discord.',
      customLoadCurrent: 'Copiar Letra Atual',
      customPlaceholder: 'Cole aqui uma letra .lrc ([00:15.20] Verso) ou texto comum (um verso por linha — o EchoStatus sincroniza automaticamente pela duração da música)...',
      customSaveBtn: 'Colocar Letra no Perfil',
      customHint: 'Aceita formato .lrc com horários ou texto simples (distribuição automática ao longo da faixa). Fica salvo no PC.',
      notFoundAlert: {
        assistantBadge: 'Aviso do EchoStatus',
        title: 'Não encontrei a letra',
        message: (track) =>
          `Não encontrei a letra de "${track}" em nenhuma fonte automática (LRCLIB, KuGou, NetEase e Lyrics.ovh). Você vai ter que achar manualmente e colar ou buscar por outro nome.`,
        searchBtn: 'Buscar Outro Nome',
        pasteBtn: 'Colar Manualmente',
        closeBtn: 'Entendi',
      },
    },
    chat: {
      title: 'Chat da Comunidade',
      subtitle: 'Converse em tempo real com outros usuários e amigos pelo Desktop ou CMD.',
      connectedBadge: 'Online na Sala',
      reconnectingBadge: 'Reconectando...',
      encryptedBadge: 'AES-256 E2E',
      privateRoomBadge: 'Sala Privada',
      presetsLabel: 'Salas:',
      copyInviteBtn: 'Copiar Convite',
      roomSettingsBtn: 'Sala Privada & Ajustes',
      roomCodeLabel: 'Código da Sala',
      roomCodePlaceholder: 'Ex: squad-crash',
      roomPasswordLabel: 'Senha da Sala (opcional)',
      roomPasswordPlaceholder: 'Deixe vazio para aberta ou defina uma senha',
      joinRoomBtn: 'Entrar / Criar Sala',
      nicknameLabel: 'Apelido no Chat (opcional)',
      nicknamePlaceholder: 'Vazio usa seu nome do perfil ativo',
      relayUrlLabel: 'Servidor Relay',
      relayResetBtn: 'Padrão',
      shareTrackLabel: 'Mostrar música tocando',
      shareTrackDesc: 'Anexa discretamente a faixa atual nas suas mensagens para os amigos verem.',
      savePrefsBtn: 'Salvar Ajustes',
      emptyTitle: 'Nenhuma mensagem recente nesta sala ainda.',
      emptyDesc: 'Mande uma mensagem abaixo ou clique em Copiar Convite para chamar amigos usando o EchoStatus Desktop ou CMD!',
      sendingAs: (name, track) =>
        track ? `Enviando como ${name} · ♪ ${track}` : `Enviando como ${name}`,
      messagePlaceholder: 'Digite sua mensagem e aperte Enter...',
      sendBtn: 'Enviar',
      youTag: 'Você',
      translateChipOn: (lang) => `Tradução Chat: ON (${lang.toUpperCase()})`,
      translateChipOff: 'Tradução Chat: OFF',
      translatedOriginalTag: (lang) => `Original (${lang}):`,
    },
    chatMod: {
      membersBtn: 'Membros & Funções',
      membersTitle: 'Membros & Cargos',
      manageBtn: 'Função',
      myRoleLabel: 'Seu cargo:',
      roleDono: 'DONO',
      roleAdm: 'ADM',
      roleStaff: 'STAFF',
      roleMember: 'Membro',
      removeRole: 'Membro (Sem cargo)',
      roomLockedBanner: 'Sala trancada pela administração (apenas Staff, ADM e Dono enviam mensagens).',
      mutedBanner: 'Você está silenciado pela moderação nesta sala.',
      bannedBanner: 'Você foi banido desta sala pelo Dono.',
      slowModeBanner: (sec) => `Modo lento ativo: intervalo de ${sec}s entre mensagens.`,
      lockRoom: 'Trancar Sala',
      unlockRoom: 'Destrancar Sala',
      clearChat: 'Limpar Chat',
      confirmClear: 'Confirmar Limpeza?',
      slowModeLabel: 'Modo Lento:',
      slowOff: 'Desligado',
      watchingTitle: (name) => `Transmissão de ${name}`,
      connectingPeer: 'Conectando WebRTC...',
      livePeer: 'AO VIVO',
      recordFriendBtn: 'Gravar Tela do Amigo',
      stopRecordFriendBtn: 'Parar Gravação',
      watchBtn: 'Assistir / Gravar',
      liveShareBadge: 'TELA AO VIVO',
      mute5m: 'Mutar 5m',
      mute60m: 'Mutar 1h',
      mutePerm: 'Mute Perm',
      unmute: 'Desmutar',
      kick: 'Kick (Expulsar)',
      ban: 'Banir (Dono)',
      unban: 'Desbanir',
      warn: 'Advertir',
      warnPlaceholder: 'Motivo do aviso...',
      changeNick: 'Apelido',
      nickPlaceholder: 'Novo apelido (vazio limpa)',
      apply: 'Aplicar',
      roleLabel: 'Definir Cargo:',
      shareMyScreen: 'Transmitir Tela',
      stopMyScreen: 'Parar Tela',
      deleteMessage: 'Apagar mensagem',
    },
    screen: {
      title: 'Tela & Gravador de Vídeo',
      subtitle: 'Grave telas ou jogos direto no disco ou transmita ao vivo no Chat da Comunidade com gravação liberada.',
      folderLabel: 'Pasta:',
      openFolder: 'Abrir Pasta',
      refreshSources: 'Atualizar Telas',
      allSources: 'Todas',
      monitorsTab: 'Monitores',
      windowsTab: 'Janelas & Jogos',
      qualityLabel: 'Qualidade',
      fpsLabel: 'FPS',
      pcAudio: 'Áudio do PC',
      micAudio: 'Microfone',
      startPreview: 'Capturar Prévia',
      stopCapture: 'Parar Captura',
      startRec: 'Gravar Vídeo',
      stopRec: 'Parar & Salvar',
      takePrint: 'Print PNG',
      shareInRoom: 'Transmitir na Sala',
      stopShare: 'Encerrar Transmissão',
      liveInRoomBadge: 'AO VIVO NO CHAT',
      noPreviewTitle: 'Selecione um monitor ou janela abaixo',
      noPreviewDesc: 'Clique em Gravar Vídeo para salvar MP4/WebM leve direto em Videos\\EchoStatus ou Transmitir na Sala para seus amigos assistirem e gravarem.',
      sourcesTitle: 'Telas & Janelas Detectadas',
      sourcesEmpty: 'Nenhuma fonte de captura encontrada no momento.',
      recordingsTitle: 'Gravações & Prints Salvos',
      recordingsEmpty: 'Nenhuma gravação salva ainda nesta pasta.',
      openFile: 'Assistir',
      deleteFile: 'Excluir',
    },
    accounts: {
      title: 'Contas Discord',
      subtitle: 'Tokens salvos com criptografia Windows DPAPI por usuário no cofre seguro local.',
      addTitle: 'Adicionar Nova Conta',
      profileLabel: 'Nome do perfil',
      profilePlaceholder: 'Ex: Principal',
      tokenLabel: 'Discord User Token',
      tokenPlaceholder: 'Cole o token aqui (validado na API do Discord)',
      save: 'Salvar',
      savedProfiles: (c) => `Perfis Salvos (${c})`,
      emptyState: 'Nenhuma conta cadastrada no cofre ainda. Use o formulário acima para adicionar sua primeira conta.',
      activeBadge: 'Ativa',
      noCachedUsername: 'Sem nome de usuário em cache',
      activate: 'Ativar',
      confirm: 'Confirmar',
      removeTooltip: 'Remover conta',
    },
    appearance: {
      title: 'Aparência & Temas',
      subtitle: 'O visual escolhido sincroniza entre o painel Desktop e a janela CMD clássica.',
      galleryTitle: 'Galeria de Temas',
      presets: {
        obsidian: {
          name: 'Obsidian Dark',
          description: 'Preto puro #000000 estilizado com brilho esmeralda sutil.',
        },
        discord: {
          name: 'Discord Dark',
          description: 'Azul blurple clássico integrado ao tema escuro.',
        },
        spotify: {
          name: 'Spotify Neon',
          description: 'Verde vibrante focado em música ao vivo.',
        },
        cyberpunk: {
          name: 'Cyberpunk',
          description: 'Magenta neon com ciano elétrico de alto contraste.',
        },
        crimson: {
          name: 'Crimson Dark',
          description: 'Carmesim intenso com detalhes âmbar.',
        },
        rgb: {
          name: 'Gamer RGB (Arco-íris)',
          description: 'Ciclo contínuo em espectros neon dinâmicos.',
        },
      },
      hexRgbTitle: 'Cores HEX & Modo RGB',
      accentLabel: 'Destaque Principal',
      glowLabel: 'Brilho / Neon',
      rgbTitle: 'Modo Gamer RGB (Arco-íris)',
      rgbSubtitle: 'Ciclo contínuo no brilho do painel',
      rgbOn: 'Ligado',
      rgbOff: 'Desligado',
      rgbSpeed: 'Velocidade RGB',
      applyCustom: 'Aplicar Cores Personalizadas',
      extrasTitle: 'Extras no Status do Discord',
      extrasSubtitle: 'Personalize os detalhes que aparecem ao lado da letra no seu perfil.',
      playCounterTitle: 'Contador de Reproduções [Nx]',
      playCounterDesc: 'Exibe quantas vezes você ouviu a música atual.',
      timezoneTitle: 'Fuso Horário Local',
      timezoneDesc: 'Anexa seu horário local discreto na frase do status.',
      visualizerTitle: 'Visualizador Animado ♪▂▄▆',
      visualizerDesc: 'Alterna barras musicais dinâmicas a cada verso.',
      activePill: 'Ativo',
      hiddenPill: 'Oculto',
    },
    settings: {
      title: 'Configurações',
      subtitle: 'Preferências de inicialização, desempenho, privacidade e acesso à versão CMD.',
      startupTitle: 'Iniciar com o Windows',
      startupDesc: 'Abre o EchoStatus Desktop direto ao ligar o PC (sem abrir CMD e sem demora).',
      startupOn: 'Ativo',
      startupOff: 'Desligado',
      ecoTitle: 'Economia de CPU',
      ecoDesc: 'Aumenta o intervalo entre leituras SMTC e reduz ciclos gráficos em segundo plano.',
      ecoOn: 'Ativo',
      ecoOff: 'Normal',
      stealthTitle: 'Modo Stealth (2º Plano)',
      stealthDesc: 'Suprime balões e ícone do processo em segundo plano ao iniciar no boot.',
      stealthOn: 'Oculto',
      stealthOff: 'Padrão',
      chatTranslateTitle: 'Tradução Automática no Chat',
      chatTranslateDesc: 'Traduz automaticamente mensagens em outros idiomas no Chat da Comunidade (ligue ou desligue a qualquer momento).',
      chatTranslateOn: 'Ativado',
      chatTranslateOff: 'Desativado',
      chatLangLabel: 'Traduzir mensagens para:',
      autoPauseTitle: 'Temporizador de Auto-Pausa',
      currentLabel: 'Atual:',
      disabled: 'Desativado',
      customPlaceholder: 'Custom (min)',
      setBtn: 'Definir',
      cmdTitle: 'Versão Clássica CMD',
      cmdDesc: 'O executável CMD clássico continua preservado com atalho próprio (EchoStatus CMD) para uso ou envio.',
      cmdBtn: 'Abrir CMD',
      sessionTitle: 'Sessão e Encerramento',
      sessionDesc: 'Bloqueie a tela de login ou encerre o aplicativo limpando o status do Discord na hora.',
      lockBtn: 'Bloquear',
      quitBtn: 'Sair',
      updateSectionTitle: 'Atualizações Automáticas (GitHub Releases)',
      updateSectionDesc: 'Verifica novas versões em segundo plano, confere o SHA-256 oficial e troca o executável ao reiniciar ou fechar.',
      updateRepoLabel: 'Repositório no GitHub (dono/repo)',
      updateRepoPlaceholder: 'ex: seu-usuario/echostatus',
      updateSaveRepoBtn: 'Salvar Repo',
      updateCheckBtn: 'Verificar Agora',
      updateAutoCheckLabel: 'Verificar ao abrir o app',
      updateApplyBtn: 'Aplicar e Reiniciar Agora',
      updateSecurityNote: 'Segurança: exige SHA-256 (asset digest, arquivo .sha256 ou "sha256: ..." nas notas da release) e cria backup .bak antes de substituir.',
      updatePhaseDisabled: 'Sem repositório',
      updatePhaseIdle: 'Aguardando',
      updatePhaseChecking: 'Verificando...',
      updatePhaseUptodate: 'Atualizado',
      updatePhaseDownloading: 'Baixando',
      updatePhaseReady: 'Pronta para instalar',
      updatePhaseError: 'Erro',
      updateReadyBanner: (ver) => `Nova versão v${ver} baixada e verificada (SHA-256 OK). Será aplicada ao fechar.`,
      updateRestartShort: 'Atualizar e Reiniciar',
      syncSectionTitle: 'Sincronização na Nuvem (Pasta Criptografada)',
      syncSectionDesc: 'Salva tema, cores, idioma, letras/atraso, atalhos, Soundboard e prefs do Chat em EchoStatusSync.enc dentro da sua pasta do OneDrive, Google Drive ou Dropbox.',
      syncPrivacyBadge: 'Privacidade garantida: tokens do Discord e cofre de contas NUNCA são sincronizados.',
      syncFolderLabel: 'Pasta sincronizada escolhida',
      syncNoFolder: 'Nenhuma pasta selecionada',
      syncPickFolderBtn: 'Escolher Pasta',
      syncPasswordLabel: 'Senha da nuvem (AES-256-GCM)',
      syncPasswordPlaceholderNew: 'Crie uma senha forte para criptografar...',
      syncPasswordPlaceholderSaved: '•••••••• (salva no Windows DPAPI — digite para trocar)',
      syncSaveBtn: 'Salvar & Ativar',
      syncAutoLabel: 'Sincronização automática',
      syncPushBtn: 'Enviar Agora',
      syncPullBtn: 'Baixar da Pasta',
      syncForgetBtn: 'Desvincular',
      syncStatusReady: 'Configurado (AES-256-GCM)',
      syncStatusPending: 'Desativado',
      syncRemoteStamp: (dt) => `Arquivo na pasta: ${dt}`,
      syncLocalStamp: (dt) => `Último envio local: ${dt}`,
      syncNoRemoteFile: 'Nenhum arquivo EchoStatusSync.enc encontrado ainda nesta pasta.',
      callSectionTitle: 'Auto-Mute em Call (Discord & Chat)',
      callSectionDesc: 'Detecta microfone ativo no Discord Desktop ou call no Chat para silenciar/reduzir o Soundboard e opcionalmente pausar as letras.',
      callSoundboardToggle: 'Silenciar/Reduzir Soundboard em call',
      callStatusPauseToggle: 'Pausar letras no status durante call',
      callVolumeLabel: 'Volume do Soundboard durante call:',
      callMuteZero: '0% (Mudo)',
      callActiveBadge: (src) => `Em call (${src})`,
      callIdleBadge: 'Fora de call',
    },
    logs: {
      title: 'Changelog, Histórico & Logs',
      subtitle: 'Histórico de versões do EchoStatus, ranking de faixas e registro local de erros.',
      tabChangelog: 'Changelog',
      tabHistory: 'Mais Tocadas',
      tabErrors: 'Logs de Erro',
      statsTitle: 'Estatísticas de Reprodução',
      statsSummary: (p, t) => `${p} reproduções em ${t} faixas`,
      emptyHistory: 'Nenhuma reprodução contabilizada ainda.',
      errorsTitle: 'Diagnóstico Local (errors.log)',
      refresh: 'Atualizar',
      clear: 'Limpar',
      emptyErrors: 'Nenhum erro registrado.',
    },
    profile: {
      title: 'Meu Perfil',
      subtitle: 'Alterne entre os dados reais do seu Discord ou um perfil personalizado salvo no dispositivo.',
      noActiveTitle: 'Nenhuma conta ativa selecionada',
      noActiveDesc: 'Selecione ou adicione uma conta em Contas Discord para visualizar e editar o perfil.',
      goAccounts: 'Ir para Contas',
      modeDiscord: 'Discord',
      modeCustom: 'Personalizado',
      discordModeTitle: 'Modo Discord (Sincronizado)',
      discordModeDesc: 'Exibindo automaticamente nome, @usuário, foto, banner e bio direto da sua conta Discord sem alterações locais.',
      customModeTitle: 'Perfil Personalizado (Desktop)',
      customModeDesc: 'Configure nome, foto, banner e bio exclusivos para este dispositivo sem mexer no seu Discord real.',
      displayNameLabel: 'Nome no Desktop',
      displayNamePlaceholder: 'Seu nome exibido no painel...',
      handleLabel: 'Identificador (@)',
      handlePlaceholder: 'seu_handle',
      aboutTitle: 'Sobre mim / Bio',
      bioEmpty: 'Nenhuma bio definida ainda.',
      uploadAvatar: 'Trocar Foto',
      uploadBanner: 'Trocar Banner',
      bannerColorLabel: 'Cor do Banner',
      bioLabel: 'Bio do Perfil',
      bioPlaceholder: 'Escreva algo sobre você...',
      saveProfile: 'Salvar Personalizado',
      syncDiscord: 'Atualizar do Discord',
      restoreDiscord: 'Limpar Personalizado',
      customActiveBadge: 'Personalizado',
      discordActiveBadge: 'Discord',
      connectedBadge: 'Online',
      disconnectedBadge: 'Offline',
      editFromSidebar: 'Meu Perfil',
    },
    help: {
      langPt: 'Alterna toda a interface e menus do Desktop para Português (BR).',
      langEn: 'Switches the entire Desktop interface and menus to English (EN).',
      loginUser: 'Informe o usuário autorizado para desbloquear o EchoStatus.',
      loginPass: 'Digite a senha de acesso do painel (mesma autenticação protegida por hash).',
      loginEye: 'Mostra ou oculta os caracteres digitados na senha.',
      loginSubmit: 'Valida suas credenciais e inicia o painel do EchoStatus.',
      loginMinimize: 'Minimiza a janela de login para a barra de tarefas.',
      loginClose: 'Encerra completamente o aplicativo antes mesmo de entrar.',
      navOverview: 'Painel principal com música tocando agora, letras ao vivo e atividade do motor.',
      navStatus: 'Telemetria em tempo real de CPU, RAM, serviços Discord, Rich Presence e estatísticas de uso.',
      navLyrics: 'Mostra a letra completa sincronizada em .lrc, tradutor PT e ajuste de atraso/adiantamento.',
      navProfile: 'Sistema de perfil completo com alternância entre Discord real e Personalizado local (foto, banner e bio).',
      navChat: 'Chat em tempo real criptografado (AES-256) para conversar com outros usuários do EchoStatus no Desktop e CMD.',
      navScreen: 'Grave telas/jogos em disco ou transmita ao vivo P2P para amigos no Chat sem bloqueio de região.',
      navMonitor: 'Monitore em tempo real quem entra, sai ou muta em calls no EchoStatus e no Discord Gateway.',
      navAppearance: 'Troque temas prontos, cores HEX personalizadas, efeito Rainbow RGB e extras no status.',
      navRpc: 'Configure o Discord Rich Presence com musica/letras ao vivo, imagens, botoes e preview igual ao BrunnoClear.',
      navCloner: 'Clonar Servidor, Clonar Perfil (sem @usuário), Extrator de Ícones/Emojis e Backup de Canal/DM.',
      navPackage: 'Analise o pacote de dados ZIP oficial do Discord 100% offline: mensagens, horários, jogos e compras.',
      navAccounts: 'Gerencie perfis do Discord salvos com criptografia local Windows DPAPI.',
      navSettings: 'Configure inicialização com Windows, Economia de CPU, Stealth, Auto-Pausa e atalho CMD.',
      navLogs: 'Consulte o histórico de versões (Changelog), músicas mais ouvidas e logs de erro.',
      sidebarToggle: 'Recolhe ou expande a barra lateral esquerda para ganhar mais espaço na tela.',
      sidebarOpenCmd: 'Abre a versão clássica no terminal (CMD) e pausa o Desktop para evitar conflito no Discord.',
      sidebarAccountBtn: 'Abre o cartão rápido do perfil ativo com troca instantânea de contas e modo Discord/Personalizado.',
      sidebarEditProfile: 'Vai direto para a página Meu Perfil para editar foto, banner, bio ou alternar o modo.',
      sidebarManageAccounts: 'Abre a página Contas Discord para cadastrar, ativar ou remover perfis.',
      topSearch: 'Abre a paleta de comandos rápidos (Ctrl+K) para navegar ou acionar funções.',
      topStatusPill: 'Mostra em tempo real se a sincronia com o Discord está ativa, pausada ou aguardando conta.',
      topLock: 'Bloqueia o painel na hora exigindo usuário e senha novamente para desbloquear.',
      topTray: 'Oculta a janela perto do relógio mantendo as letras sincronizando em segundo plano.',
      topMinimize: 'Minimiza a janela do EchoStatus para a barra de tarefas.',
      topMaximize: 'Alterna entre tamanho normal e janela maximizada.',
      topClose: 'Fecha o aplicativo por completo e limpa seu status do Discord imediatamente.',
      ovPauseResume: 'Pausa ou retoma a atualização automática das letras no seu perfil Discord.',
      ovResync: 'Força nova leitura da música atual e ressincroniza o tempo exato da letra.',
      ovClearStatus: 'Apaga imediatamente o status personalizado exibido no seu Discord.',
      ovBackground: 'Envia o EchoStatus para segundo plano perto do relógio, ocultando a janela e mantendo a sincronia das letras.',
      ovClearBlocked: 'Remove o status manual que já estava no Discord para liberar a sincronização automática.',
      ovFullLyrics: 'Abre a linha do tempo completa com todos os versos e horários da faixa atual.',
      ovEcoCard: 'Ativa ou desativa o Modo Economia de CPU para reduzir uso de processador em segundo plano.',
      ovTranslatorCard: 'Liga ou desliga a tradução automática de letras para Português (PT-BR).',
      lyrTranslatorBtn: 'Traduz automaticamente faixas em outros idiomas para Português antes de exibir no Discord.',
      lyrResync: 'Recarrega a letra atual e recalcula o verso correspondente à posição do áudio.',
      lyrOffsetSlider: 'Ajusta manualmente a sincronia entre -5000ms e +5000ms (negativo adianta; positivo atrasa).',
      lyrOffsetStep: 'Aplica ajuste rápido em milissegundos ou zera o offset para o tempo original.',
      lyrRemoveCustom: 'Remove a letra salva manualmente para esta música e volta a buscar automaticamente.',
      lyrTabSearch: 'Pesquisa letras em vários provedores online (LRCLIB, KuGou, NetEase e Lyrics.ovh).',
      lyrTabCustom: 'Abre o editor para colar uma letra .lrc ou texto simples direto no seu perfil Discord.',
      lyrSearchTitle: 'Nome da música usado na busca entre múltiplos provedores de letras.',
      lyrSearchArtist: 'Nome do artista/cantor usado para refinar a busca nas fontes online.',
      lyrSearchBtn: 'Consulta simultaneamente LRCLIB, KuGou, NetEase e Lyrics.ovh e lista as opções encontradas.',
      lyrApplyCandidate: 'Salva esta letra para a música atual e passa a exibi-la imediatamente no seu status do Discord.',
      lyrLoadCurrent: 'Carrega os versos atuais no campo de edição para você corrigir horários ou palavras.',
      lyrCustomTextarea: 'Cole versos .lrc ([mm:ss.xx] texto) ou linhas simples (sincronizadas automaticamente pela duração).',
      lyrSaveCustom: 'Salva a letra colada localmente para esta faixa e exibe os versos no perfil do Discord.',
      notFoundSearch: 'Abre a aba Letras para tentar pesquisar a música com um título mais simples.',
      notFoundPaste: 'Abre direto o campo manual para você colar a letra encontrada e exibir no perfil.',
      notFoundDismiss: 'Fecha este aviso para a faixa atual (não aparece de novo nesta música).',
      profModeDiscord: 'Usa diretamente a foto, banner, nome e bio puxados da sua conta oficial do Discord.',
      profModeCustom: 'Ativa o perfil personalizado salvo neste computador (nome, foto, banner, cor e bio próprios).',
      profSyncDiscord: 'Busca na API do Discord os dados mais recentes de foto, banner e bio da conta ativa.',
      profClearCustom: 'Remove as personalizações salvas no dispositivo mantendo o perfil original do Discord intacto.',
      profUploadAvatar: 'Escolhe uma imagem do seu PC (PNG, JPG, WebP ou GIF) como foto de perfil no modo Personalizado.',
      profUploadBanner: 'Escolhe uma imagem do seu PC para servir de banner no cabeçalho do perfil Personalizado.',
      profBannerColor: 'Define uma cor sólida de fundo para o banner quando não houver imagem personalizada.',
      profDisplayName: 'Define o nome de exibição mostrado na barra lateral e no cartão de perfil do Desktop.',
      profHandle: 'Define o @ identificador mostrado abaixo do seu nome no perfil local.',
      profBio: 'Texto curto "Sobre mim" (até 190 caracteres) exibido no seu perfil personalizado.',
      profSaveCustom: 'Salva as alterações de nome, @, cor do banner e bio no perfil personalizado do dispositivo.',
      accNameInput: 'Apelido curto para identificar facilmente esta conta no EchoStatus (ex: Principal).',
      accTokenInput: 'Cole seu Discord User Token; ele é validado no Discord e salvo criptografado via Windows DPAPI.',
      accSaveBtn: 'Valida o token na API oficial do Discord, puxa foto/banner/bio e conecta na hora.',
      accActivateBtn: 'Troca a conta ativa para sincronizar as letras no perfil Discord escolhido.',
      accRemoveBtn: 'Remove esta conta do cofre criptografado local (exige confirmação antes de apagar).',
      appPresetCard: 'Aplica instantaneamente este tema completo nas cores do Desktop e também no CMD.',
      appAccentHex: 'Escolhe a cor principal de destaque usada nos acentos da interface.',
      appSecondaryHex: 'Escolhe a cor do brilho neon, barras de progresso e detalhes luminosos.',
      appRgbToggle: 'Ativa ciclo contínuo de cores arco-íris (Gamer RGB) nos brilhos da interface.',
      appRgbSpeed: 'Controla a velocidade da transição de cores no modo Gamer RGB (1 a 10).',
      appSaveColors: 'Salva as cores HEX e preferências RGB atuais no arquivo de tema compartilhado.',
      appExtraCounter: 'Adiciona [Nx] no status mostrando quantas vezes você já ouviu aquela faixa.',
      appExtraTimezone: 'Inclui seu fuso/horário local discreto junto à letra exibida no Discord.',
      appExtraVisualizer: 'Exibe barrinhas musicais animadas (♪▂▄▆) alternando a cada troca de verso.',
      setStartup: 'Configura o Registro do Windows para abrir o EchoStatus Desktop ao ligar o PC.',
      setEco: 'Reduz a frequência de leitura de mídia e animações para economizar bateria e CPU.',
      setStealth: 'Executa o modo segundo plano totalmente oculto (sem ícone perto do relógio).',
      setChatTranslate: 'Liga ou desliga a tradução automática em tempo real para mensagens recebidas no Chat da Comunidade.',
      setChatTranslateLang: 'Escolhe se mensagens em outros idiomas no Chat serão traduzidas para Português (PT) ou Inglês (EN).',
      setAutoPausePreset: 'Define em quantos minutos o EchoStatus deve pausar e limpar o status sozinho.',
      setAutoPauseCustom: 'Informe um tempo personalizado em minutos (0 desativa o temporizador).',
      setOpenCmd: 'Abre o EchoStatusCMD em janela clássica de terminal usando menos memória RAM.',
      setLock: 'Trava o aplicativo imediatamente exibindo a tela de usuário e senha.',
      setQuit: 'Encerra todos os processos do EchoStatus e apaga o status ativo do Discord na hora.',
      logTabChangelog: 'Lista todas as novidades e correções implementadas em cada versão do EchoStatus.',
      logTabHistory: 'Mostra o ranking das músicas mais ouvidas e o contador total histórico.',
      logTabErrors: 'Exibe os registros de diagnóstico local (errors.log) caso falhe alguma conexão.',
      logRefresh: 'Recarrega os registros de changelog, histórico de músicas e arquivo de erros.',
      logClear: 'Apaga todas as linhas salvas atualmente no arquivo local errors.log.',
      chatPresetRoom: 'Troca imediatamente para esta sala compartilhada com outros usuários do EchoStatus.',
      chatCopyInvite: 'Copia o código da sala e a senha (ou comando /sala do CMD) para enviar aos amigos.',
      chatSettingsToggle: 'Abre os campos para criar/entrar em sala privada com senha, mudar apelido ou servidor relay.',
      chatRoomInput: 'Nome ou código da sala (ex: geral, amigos-br). Qualquer pessoa com o mesmo código conversa aqui.',
      chatPasswordInput: 'Senha secreta usada para criptografar as mensagens com AES-256-CBC e isolar o tópico.',
      chatJoinRoomBtn: 'Conecta imediatamente na sala e senha informadas acima.',
      chatNicknameInput: 'Nome customizado para o Chat (se vazio, puxa automaticamente o nome do seu perfil ativo).',
      chatRelayInput: 'URL base do relay HTTP/JSON compatível com ntfy (padrão https://ntfy.sh).',
      chatShareTrackBtn: 'Ativa ou desativa a exibição da música tocando agora junto às suas mensagens.',
      chatSavePrefsBtn: 'Salva apelido, servidor relay e compartilhamento de música localmente.',
      chatMessageInput: 'Escreva sua mensagem para enviar a todos os conectados na sala atual.',
      chatSendBtn: 'Criptografa e envia sua mensagem em tempo real para todos na sala.',
      chatAutoTranslatePill: 'Ativa ou desativa a tradução automática no Chat (sincronizada com Configurações).',
      chatMembersBtn: 'Exibe a lista de usuários da sala, transmissões ao vivo, cargos (Dono/ADM/Staff) e moderação.',
      chatLockBtn: 'ADM e Dono podem trancar ou destrancar a sala (bloqueia mensagens de membros comuns).',
      chatSlowMode: 'Define um intervalo mínimo em segundos entre mensagens de membros comuns.',
      chatClearBtn: 'Apaga as mensagens recentes exibidas na sala para todos os conectados (ADM/Dono).',
      chatRoleSelect: 'Somente o Dono pode atribuir os cargos Staff, ADM ou Dono (ou rebaixar para membro).',
      chatModAction: 'Executa a ação de moderação respeitando a hierarquia Staff < ADM < Dono.',
      chatDeleteMsg: 'Remove esta mensagem para todos na sala (permitido apenas em cargos inferiores ao seu).',
      screenRefreshSources: 'Recarrega a lista de monitores, jogos e janelas abertas no Windows.',
      screenOpenFolder: 'Abre a pasta Videos\\EchoStatus no Windows Explorer.',
      screenStartRec: 'Grava vídeo com fluxo direto em disco para não pesar na memória RAM.',
      screenStopRec: 'Finaliza a gravação atual e salva imediatamente o arquivo em Videos\\EchoStatus.',
      screenSnapshot: 'Captura uma foto instantânea (PNG) da tela selecionada ou da transmissão atual.',
      screenShareLive: 'Transmite sua tela ao vivo P2P para os membros da sala atual do Chat Comunidade.',
      screenWatchFriend: 'Abre o player ao vivo P2P da tela do amigo dentro do próprio EchoStatus para assistir ou gravar.',
      screenRecFriend: 'Grava a tela transmitida pelo amigo direto para sua pasta Videos\\EchoStatus.',
      setUpdateRepo: 'Informe dono/repositorio no GitHub onde ficam as releases oficiais com EchoStatus.exe.',
      setUpdateCheck: 'Consulta o GitHub Releases agora e baixa em segundo plano se houver versão mais nova verificada.',
      setUpdateAuto: 'Ativa ou desativa a checagem automática em segundo plano ao abrir o EchoStatus.',
      setUpdateApply: 'Fecha o aplicativo e substitui imediatamente o executável pelo update já verificado (SHA-256 OK).',
      setSyncFolder: 'Selecione sua pasta local do OneDrive, Google Drive ou Dropbox para guardar o EchoStatusSync.enc.',
      setSyncSave: 'Salva a pasta e criptografa a senha localmente via Windows DPAPI.',
      setSyncAuto: 'Baixa ajustes mais novos da nuvem ao abrir e envia mudanças automaticamente em 2º plano.',
      setSyncPush: 'Criptografa e grava suas preferências atuais (sem tokens Discord) no EchoStatusSync.enc.',
      setSyncPull: 'Lê e aplica agora as preferências salvas no arquivo EchoStatusSync.enc da pasta.',
      setSyncForget: 'Remove a configuração de sincronização deste PC (o arquivo na nuvem não é apagado).',
      rpcToggle: 'Liga ou desliga a exibição do card de atividade Rich Presence no seu Discord Desktop.',
      rpcRestart: 'Reinicia a conexão com o pipe IPC local do Discord Desktop.',
      rpcSave: 'Salva e aplica imediatamente todas as alterações no Rich Presence do Discord.',
      rpcLookupApp: 'Consulta na API do Discord o nome e ícone oficial desse Application ID.',
      setCallMute: 'Ativa ou desativa a redução automática do Soundboard quando você entra em call no Discord ou no Chat.',
      setCallPause: 'Pausa automaticamente a exibição das letras no perfil enquanto estiver em chamada de voz.',
      setCallVolume: 'Define se o Soundboard fica 100% mudo (0%) ou em volume reduzido durante chamadas.',
    },
    toasts: {
      accountConnected: (name) => `Conta "${name}" conectada!`,
      accountSelectError: 'Não foi possível conectar nessa conta.',
      switchedTo: (name) => `Alternado para "${name}"`,
      openCmdDone: 'Versão CMD aberta em nova janela.',
      openCmdFail: 'Não foi possível abrir o EchoStatus CMD.',
      syncPaused: 'Sincronia pausada.',
      syncResumed: 'Sincronia retomada.',
      resyncDone: 'Letras ressincronizadas.',
      statusCleared: 'Status limpo no Discord!',
      statusClearFail: 'Não foi possível limpar o status no momento.',
      ecoOn: 'Modo Economia de CPU ligado.',
      ecoOff: 'Modo Economia de CPU desligado.',
      transOn: 'Tradutor automático PT ligado.',
      transOff: 'Tradutor automático PT desligado.',
      offsetSaved: (ms) => `Sincronia ajustada para ${ms >= 0 ? `+${ms}` : ms} ms.`,
      fillAccountAndToken: 'Preencha o nome do perfil e o token Discord.',
      accountSaved: (name) => `Conta "${name}" salva e conectada!`,
      tokenInvalid: 'Falha ao validar token no Discord.',
      accountRemoved: (name) => `Conta "${name}" removida do cofre.`,
      accountRemoveError: 'Erro ao remover conta.',
      themeApplied: (label) => `Tema ${label} aplicado no Desktop e CMD!`,
      customColorsApplied: 'Cores personalizadas aplicadas!',
      statusFormatUpdated: 'Formato do status atualizado!',
      startupEnabled: 'Inicialização automática com Windows ATIVADA.',
      startupDisabled: 'Inicialização automática desativada.',
      stealthOn: 'Modo Stealth ativado.',
      stealthOff: 'Modo Stealth desativado.',
      autoPauseOff: 'Temporizador desativado.',
      autoPauseSet: (m) => `Auto-pausa configurada para ${m} minutos.`,
      timerSaved: 'Timer salvo!',
      configError: 'Erro ao aplicar configuração.',
      logsCleared: 'Arquivo errors.log limpo.',
      profileSaved: 'Perfil personalizado salvo neste dispositivo!',
      profileSynced: 'Foto, banner e bio sincronizados do Discord!',
      profileRestored: 'Personalizações locais limpas.',
      profileModeDiscord: 'Perfil alternado para os dados oficiais do Discord.',
      profileModeCustom: 'Perfil alternado para o modo Personalizado local.',
      profileError: 'Erro ao atualizar perfil.',
      lyricsApplied: (source, lines) => `Letra aplicada (${lines} versos via ${source}) e exibindo no perfil!`,
      lyricsRemoved: 'Letra salva removida. Voltando para a busca automática.',
      lyricsSearchEmpty: 'Informe o nome da música antes de buscar.',
      lyricsActionFail: 'Não foi possível aplicar ou buscar esta letra agora.',
      lyricsPasteEmpty: 'Cole a letra no campo antes de salvar no perfil.',
      lyricsLoadedToEditor: 'Letra atual copiada para o editor.',
      chatJoined: (room) => `Conectado na sala #${room}!`,
      chatInviteCopied: 'Convite da sala copiado para a área de transferência!',
      chatPrefsSaved: 'Preferências do Chat salvas!',
      chatEmptyMsg: 'Digite uma mensagem antes de enviar.',
      chatSendFail: 'Não foi possível enviar a mensagem agora.',
      chatTransOn: 'Tradução automática no Chat ATIVADA!',
      chatTransOff: 'Tradução automática no Chat desativada (mostrando texto original).',
      chatTransLangSet: (l) => `Idioma de tradução do Chat alterado para ${l.toUpperCase()}.`,
      updateConfigSaved: 'Configuração de atualização salva!',
      updateInvalidRepo: 'Informe um repositório válido no formato dono/repo.',
      updateUpToDate: (ver) => `EchoStatus v${ver} já está na versão mais recente.`,
      updateReady: (ver) => `Atualização v${ver} baixada e verificada! Pronta para instalar.`,
      updateErrorToast: 'Não foi possível verificar atualizações agora.',
      syncConfigured: 'Pasta e senha de sincronização salvas!',
      syncPushed: 'Preferências criptografadas enviadas para a pasta!',
      syncPulled: 'Preferências da nuvem aplicadas neste PC!',
      syncAutoPulled: 'Preferências mais recentes baixadas automaticamente da pasta na nuvem!',
      syncForgotten: 'Sincronização desvinculada deste PC.',
      syncMissingFields: 'Escolha uma pasta e defina a senha antes de sincronizar.',
      rpcSaved: 'Rich Presence salvo e aplicado!',
      rpcEnabled: 'Discord Rich Presence ativado!',
      rpcDisabled: 'Discord Rich Presence desativado.',
      rpcRestarted: 'Conexão IPC do Rich Presence reiniciada!',
      rpcError: 'Discord Desktop não detectado para Rich Presence.',
      callSaved: 'Configuração de Auto-Mute em call salva!',
    },
  },
  en: {
    loading: {
      connecting: 'Connecting to EchoStatus...',
    },
    login: {
      subtitle: 'Authentication required to access the dashboard and start lyrics sync.',
      userLabel: 'Username',
      userPlaceholder: 'Enter your username...',
      passLabel: 'Password',
      submit: 'Sign In',
      invalidFallback: 'Invalid credentials. Please try again.',
      bridgeError: 'Failed to communicate with the local EchoStatus engine.',
      tipLabel: 'Tip:',
      tipBodyPrefix: 'the',
      tipBodySuffix: 'shortcut launches faster and uses far less PC RAM than this visual menu.',
      minimize: 'Minimize',
      close: 'Close',
    },
    routes: {
      '/': 'Overview',
      '/wrapped': 'Echo Wrapped',
      '/status': 'Status Panel',
      '/letras': 'Lyrics & Translator',
      '/perfil': 'My Profile',
      '/chat': 'Community Chat',
      '/monitor': 'Call Monitor',
      '/staff-logs': 'Staff Logs',
      '/aparencia': 'Appearance & Themes',
      '/rpc': 'Rich Presence',
      '/clonagem': 'Cloner & Tools',
      '/pacote': 'Discord ZIP Analyzer',
      '/contas': 'Discord Accounts',
      '/configuracoes': 'Settings',
      '/logs': 'Changelog & Logs',
      '/dev-lab': 'Dev Lab (DEV Only)',
    },
    sidebar: {
      subtitle: 'v2.8.0 Desktop',
      expandMenu: 'Expand sidebar',
      collapseMenu: 'Collapse sidebar',
      sections: {
        principal: 'Main',
        staff: 'Staff & Logs',
        personalizacao: 'Customization',
        sistema: 'Account & System',
      },
      openCmd: 'Open CMD version',
      discordProfiles: 'Discord Profiles',
      manageAccounts: 'Manage accounts',
      noAccount: 'No account',
      waitingProfile: 'Waiting for profile',
    },
    topbar: {
      search: 'Search...',
      noAccount: 'No account',
      paused: 'Paused',
      syncing: 'Syncing',
      online: 'Online',
      disconnected: 'Disconnected',
      lockSession: 'Lock session',
      hideToTray: 'Minimize to system tray',
      minimize: 'Minimize',
      maximize: 'Maximize',
      closeCompletely: 'Quit EchoStatus completely',
    },
    palette: {
      placeholder: 'Search EchoStatus pages or commands...',
      empty: 'No matching commands found.',
      closeLabel: 'Close search',
      groupNav: 'Navigation',
      groupActions: 'Quick Actions',
      pauseSync: 'Pause Sync',
      resumeSync: 'Resume Sync',
      resyncNow: 'Resync Current Lyrics',
      sendToBackground: 'Send to Background (Tray)',
      enableEco: 'Enable CPU Saver Mode',
      disableEco: 'Disable CPU Saver Mode',
      openCmd: 'Open CMD Version',
      lockSession: 'Lock Session',
    },
    picker: {
      title: 'Select Discord Account',
      subtitle: 'Choose which profile to start lyrics sync with',
      savedProfileFallback: 'Saved Discord profile',
      manageAccounts: 'Manage accounts',
      close: 'Close',
    },
    overview: {
      existingStatusTitle: 'Custom status already active on Discord',
      currentStatusLabel: 'Current status:',
      existingStatusDesc: 'EchoStatus paused automatically to avoid overwriting your manual status.',
      clearAndStart: 'Clear Status & Start',
      noAccountsTitle: 'No Discord account saved',
      noAccountsDesc: 'Add your token under Discord Accounts to begin syncing lyrics.',
      addAccount: 'Add account',
      chooseAccountTitle: 'Choose an account to start',
      chooseAccountDesc: (c) => `You have ${c} saved accounts in the vault.`,
      chooseAccountBtn: 'Choose account',
      playsCount: (n) => `${n}x played`,
      pausedBadge: 'Paused',
      noTrack: 'No music playing right now',
      noTrackHint: 'Play a song on Spotify, your browser, or a Windows media player',
      resume: 'Resume',
      pause: 'Pause',
      resync: 'Resync',
      clearStatus: 'Clear Status',
      sendToBackground: 'Background',
      liveSyncTitle: 'Live Lyrics Sync',
      viewFullLyrics: 'View full lyrics',
      syncPaused: 'Sync paused',
      waitingVerse: 'Waiting for next line...',
      syncedLines: (n) => `${n} synced lines`,
      trackWaitMode: 'Track / idle mode',
      discordUpdates: 'Discord Updates',
      allTimePlays: (n) => `All-time plays: ${n}`,
      cpuSaver: 'CPU Saver',
      cpuSaverHint: 'Reduces background polling',
      enabled: 'Enabled',
      disabled: 'Disabled',
      translatorTitle: 'Translator (PT-BR)',
      autoLabel: 'Auto',
      originalLabel: 'Original',
      autoPauseIn: (t) => `Auto-pause in ${t}`,
      clickToToggle: 'Click to toggle',
      recentActivity: 'Recent Engine Activity',
      noLogsYet: 'Waiting for playback events...',
    },
    lyrics: {
      title: 'Lyrics & Translator',
      subtitle: 'Fine-tune sync offset in milliseconds and toggle automatic Portuguese translation.',
      translationBadge: (on) => `PT Translation: ${on ? 'ON' : 'OFF'}`,
      resync: 'Resync',
      offsetTitle: 'Timing Delay / Advance (Offset)',
      saving: '(saving...)',
      offsetHint: 'Negative = earlier line · Positive = delayed line',
      resetOffset: 'Reset 0ms',
      timelineFallback: 'Lyrics Timeline',
      lineSingular: 'line',
      linePlural: 'lines',
      emptyTitle: 'No synced lyrics loaded right now.',
      emptyHint: 'Play a track to inspect every timestamped lyric line in real time.',
      sourceBadge: (label) => `Source: ${label}`,
      customSavedBadge: 'Saved to Profile',
      removeCustomBtn: 'Remove Saved Lyrics',
      finderTitle: 'Multi-Source Lyrics Finder & Manual Input',
      finderSubtitle: 'Searches LRCLIB, KuGou, NetEase and Lyrics.ovh, or paste custom lyrics to display on Discord.',
      tabSearch: 'Online Search',
      tabCustom: 'Paste / Edit Lyrics',
      searchTrackLabel: 'Track',
      searchTrackPlaceholder: 'Track title...',
      searchArtistLabel: 'Artist',
      searchArtistPlaceholder: 'Artist name...',
      searchBtn: 'Search All Sources',
      searchingBtn: 'Searching...',
      searchEmptyHint: 'Click "Search All Sources" to look up synced .lrc or plain lyrics across multiple music providers.',
      searchNoResults: 'No lyrics found for that query. Try shortening the title or paste lyrics manually in the next tab.',
      syncedTag: 'Synced .lrc',
      autoSyncTag: 'Auto-Sync',
      applyToProfile: 'Apply to Profile',
      applying: 'Applying...',
      customTargetLabel: (track) => `Save custom lyrics for: ${track}`,
      customNoTrackHint: 'Play the target song in your media player first to bind and display these lyrics on Discord.',
      customLoadCurrent: 'Load Current Lyrics',
      customPlaceholder: 'Paste .lrc lyrics ([00:15.20] Line) or plain text (one verse per line — EchoStatus auto-distributes lines across track duration)...',
      customSaveBtn: 'Apply Lyrics to Profile',
      customHint: 'Supports timestamped .lrc or plain verses (auto-timed across track duration). Saved locally per track.',
      notFoundAlert: {
        assistantBadge: 'EchoStatus Alert',
        title: 'Lyrics not found',
        message: (track) =>
          `Couldn't find lyrics for "${track}" in any automatic source (LRCLIB, KuGou, NetEase, or Lyrics.ovh). You'll need to find & paste it manually or search using a different title.`,
        searchBtn: 'Try Another Title',
        pasteBtn: 'Paste Manually',
        closeBtn: 'Got it',
      },
    },
    chat: {
      title: 'Community Chat',
      subtitle: 'Talk in real time with friends and other EchoStatus users across Desktop and CMD.',
      connectedBadge: 'Room Online',
      reconnectingBadge: 'Reconnecting...',
      encryptedBadge: 'AES-256 E2E',
      privateRoomBadge: 'Private Room',
      presetsLabel: 'Rooms:',
      copyInviteBtn: 'Copy Invite',
      roomSettingsBtn: 'Private Room & Settings',
      roomCodeLabel: 'Room Code',
      roomCodePlaceholder: 'Ex: squad-room',
      roomPasswordLabel: 'Room Password (optional)',
      roomPasswordPlaceholder: 'Leave empty for open room or set a secret',
      joinRoomBtn: 'Join / Create Room',
      nicknameLabel: 'Chat Nickname (optional)',
      nicknamePlaceholder: 'Empty uses your active profile name',
      relayUrlLabel: 'Relay Server URL',
      relayResetBtn: 'Default',
      shareTrackLabel: 'Share playing track',
      shareTrackDesc: 'Attaches a subtle Now Playing badge next to your sent messages.',
      savePrefsBtn: 'Save Settings',
      emptyTitle: 'No recent messages in this room yet.',
      emptyDesc: 'Send a message below or click Copy Invite to chat live with friends on EchoStatus Desktop or CMD!',
      sendingAs: (name, track) =>
        track ? `Sending as ${name} · ♪ ${track}` : `Sending as ${name}`,
      messagePlaceholder: 'Type a message and press Enter...',
      sendBtn: 'Send',
      youTag: 'You',
      translateChipOn: (lang) => `Chat Translate: ON (${lang.toUpperCase()})`,
      translateChipOff: 'Chat Translate: OFF',
      translatedOriginalTag: (lang) => `Original (${lang}):`,
    },
    chatMod: {
      membersBtn: 'Members & Roles',
      membersTitle: 'Members & Roles',
      manageBtn: 'Role / Act',
      myRoleLabel: 'Your role:',
      roleDono: 'OWNER',
      roleAdm: 'ADM',
      roleStaff: 'STAFF',
      roleMember: 'Member',
      removeRole: 'Member (No role)',
      roomLockedBanner: 'Room is locked by admins (only Staff, ADM & Owner may send messages).',
      mutedBanner: 'You are muted in this room by moderation.',
      bannedBanner: 'You were banned from this room by the Owner.',
      slowModeBanner: (sec) => `Slow mode active: ${sec}s cooldown between messages.`,
      lockRoom: 'Lock Room',
      unlockRoom: 'Unlock Room',
      clearChat: 'Clear Chat',
      confirmClear: 'Confirm Clear?',
      slowModeLabel: 'Slow Mode:',
      slowOff: 'Off',
      watchingTitle: (name) => `${name}'s Live Screen`,
      connectingPeer: 'Connecting WebRTC...',
      livePeer: 'LIVE',
      recordFriendBtn: 'Record Friend Screen',
      stopRecordFriendBtn: 'Stop Recording',
      watchBtn: 'Watch / Record',
      liveShareBadge: 'SCREEN LIVE',
      mute5m: 'Mute 5m',
      mute60m: 'Mute 1h',
      mutePerm: 'Perm Mute',
      unmute: 'Unmute',
      kick: 'Kick (60s)',
      ban: 'Ban (Owner)',
      unban: 'Unban',
      warn: 'Warn',
      warnPlaceholder: 'Warning reason...',
      changeNick: 'Nickname',
      nickPlaceholder: 'New nickname (empty resets)',
      apply: 'Apply',
      roleLabel: 'Assign Role:',
      shareMyScreen: 'Share Screen',
      stopMyScreen: 'Stop Share',
      deleteMessage: 'Delete message',
    },
    screen: {
      title: 'Screen & Video Recorder',
      subtitle: 'Record displays or games straight to disk, or share your screen live in Community Chat so friends can record.',
      folderLabel: 'Folder:',
      openFolder: 'Open Folder',
      refreshSources: 'Refresh Sources',
      allSources: 'All',
      monitorsTab: 'Displays',
      windowsTab: 'Windows & Games',
      qualityLabel: 'Quality',
      fpsLabel: 'FPS',
      pcAudio: 'PC Audio',
      micAudio: 'Microphone',
      startPreview: 'Start Preview',
      stopCapture: 'Stop Capture',
      startRec: 'Record Video',
      stopRec: 'Stop & Save',
      takePrint: 'Snapshot PNG',
      shareInRoom: 'Share in Chat Room',
      stopShare: 'Stop Sharing',
      liveInRoomBadge: 'LIVE IN CHAT',
      noPreviewTitle: 'Choose a monitor or window below',
      noPreviewDesc: 'Click Record Video to stream video straight to Videos\\EchoStatus, or Share in Room so friends can watch and record.',
      sourcesTitle: 'Detected Screens & Windows',
      sourcesEmpty: 'No capture sources found right now.',
      recordingsTitle: 'Saved Recordings & Snapshots',
      recordingsEmpty: 'No saved recordings in this folder yet.',
      openFile: 'Open / Watch',
      deleteFile: 'Delete',
    },
    accounts: {
      title: 'Discord Accounts',
      subtitle: 'Tokens encrypted locally per Windows user via DPAPI vault.',
      addTitle: 'Add New Account',
      profileLabel: 'Profile name',
      profilePlaceholder: 'Ex: Main',
      tokenLabel: 'Discord User Token',
      tokenPlaceholder: 'Paste token here (validated via Discord API)',
      save: 'Save',
      savedProfiles: (c) => `Saved Profiles (${c})`,
      emptyState: 'No accounts saved in the vault yet. Use the form above to add your first account.',
      activeBadge: 'Active',
      noCachedUsername: 'No cached username',
      activate: 'Activate',
      confirm: 'Confirm',
      removeTooltip: 'Remove account',
    },
    appearance: {
      title: 'Appearance & Themes',
      subtitle: 'Your selected theme syncs across both the Desktop panel and classic CMD window.',
      galleryTitle: 'Theme Gallery',
      presets: {
        obsidian: {
          name: 'Obsidian Dark',
          description: 'Pure black #000000 look with subtle emerald neon glow.',
        },
        discord: {
          name: 'Discord Dark',
          description: 'Classic Discord blurple integrated into the dark frame.',
        },
        spotify: {
          name: 'Spotify Neon',
          description: 'Vibrant music green highlight palette.',
        },
        cyberpunk: {
          name: 'Cyberpunk',
          description: 'High-contrast neon magenta and electric cyan.',
        },
        crimson: {
          name: 'Crimson Dark',
          description: 'Deep crimson glow paired with warm amber accents.',
        },
        rgb: {
          name: 'Gamer RGB (Arco-íris)',
          description: 'Continuous rainbow spectrum neon glow cycle.',
        },
      },
      hexRgbTitle: 'HEX Colors & RGB Mode',
      accentLabel: 'Primary Accent',
      glowLabel: 'Glow / Neon',
      rgbTitle: 'Gamer RGB Mode (Rainbow)',
      rgbSubtitle: 'Continuous neon glow cycling across the dashboard',
      rgbOn: 'On',
      rgbOff: 'Off',
      rgbSpeed: 'RGB Speed',
      applyCustom: 'Apply Custom Colors',
      extrasTitle: 'Discord Status Extras',
      extrasSubtitle: 'Customize extra details displayed alongside lyrics on your Discord profile.',
      playCounterTitle: 'Play Counter [Nx]',
      playCounterDesc: 'Displays how many times you have played the current track.',
      timezoneTitle: 'Local Timezone',
      timezoneDesc: 'Appends your subtle local clock to the status line.',
      visualizerTitle: 'Animated Visualizer ♪▂▄▆',
      visualizerDesc: 'Cycles dynamic equalizer bars on every lyric line.',
      activePill: 'Active',
      hiddenPill: 'Hidden',
    },
    settings: {
      title: 'Settings',
      subtitle: 'Startup behavior, CPU efficiency, privacy, and classic CMD launcher.',
      startupTitle: 'Launch with Windows',
      startupDesc: 'Launches EchoStatus Desktop directly on Windows startup (no CMD, fast boot).',
      startupOn: 'Enabled',
      startupOff: 'Off',
      ecoTitle: 'CPU Saver Mode',
      ecoDesc: 'Slows SMTC polling interval and reduces background UI animation cycles.',
      ecoOn: 'Enabled',
      ecoOff: 'Normal',
      stealthTitle: 'Stealth Mode (Background)',
      stealthDesc: 'Suppresses tray icon and boot balloons while running silently in background.',
      stealthOn: 'Hidden',
      stealthOff: 'Default',
      chatTranslateTitle: 'Auto-Translate Community Chat',
      chatTranslateDesc: 'Automatically translates incoming foreign-language messages in Community Chat (enable or disable anytime).',
      chatTranslateOn: 'Enabled',
      chatTranslateOff: 'Disabled',
      chatLangLabel: 'Translate messages into:',
      autoPauseTitle: 'Auto-Pause Timer',
      currentLabel: 'Current:',
      disabled: 'Disabled',
      customPlaceholder: 'Custom (min)',
      setBtn: 'Set',
      cmdTitle: 'Classic CMD Version',
      cmdDesc: 'The classic lightweight CMD binary stays preserved with its own shortcut (EchoStatus CMD) for quick use or sharing.',
      cmdBtn: 'Open CMD',
      sessionTitle: 'Session & Exit',
      sessionDesc: 'Lock the login screen or quit completely and clear your Discord custom status right away.',
      lockBtn: 'Lock',
      quitBtn: 'Quit',
      updateSectionTitle: 'Auto-Updates (GitHub Releases)',
      updateSectionDesc: 'Checks for new releases in background, verifies official SHA-256, and swaps the binary on restart or close.',
      updateRepoLabel: 'GitHub Repository (owner/repo)',
      updateRepoPlaceholder: 'e.g. your-user/echostatus',
      updateSaveRepoBtn: 'Save Repo',
      updateCheckBtn: 'Check Now',
      updateAutoCheckLabel: 'Check automatically on launch',
      updateApplyBtn: 'Apply & Restart Now',
      updateSecurityNote: 'Security: requires SHA-256 (asset digest, .sha256 file, or "sha256: ..." in release notes) and keeps a .bak backup.',
      updatePhaseDisabled: 'No repository',
      updatePhaseIdle: 'Idle',
      updatePhaseChecking: 'Checking...',
      updatePhaseUptodate: 'Up to date',
      updatePhaseDownloading: 'Downloading',
      updatePhaseReady: 'Ready to install',
      updatePhaseError: 'Error',
      updateReadyBanner: (ver) => `New version v${ver} downloaded and verified (SHA-256 OK). Applies on close.`,
      updateRestartShort: 'Update & Restart',
      syncSectionTitle: 'Encrypted Cloud Sync (Local Drive Folder)',
      syncSectionDesc: 'Stores theme, colors, language, lyric offset, hotkeys, Soundboard & Chat prefs inside EchoStatusSync.enc in your OneDrive / Google Drive / Dropbox folder.',
      syncPrivacyBadge: 'Privacy first: Discord tokens and account vault files are NEVER synced.',
      syncFolderLabel: 'Selected synced folder',
      syncNoFolder: 'No folder selected',
      syncPickFolderBtn: 'Choose Folder',
      syncPasswordLabel: 'Encryption passphrase (AES-256-GCM)',
      syncPasswordPlaceholderNew: 'Create a strong encryption passphrase...',
      syncPasswordPlaceholderSaved: '•••••••• (stored via Windows DPAPI — type to change)',
      syncSaveBtn: 'Save & Enable',
      syncAutoLabel: 'Automatic sync',
      syncPushBtn: 'Push Now',
      syncPullBtn: 'Pull Now',
      syncForgetBtn: 'Unlink',
      syncStatusReady: 'Configured (AES-256-GCM)',
      syncStatusPending: 'Inactive',
      syncRemoteStamp: (dt) => `File in folder: ${dt}`,
      syncLocalStamp: (dt) => `Last local push: ${dt}`,
      syncNoRemoteFile: 'No EchoStatusSync.enc file found in this folder yet.',
      callSectionTitle: 'Voice Call Auto-Mute (Discord & Chat)',
      callSectionDesc: 'Detects active mic in Discord Desktop or Chat Voice Call to mute/duck Soundboard and optionally pause status lyrics.',
      callSoundboardToggle: 'Mute/Duck Soundboard during call',
      callStatusPauseToggle: 'Pause Discord lyrics status during call',
      callVolumeLabel: 'Soundboard volume during call:',
      callMuteZero: '0% (Muted)',
      callActiveBadge: (src) => `In call (${src})`,
      callIdleBadge: 'Not in call',
    },
    logs: {
      title: 'Changelog, Play History & Logs',
      subtitle: 'EchoStatus release history, most played tracks, and local diagnostic logs.',
      tabChangelog: 'Changelog',
      tabHistory: 'Top Tracks',
      tabErrors: 'Error Logs',
      statsTitle: 'Playback Statistics',
      statsSummary: (p, t) => `${p} total plays across ${t} tracks`,
      emptyHistory: 'No plays recorded yet.',
      errorsTitle: 'Local Diagnostics (errors.log)',
      refresh: 'Refresh',
      clear: 'Clear',
      emptyErrors: 'No errors recorded.',
    },
    profile: {
      title: 'My Profile',
      subtitle: 'Switch between your live Discord profile or a custom profile saved locally on this device.',
      noActiveTitle: 'No active account selected',
      noActiveDesc: 'Select or add an account under Discord Accounts to view and customize the profile.',
      goAccounts: 'Go to Accounts',
      modeDiscord: 'Discord',
      modeCustom: 'Custom',
      discordModeTitle: 'Discord Mode (Synced)',
      discordModeDesc: 'Automatically displaying display name, handle, avatar, banner, and bio directly from Discord.',
      customModeTitle: 'Custom Profile (Device / Desktop)',
      customModeDesc: 'Set a local Desktop-only name, avatar, banner, and bio without changing your Discord account.',
      displayNameLabel: 'Desktop Display Name',
      displayNamePlaceholder: 'Name shown inside EchoStatus...',
      handleLabel: 'Handle (@)',
      handlePlaceholder: 'your_handle',
      aboutTitle: 'About Me / Bio',
      bioEmpty: 'No bio set yet.',
      uploadAvatar: 'Change Avatar',
      uploadBanner: 'Change Banner',
      bannerColorLabel: 'Banner Color',
      bioLabel: 'Profile Bio',
      bioPlaceholder: 'Write something about yourself...',
      saveProfile: 'Save Custom Profile',
      syncDiscord: 'Sync from Discord',
      restoreDiscord: 'Clear Custom Data',
      customActiveBadge: 'Custom',
      discordActiveBadge: 'Discord',
      connectedBadge: 'Online',
      disconnectedBadge: 'Offline',
      editFromSidebar: 'My Profile',
    },
    help: {
      langPt: 'Switches the entire Desktop interface and menus to Portuguese (BR).',
      langEn: 'Switches the entire Desktop interface and menus to English (EN).',
      loginUser: 'Enter the authorized username to unlock the EchoStatus dashboard.',
      loginPass: 'Enter the access password (protected with hashed authentication).',
      loginEye: 'Shows or hides the characters typed in the password box.',
      loginSubmit: 'Verifies credentials and launches the EchoStatus dashboard.',
      loginMinimize: 'Minimizes the login window to the taskbar.',
      loginClose: 'Closes the application completely right away.',
      navOverview: 'Main dashboard showing live playing track, synced lyrics, and engine logs.',
      navStatus: 'Real-time CPU/RAM graphs, Discord health matrix, Rich Presence status, and usage stats.',
      navLyrics: 'Displays full .lrc lyrics timeline, auto PT translation, and millisecond offset tuning.',
      navProfile: 'Complete profile system with instant Discord vs local Custom mode switch (avatar, banner, bio).',
      navChat: 'Encrypted real-time Community Chat (AES-256) to talk across EchoStatus Desktop and CMD.',
      navScreen: 'Record screens/games to disk or stream P2P live in Community Chat with unrestricted recording.',
      navMonitor: 'Track live voice calls, joins, leaves, mutes, and streams on EchoStatus and Discord Gateway.',
      navAppearance: 'Pick built-in themes, custom HEX colors, Gamer RGB glow cycling, and status extras.',
      navRpc: 'Configure Discord Rich Presence with live music/lyrics, custom images, clickable buttons, and live card preview.',
      navCloner: 'Clone Servers, Clone Profiles (excluding @username), Extract Server Icons/Emojis, and Backup Channels.',
      navPackage: 'Analyze your official Discord Data Package ZIP 100% offline: message counts, peak hours, games, and billing.',
      navAccounts: 'Manage Discord accounts stored securely with Windows DPAPI encryption.',
      navSettings: 'Configure Windows startup, CPU Saver, Stealth Mode, Auto-Pause timer, and CMD launcher.',
      navLogs: 'Browse EchoStatus version changelog, top played tracks, and local error diagnostics.',
      sidebarToggle: 'Collapses or expands the left sidebar menu for extra workspace width.',
      sidebarOpenCmd: 'Launches the lightweight classic CMD window and pauses Desktop sync to avoid conflicts.',
      sidebarAccountBtn: 'Opens the active profile quick preview drawer with instant account & profile-mode switching.',
      sidebarEditProfile: 'Jumps directly to My Profile to customize avatar, banner, bio, or switch modes.',
      sidebarManageAccounts: 'Opens Discord Accounts to add, activate, or remove saved profiles.',
      topSearch: 'Opens the Quick Command Palette (Ctrl+K) to jump to pages or trigger actions.',
      topStatusPill: 'Displays live connection status: Syncing, Online, Paused, or No Account.',
      topLock: 'Immediately locks the dashboard behind the username and password gate.',
      topTray: 'Hides the window into the system tray near the clock while keeping sync active.',
      topMinimize: 'Minimizes EchoStatus to the Windows taskbar.',
      topMaximize: 'Toggles between normal window size and maximized screen mode.',
      topClose: 'Quits EchoStatus completely and clears your Discord custom status immediately.',
      ovPauseResume: 'Pauses or resumes automatic lyrics syncing to your Discord custom status.',
      ovResync: 'Forces a fresh media poll and resynchronizes lyrics timing right now.',
      ovClearStatus: 'Immediately clears any custom status currently shown on your Discord.',
      ovBackground: 'Sends EchoStatus to the system tray near the clock, hiding the window while keeping lyrics sync active.',
      ovClearBlocked: 'Clears the pre-existing manual Discord status so lyrics sync can begin.',
      ovFullLyrics: 'Opens the complete timestamped lyrics timeline page for the current song.',
      ovEcoCard: 'Toggles CPU Saver mode on/off to reduce polling and background resource usage.',
      ovTranslatorCard: 'Toggles automatic Portuguese lyrics translation on or off.',
      lyrTranslatorBtn: 'Automatically translates non-Portuguese lyrics before displaying on Discord.',
      lyrResync: 'Reloads the track lyrics and re-aligns timing with current playback position.',
      lyrOffsetSlider: 'Manually shifts lyrics timing from -5000ms to +5000ms (negative = earlier, positive = later).',
      lyrOffsetStep: 'Nudges lyrics timing in small increments or resets offset back to 0ms.',
      lyrRemoveCustom: 'Deletes the saved manual lyrics for this track and reverts to automatic lookup.',
      lyrTabSearch: 'Searches lyrics across multiple online providers (LRCLIB, KuGou, NetEase, Lyrics.ovh).',
      lyrTabCustom: 'Opens the editor to paste .lrc or plain lyrics straight onto your Discord status.',
      lyrSearchTitle: 'Track title sent to the multi-source lyrics finder.',
      lyrSearchArtist: 'Artist name used to narrow down multi-source search results.',
      lyrSearchBtn: 'Queries LRCLIB, KuGou, NetEase and Lyrics.ovh in parallel and lists matching versions.',
      lyrApplyCandidate: 'Saves these lyrics for the active song and immediately shows them on your Discord profile.',
      lyrLoadCurrent: 'Copies currently loaded lyrics into the editor so you can tweak lines or timestamps.',
      lyrCustomTextarea: 'Paste .lrc lines ([mm:ss.xx] lyric) or plain verses (auto-distributed across song duration).',
      lyrSaveCustom: 'Saves pasted lyrics locally for this track and pushes them to your Discord profile.',
      notFoundSearch: 'Opens the Lyrics finder tab so you can try searching with a shorter or simpler title.',
      notFoundPaste: 'Opens the manual paste box directly so you can add lyrics to your Discord status.',
      notFoundDismiss: 'Closes this alert box for the current song.',
      profModeDiscord: 'Uses the official avatar, banner, display name, and bio synced directly from Discord.',
      profModeCustom: 'Activates your local Desktop profile saved on this PC (custom name, avatar, banner, bio).',
      profSyncDiscord: 'Fetches the latest avatar, banner, color, and bio directly from Discord API.',
      profClearCustom: 'Clears saved local custom overrides while keeping your Discord profile data intact.',
      profUploadAvatar: 'Selects an image from your PC (PNG, JPG, WebP, or GIF) for your Custom Desktop avatar.',
      profUploadBanner: 'Selects an image from your PC as your Custom Desktop profile header banner.',
      profBannerColor: 'Sets a solid background color for the banner when no custom image is uploaded.',
      profDisplayName: 'Sets the custom display name shown in the sidebar and Desktop profile card.',
      profHandle: 'Sets the @ handle shown underneath your Custom Desktop display name.',
      profBio: 'Short About Me text (up to 190 chars) shown on your Custom Desktop profile card.',
      profSaveCustom: 'Saves display name, handle, banner color, and bio to your local Custom profile.',
      accNameInput: 'Short nickname to identify this profile inside EchoStatus (e.g., Main).',
      accTokenInput: 'Paste your Discord User Token; validated via Discord API and encrypted via Windows DPAPI.',
      accSaveBtn: 'Validates token with Discord, imports avatar/banner/bio, and activates immediately.',
      accActivateBtn: 'Switches the active Discord account used for syncing status lyrics.',
      accRemoveBtn: 'Deletes this saved account from the encrypted vault (asks confirmation first).',
      appPresetCard: 'Applies this color preset live across both Desktop UI and CMD console theme.',
      appAccentHex: 'Picks the primary HEX highlight color used for interface accents.',
      appSecondaryHex: 'Picks the HEX glow color used for neon borders, progress bar, and highlights.',
      appRgbToggle: 'Enables continuous rainbow neon color cycling (Gamer RGB) across UI accents.',
      appRgbSpeed: 'Controls rainbow color cycling speed in Gamer RGB mode (1 to 10).',
      appSaveColors: 'Saves custom HEX colors and RGB preferences to shared EchoStatus theme config.',
      appExtraCounter: 'Appends [Nx] counter showing how many times you have played the current song.',
      appExtraTimezone: 'Appends your subtle local clock/timezone alongside the synced Discord lyric.',
      appExtraVisualizer: 'Shows animated equalizer bars (♪▂▄▆) pulsing with every lyric change.',
      setStartup: 'Registers EchoStatus Desktop in Windows Startup so it opens quickly on boot.',
      setEco: 'Slows SMTC polling frequency and UI ticks to save battery and CPU.',
      setStealth: 'Runs background mode completely hidden (no system tray icon near the clock).',
      setChatTranslate: 'Turns real-time automatic translation for incoming Community Chat messages on or off.',
      setChatTranslateLang: 'Chooses whether foreign messages in Chat get translated to Portuguese (PT) or English (EN).',
      setAutoPausePreset: 'Automatically pauses sync and clears Discord status after N minutes.',
      setAutoPauseCustom: 'Enter a custom duration in minutes (0 disables the auto-pause timer).',
      setOpenCmd: 'Opens EchoStatusCMD in a lightweight classic terminal using far less PC RAM.',
      setLock: 'Immediately locks the panel behind the username and password screen.',
      setQuit: 'Terminates all EchoStatus processes and clears your Discord custom status right away.',
      logTabChangelog: 'Lists improvements, fixes, and features across all EchoStatus releases.',
      logTabHistory: 'Displays your all-time playback totals and top played tracks ranking.',
      logTabErrors: 'Shows local diagnostic error log entries (errors.log) for troubleshooting.',
      logRefresh: 'Reloads changelog, playback ranking, and diagnostic log entries.',
      logClear: 'Clears all recorded lines inside the local errors.log file.',
      chatPresetRoom: 'Switches immediately to this shared EchoStatus chat room.',
      chatCopyInvite: 'Copies the room code, optional password, and CMD /sala command to clipboard.',
      chatSettingsToggle: 'Opens Private Encrypted Room fields, custom nickname, and relay URL settings.',
      chatRoomInput: 'Room code or channel slug (e.g., geral, my-crew). Everyone using the same code chats together.',
      chatPasswordInput: 'Secret passphrase used to derive an AES-256-CBC key and isolate the room topic.',
      chatJoinRoomBtn: 'Connects right away to the entered room code and passphrase.',
      chatNicknameInput: 'Optional display name for Chat (empty uses your active Discord/Custom profile name).',
      chatRelayInput: 'Base URL for any ntfy-compatible HTTP JSON streaming relay (defaults to https://ntfy.sh).',
      chatShareTrackBtn: 'Toggles showing your currently playing song inside sent chat messages.',
      chatSavePrefsBtn: 'Saves nickname, relay server, and Now Playing sharing preferences.',
      chatMessageInput: 'Write your message to broadcast live to everyone inside the room.',
      chatSendBtn: 'Encrypts and sends your message live to everyone in this room.',
      chatAutoTranslatePill: 'Quickly toggles automatic translation in Chat (synced with Settings).',
      chatMembersBtn: 'Opens the room members drawer with live screen streams, role badges (Owner/ADM/Staff), and moderation.',
      chatLockBtn: 'ADM and Owner can lock or unlock this room for regular members.',
      chatSlowMode: 'Sets a minimum delay in seconds between messages from regular members.',
      chatClearBtn: 'Clears recent chat messages for everyone in this room (ADM/Owner).',
      chatRoleSelect: 'Owner-only: assign or remove Staff, ADM, or Owner roles.',
      chatModAction: 'Executes moderation respecting strict Staff < ADM < Owner hierarchy.',
      chatDeleteMsg: 'Deletes this message for everyone in the room (requires higher role than sender).',
      screenRefreshSources: 'Refreshes available monitors, games, and open Windows applications.',
      screenOpenFolder: 'Opens Videos\\EchoStatus folder in Windows Explorer.',
      screenStartRec: 'Streams recording chunks straight to disk with minimal RAM overhead.',
      screenStopRec: 'Stops recording and finalizes your video file in Videos\\EchoStatus.',
      screenSnapshot: 'Saves a crisp PNG screenshot from your selected monitor or live friend feed.',
      screenShareLive: 'Broadcasts your screen live P2P to everyone in the active Community Chat room.',
      screenWatchFriend: 'Opens the live WebRTC screen viewer so you can watch and record a friend stream.',
      screenRecFriend: 'Records the live friend screen stream directly into Videos\\EchoStatus.',
      setUpdateRepo: 'Enter GitHub owner/repo hosting official EchoStatus.exe releases.',
      setUpdateCheck: 'Checks GitHub Releases now and downloads verified updates in the background.',
      setUpdateAuto: 'Enables or disables silent background update checks when EchoStatus starts.',
      setUpdateApply: 'Exits now and replaces EchoStatus.exe with the SHA-256 verified update.',
      setSyncFolder: 'Pick your synced OneDrive, Google Drive, or Dropbox folder for EchoStatusSync.enc.',
      setSyncSave: 'Saves the folder and protects your passphrase locally using Windows DPAPI.',
      setSyncAuto: 'Auto-pulls newer cloud settings on launch and pushes changes cleanly in background.',
      setSyncPush: 'Encrypts and writes your current non-secret preferences to EchoStatusSync.enc.',
      setSyncPull: 'Decrypts and applies preferences from EchoStatusSync.enc in the chosen folder.',
      setSyncForget: 'Removes sync settings on this PC without deleting the file in your cloud folder.',
      rpcToggle: 'Turns Discord Desktop Rich Presence activity card on or off.',
      rpcRestart: 'Restarts local Discord IPC named-pipe connection.',
      rpcSave: 'Saves and pushes all Rich Presence changes straight to Discord.',
      rpcLookupApp: 'Fetches official application name & icon from Discord for this Application ID.',
      setCallMute: 'Automatically mutes or lowers Soundboard playback whenever a Discord or Chat voice call is active.',
      setCallPause: 'Automatically pauses custom lyrics status updates while you are in a voice call.',
      setCallVolume: 'Chooses 0% full mute or reduced volume level for Soundboard during active calls.',
    },
    toasts: {
      accountConnected: (name) => `Account "${name}" connected!`,
      accountSelectError: 'Could not connect to that account.',
      switchedTo: (name) => `Switched to "${name}"`,
      openCmdDone: 'CMD version launched in a new window.',
      openCmdFail: 'Could not launch EchoStatus CMD.',
      syncPaused: 'Sync paused.',
      syncResumed: 'Sync resumed.',
      resyncDone: 'Lyrics resynced.',
      statusCleared: 'Discord status cleared!',
      statusClearFail: 'Could not clear status right now.',
      ecoOn: 'CPU Saver mode enabled.',
      ecoOff: 'CPU Saver mode disabled.',
      transOn: 'Auto Portuguese translation enabled.',
      transOff: 'Auto Portuguese translation disabled.',
      offsetSaved: (ms) => `Sync offset set to ${ms >= 0 ? `+${ms}` : ms} ms.`,
      fillAccountAndToken: 'Enter both a profile name and Discord token.',
      accountSaved: (name) => `Account "${name}" saved and connected!`,
      tokenInvalid: 'Failed to validate token with Discord.',
      accountRemoved: (name) => `Account "${name}" removed from vault.`,
      accountRemoveError: 'Failed to remove account.',
      themeApplied: (label) => `Theme "${label}" applied to Desktop and CMD!`,
      customColorsApplied: 'Custom colors applied!',
      statusFormatUpdated: 'Discord status format updated!',
      startupEnabled: 'Windows auto-start ENABLED.',
      startupDisabled: 'Windows auto-start disabled.',
      stealthOn: 'Stealth mode enabled.',
      stealthOff: 'Stealth mode disabled.',
      autoPauseOff: 'Auto-pause timer disabled.',
      autoPauseSet: (m) => `Auto-pause set to ${m} minutes.`,
      timerSaved: 'Timer saved!',
      configError: 'Error saving settings.',
      logsCleared: 'Cleared errors.log.',
      profileSaved: 'Custom Desktop profile saved on this device!',
      profileSynced: 'Avatar, banner & bio synced from Discord!',
      profileRestored: 'Cleared saved local custom profile data.',
      profileModeDiscord: 'Switched to live Discord profile mode.',
      profileModeCustom: 'Switched to local Custom Desktop profile mode.',
      profileError: 'Failed to update profile.',
      lyricsApplied: (source, lines) => `Lyrics applied (${lines} lines via ${source}) — now showing on Discord!`,
      lyricsRemoved: 'Saved lyrics removed. Reverted to automatic lookup.',
      lyricsSearchEmpty: 'Enter a track title before searching.',
      lyricsActionFail: 'Could not search or apply these lyrics right now.',
      lyricsPasteEmpty: 'Paste lyrics into the box before saving.',
      lyricsLoadedToEditor: 'Current lyrics copied into the editor.',
      chatJoined: (room) => `Joined room #${room}!`,
      chatInviteCopied: 'Room invite copied to clipboard!',
      chatPrefsSaved: 'Chat settings saved!',
      chatEmptyMsg: 'Type a message before sending.',
      chatSendFail: 'Could not send message right now.',
      chatTransOn: 'Auto-translate in Chat ENABLED!',
      chatTransOff: 'Auto-translate in Chat disabled (showing original text).',
      chatTransLangSet: (l) => `Chat translation language set to ${l.toUpperCase()}.`,
      updateConfigSaved: 'Auto-update settings saved!',
      updateInvalidRepo: 'Enter a valid GitHub repo as owner/repo.',
      updateUpToDate: (ver) => `EchoStatus v${ver} is already up to date.`,
      updateReady: (ver) => `Update v${ver} downloaded and verified! Ready to install.`,
      updateErrorToast: 'Could not check for updates right now.',
      syncConfigured: 'Cloud sync folder and passphrase saved!',
      syncPushed: 'Encrypted preferences pushed to folder!',
      syncPulled: 'Cloud preferences applied on this PC!',
      syncAutoPulled: 'Newer cloud preferences were applied automatically!',
      syncForgotten: 'Cloud sync unlinked on this PC.',
      syncMissingFields: 'Pick a folder and set a passphrase before syncing.',
      rpcSaved: 'Rich Presence saved & updated!',
      rpcEnabled: 'Discord Rich Presence enabled!',
      rpcDisabled: 'Discord Rich Presence disabled.',
      rpcRestarted: 'Discord Rich Presence IPC restarted!',
      rpcError: 'Could not find Discord Desktop IPC pipe.',
      callSaved: 'Voice call Auto-Mute settings saved!',
    },
  },
}

const BACKEND_TEXT_EN_MAP: Array<[string, string]> = [
  ['Aguardando musica...', 'Waiting for music...'],
  ['Nenhuma musica tocando', 'No track playing'],
  ['Nenhuma midia ativa no momento.', 'No active media detected right now.'],
  ['Musica pausada.', 'Track paused.'],
  ['Buscando letra sincronizada no LRCLIB...', 'Fetching synced lyrics from LRCLIB...'],
  ['Buscando letra em multiplas fontes...', 'Searching lyrics across multiple sources...'],
  ['Traduzindo letra para Portugues...', 'Translating lyrics to Portuguese...'],
  ['Pausado pelo usuario (aperte P para retomar)', 'Paused by user'],
  ['Pausado pelo usuario', 'Paused by user'],
  ['Temporizador atingido (aperte P para retomar)', 'Auto-pause timer reached'],
  ['Transferido para janela CMD (clique Retomar para usar aqui)', 'Handed off to CMD window (click Resume to use here)'],
  ['Status proprio detectado', 'Existing status detected'],
  ['Token expirado (401)', 'Expired token (401)'],
  ['Token do Discord expirado (401). Atualize a conta em Contas.', 'Discord token expired (401). Update it under Accounts.'],
  ['Status proprio ativo no Discord! Remova la ou clique Limpar.', 'Manual Discord status active! Clear it or click Clear Status.'],
  ['Aguardando login', 'Waiting for login'],
  ['Ativo', 'Active'],
  ['Pronto', 'Ready'],
  ['Conectando...', 'Connecting...'],
  ['Conectando na sala...', 'Joining room...'],
  ['Reconectando...', 'Reconnecting...'],
  ['Desconectado', 'Disconnected'],
  ['Conectado', 'Connected'],
  ['Voce foi banido desta sala pelo Dono.', 'You were banned from this room by the Owner.'],
  ['A sala esta trancada pela administracao.', 'This room is locked by admins.'],
  ['Usuario alvo nao encontrado nesta sala.', 'Target user not found in this room.'],
  ['Voce nao pode moderar alguem com cargo igual ou superior ao seu.', 'You cannot moderate a user with an equal or higher role.'],
  ['Apenas o cargo DONO pode atribuir ou remover cargos.', 'Only OWNER can assign or remove roles.'],
]

export function localizeBackendText(text: string | undefined, lang: Lang): string {
  if (!text || lang === 'pt') return text || ''
  for (const [ptVal, enVal] of BACKEND_TEXT_EN_MAP) {
    if (text === ptVal) return enVal
  }
  if (text.startsWith('Sem letra sincronizada — exibindo: ')) {
    return 'No synced lyrics — showing: ' + text.slice('Sem letra sincronizada — exibindo: '.length)
  }
  if (text.startsWith('Nao encontrei a letra — aperte [L] ou procure manualmente: ')) {
    return 'Lyrics not found automatically — search or paste manually: ' +
      text.slice('Nao encontrei a letra — aperte [L] ou procure manualmente: '.length)
  }
  if (text.startsWith('Letra via ')) {
    return 'Lyrics via ' + text.slice('Letra via '.length).replace(' versos)', ' lines)').replace(' verso)', ' line)')
  }
  if (text.endsWith(' versos carregados')) {
    return text.replace(' versos carregados', ' lines loaded')
  }
  if (text.startsWith('Conectado (@')) {
    return 'Connected (' + text.slice('Conectado ('.length)
  }
  if (text.startsWith('A senha foi trocada.')) {
    return text
      .replace('A senha foi trocada. Peca a nova senha no Discord:', 'Password was changed. Ask for the new password on Discord:')
      .replace('tentativa(s) restante(s)', 'attempt(s) left')
      .replace('acesso bloqueado por ', 'access locked for ')
  }
  if (text.startsWith('Usuario ou senha incorretos')) {
    return text.replace('Usuario ou senha incorretos', 'Incorrect username or password')
      .replace('tentativa(s) restante(s)', 'attempt(s) left')
  }
  if (text.startsWith('Credenciais invalidas. Acesso bloqueado por ')) {
    return text.replace('Credenciais invalidas. Acesso bloqueado por ', 'Invalid credentials. Access locked for ')
  }
  if (text.startsWith('Muitas tentativas')) {
    return 'Too many failed attempts. Please wait before trying again.'
  }
  if (text.includes('Informe usuario e senha') || text.includes('Informe')) {
    return 'Enter both username and password.'
  }
  if (text.startsWith('Token recusado pelo Discord')) {
    return 'Token rejected by Discord (401). Please double-check it.'
  }
  if (text.startsWith('Token muito curto')) {
    return 'Token is too short or invalid.'
  }
  if (text.startsWith('Ja existe uma conta com o nome ')) {
    return text.replace('Ja existe uma conta com o nome ', 'An account named ').replace('.', ' already exists.')
  }
  if (text.startsWith('Nome invalido')) {
    return 'Invalid profile name. Use letters, numbers, spaces or _ . - (1 to 40 chars).'
  }
  return text
}

/* Testes dos nucleos de auto-update e sincronizacao (rodar apos: npx tsc -p tsconfig.electron.json) */
const assert = require('assert')
const crypto = require('crypto')
const fs = require('fs')
const http = require('http')
const os = require('os')
const path = require('path')
const { spawnSync } = require('child_process')

const upd = require('../dist-electron/electron/updateCore.js')
const syn = require('../dist-electron/electron/syncCore.js')
const rpc = require('../dist-electron/electron/rpcCore.js')
const perf = require('../dist-electron/electron/perfCore.js')
const mov = require('../dist-electron/electron/musicOverlayCore.js')
const net = require('net')

const tmpRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'echo-core-'))
let passed = 0
function ok(name) {
  passed++
  console.log('[PASS] ' + name)
}

async function main() {
  // ---- versoes ----
  assert.strictEqual(upd.compareVersions('2.3.0', '2.2.0'), 1)
  assert.strictEqual(upd.compareVersions('v2.2.0', '2.2.0'), 0)
  assert.strictEqual(upd.compareVersions('2.10.0', '2.9.9'), 1)
  assert.strictEqual(upd.compareVersions('2.2', '2.2.1'), -1)
  assert.ok(upd.isNewerVersion('3.0.0', '2.99.99'))
  assert.ok(!upd.isNewerVersion('2.2.0', '2.2.0'))
  ok('compareVersions')

  // ---- repo + url ----
  assert.ok(upd.isValidRepo('dono/echostatus'))
  assert.ok(!upd.isValidRepo('dono'))
  assert.ok(!upd.isValidRepo('a/b/c'))
  assert.ok(!upd.isValidRepo('../x'))
  assert.ok(upd.isAllowedUrl('https://api.github.com/repos/a/b/releases/latest'))
  assert.ok(upd.isAllowedUrl('https://objects.githubusercontent.com/x'))
  assert.ok(!upd.isAllowedUrl('https://evil.com/EchoStatus.exe'))
  assert.ok(!upd.isAllowedUrl('https://github.com.evil.com/x'))
  assert.ok(!upd.isAllowedUrl('http://github.com/x'))
  assert.ok(!upd.isAllowedUrl('http://127.0.0.1:1/x'))
  assert.ok(upd.isAllowedUrl('http://127.0.0.1:1/x', { allowLocalHttp: true }))
  ok('isValidRepo + isAllowedUrl')

  // ---- parse release ----
  const sha = 'a'.repeat(64)
  const r1 = upd.pickReleaseFromGithubJson({
    tag_name: 'v2.3.0',
    body: 'notas',
    assets: [{ name: 'EchoStatus.exe', browser_download_url: 'https://github.com/o/r/releases/download/v2.3.0/EchoStatus.exe', size: 5, digest: 'sha256:' + sha }],
  })
  assert.ok(r1 && r1.version === '2.3.0' && r1.sha256 === sha)
  const r2 = upd.pickReleaseFromGithubJson({
    tag_name: 'v2.3.0',
    body: 'Mudancas\nSHA256: ' + sha.toUpperCase(),
    assets: [{ name: 'EchoStatus.exe', browser_download_url: 'https://github.com/x' }],
  })
  assert.ok(r2 && r2.sha256 === sha)
  const r3 = upd.pickReleaseFromGithubJson({
    tag_name: 'v2.3.0',
    assets: [
      { name: 'EchoStatus.exe', browser_download_url: 'https://github.com/x' },
      { name: 'EchoStatus.exe.sha256', browser_download_url: 'https://github.com/x.sha256' },
    ],
  })
  assert.ok(r3 && r3.sha256 === '' && r3.sha256AssetUrl.endsWith('.sha256'))
  assert.strictEqual(upd.pickReleaseFromGithubJson({ tag_name: 'v9', draft: true, assets: [] }), null)
  assert.strictEqual(upd.pickReleaseFromGithubJson({ tag_name: 'v9', assets: [{ name: 'Outro.zip', browser_download_url: 'https://github.com/x' }] }), null)
  ok('pickReleaseFromGithubJson')

  // ---- criptografia de sincronizacao ----
  const bundle = JSON.stringify({ v: 1, theme: { AccentHex: '#112233' }, nome: 'acentuação ✓' })
  const enc = syn.encryptBundle(bundle, 'senha-forte', 1700000000000)
  assert.ok(!enc.includes('acentua') && !enc.includes('#112233'), 'texto nao pode vazar')
  assert.strictEqual(syn.readEnvelopeMeta(enc).updatedAtMs, 1700000000000)
  const dec = syn.decryptBundle(enc, 'senha-forte')
  assert.strictEqual(dec.bundleJson, bundle)
  assert.throws(() => syn.decryptBundle(enc, 'senha-errada'), (e) => e.code === 'wrong-password')
  const tampered = JSON.parse(enc)
  tampered.updatedAtMs += 1
  assert.throws(() => syn.decryptBundle(JSON.stringify(tampered), 'senha-forte'), (e) => e.code === 'wrong-password')
  assert.throws(() => syn.decryptBundle('lixo', 'x'), (e) => e.code === 'corrupt')
  ok('encrypt/decrypt (senha errada, adulteracao, corrompido)')

  // ---- SyncStore ----
  const folder = path.join(tmpRoot, 'nuvem')
  fs.mkdirSync(folder)
  const codec = {
    encryptSecret: (p) => Buffer.from(p, 'utf8').toString('base64'),
    decryptSecret: (e) => Buffer.from(e, 'base64').toString('utf8'),
  }
  const store = new syn.SyncStore({ dataDir: path.join(tmpRoot, 'dataA'), ...codec })
  assert.throws(() => store.push('{}', 'h'), (e) => e.code === 'not-configured')
  store.configure({ folder, password: 'abc123' })
  assert.strictEqual(store.getConfig().fileExists, false)
  assert.throws(() => store.pull(), (e) => e.code === 'no-file')
  const p1 = store.push(bundle, 'hash1', 1000)
  assert.strictEqual(p1.updatedAtMs, 1000)
  const cfgA = store.getConfig()
  assert.ok(cfgA.fileExists && cfgA.remoteUpdatedAtMs === 1000 && cfgA.lastPushedHash === 'hash1')
  // segundo "PC" com a mesma pasta e senha
  const storeB = new syn.SyncStore({ dataDir: path.join(tmpRoot, 'dataB'), ...codec })
  storeB.configure({ folder, password: 'abc123' })
  assert.strictEqual(storeB.pull().bundleJson, bundle)
  const storeC = new syn.SyncStore({ dataDir: path.join(tmpRoot, 'dataC'), ...codec })
  storeC.configure({ folder, password: 'outra' })
  assert.throws(() => storeC.pull(), (e) => e.code === 'wrong-password')
  store.push(bundle + ' ', 'hash2', 2000)
  assert.ok(fs.existsSync(path.join(folder, syn.SYNC_FILE_NAME + '.bak')), 'backup do arquivo anterior')
  assert.throws(() => store.configure({ folder: path.join(tmpRoot, 'nao-existe') }), (e) => e.code === 'io')
  const semSeguro = new syn.SyncStore({ dataDir: path.join(tmpRoot, 'dataD'), encryptSecret: null, decryptSecret: null })
  assert.throws(() => semSeguro.configure({ folder, password: 'x' }), (e) => e.code === 'io')
  const reload = new syn.SyncStore({ dataDir: path.join(tmpRoot, 'dataA'), ...codec })
  assert.ok(reload.getConfig().hasPassword && reload.getConfig().folder === folder, 'config persiste')
  ok('SyncStore (push/pull entre 2 PCs, senha errada, backup, persistencia)')

  // ---- script de aplicar update (executa de verdade, sem relancar) ----
  const dstDir = path.join(tmpRoot, 'app')
  fs.mkdirSync(dstDir)
  const dst = path.join(dstDir, 'EchoStatus.exe')
  const src = path.join(tmpRoot, 'novo.exe')
  fs.writeFileSync(dst, 'MZ-antigo')
  fs.writeFileSync(src, 'MZ-novo')
  const bat = path.join(tmpRoot, 'apply.cmd')
  fs.writeFileSync(bat, upd.buildApplyBatch({ src, dst, relaunch: false }), 'ascii')
  const run = spawnSync('cmd.exe', ['/c', bat], { timeout: 20000 })
  assert.strictEqual(fs.readFileSync(dst, 'utf8'), 'MZ-novo', 'exe trocado')
  assert.strictEqual(fs.readFileSync(dst + '.bak', 'utf8'), 'MZ-antigo', 'backup do exe antigo')
  assert.ok(!fs.existsSync(src), 'arquivo novo movido')
  assert.ok(run.status === 0 || run.status === null)
  ok('buildApplyBatch executado de verdade (troca + .bak)')

  // ---- UpdateManager ponta a ponta com servidor GitHub falso ----
  const exeBytes = Buffer.concat([Buffer.from('MZ'), crypto.randomBytes(300000)])
  const exeSha = crypto.createHash('sha256').update(exeBytes).digest('hex')
  let scenario = 'ok'
  const server = http.createServer((req, res) => {
    const base = 'http://127.0.0.1:' + server.address().port
    if (req.url === '/repos/dono/echo/releases/latest') {
      const body = {
        tag_name: scenario === 'same' ? 'v2.2.0' : 'v2.3.0',
        body: 'Novidades',
        assets: [
          {
            name: 'EchoStatus.exe',
            browser_download_url: base + '/redirect',
            size: exeBytes.length,
            digest: scenario === 'nohash' ? undefined : 'sha256:' + (scenario === 'badhash' ? 'b'.repeat(64) : exeSha),
          },
        ],
      }
      res.writeHead(200, { 'Content-Type': 'application/json' })
      res.end(JSON.stringify(body))
    } else if (req.url === '/redirect') {
      res.writeHead(302, { Location: base + '/file' })
      res.end()
    } else if (req.url === '/file') {
      res.writeHead(200, { 'Content-Length': exeBytes.length })
      res.end(exeBytes)
    } else {
      res.writeHead(404)
      res.end()
    }
  })
  await new Promise((r) => server.listen(0, '127.0.0.1', r))
  const base = 'http://127.0.0.1:' + server.address().port

  const fakeExe = path.join(tmpRoot, 'inst', 'EchoStatus.exe')
  fs.mkdirSync(path.dirname(fakeExe), { recursive: true })
  fs.writeFileSync(fakeExe, 'MZ-instalado')
  const events = []
  const spawned = []
  const mk = (dir) =>
    new upd.UpdateManager({
      dataDir: path.join(tmpRoot, dir),
      currentVersion: '2.2.0',
      exePath: fakeExe,
      defaultRepo: '',
      emit: (s) => events.push(s.phase),
      apiBase: base,
      net: { allowLocalHttp: true },
      spawnApply: (b) => spawned.push(b),
      relaunchAfterApply: false,
    })

  const m0 = mk('um0')
  assert.strictEqual(m0.getState().phase, 'disabled')
  m0.setConfig({ repo: 'dono/echo' })
  assert.strictEqual(m0.getState().phase, 'idle')

  scenario = 'same'
  assert.strictEqual((await m0.checkNow()).phase, 'uptodate')

  scenario = 'nohash'
  let st = await m0.checkNow()
  assert.strictEqual(st.phase, 'error')
  assert.ok(/SHA-256/.test(st.error), 'recusa sem hash')

  scenario = 'badhash'
  st = await m0.checkNow()
  assert.strictEqual(st.phase, 'error')
  assert.ok(/nao confere/.test(st.error))
  assert.ok(!fs.existsSync(path.join(tmpRoot, 'um0', 'updates', 'EchoStatus-2.3.0.exe')), 'descarta arquivo adulterado')

  scenario = 'ok'
  st = await m0.checkNow()
  assert.strictEqual(st.phase, 'ready', st.error)
  assert.strictEqual(st.latestVersion, '2.3.0')
  assert.ok(events.includes('downloading') && events.includes('checking'))
  assert.ok(m0.applyOnQuitIfReady())
  assert.strictEqual(spawned.length, 1)
  const batText = fs.readFileSync(spawned[0], 'utf8')
  assert.ok(batText.includes(fakeExe) && batText.includes('EchoStatus-2.3.0.exe'))
  assert.ok(!batText.includes('start ""'), 'nao relanca ao sair normalmente')
  assert.ok(m0.applyNow() && spawned.length === 1, 'nao aplica duas vezes')
  ok('UpdateManager: disabled/uptodate/sem hash/hash errado/download com redirect/aplicar ao fechar')

  // reabrir o app sem ter aplicado: o update baixado continua pendente (e applyNow(true) relanca)
  const spawnedRelaunch = []
  const mkRelaunch = (dir) =>
    new upd.UpdateManager({
      dataDir: path.join(tmpRoot, dir),
      currentVersion: '2.2.0',
      exePath: fakeExe,
      defaultRepo: '',
      emit: () => {},
      apiBase: base,
      net: { allowLocalHttp: true },
      spawnApply: (b) => spawnedRelaunch.push(b),
      relaunchAfterApply: false,
    })
  const mPending = (() => {
    const dir = path.join(tmpRoot, 'um1')
    const first = mkRelaunch('um1')
    first.setConfig({ repo: 'dono/echo' })
    return { dir, first }
  })()
  scenario = 'ok'
  await mPending.first.checkNow()
  assert.strictEqual(mPending.first.getState().phase, 'ready')
  const reopened = mkRelaunch('um1')
  assert.strictEqual(reopened.getState().phase, 'ready', 'update pendente restaurado')
  assert.ok(reopened.applyNow(true) && spawnedRelaunch.length === 1)
  assert.ok(fs.readFileSync(spawnedRelaunch[0], 'utf8').includes('start "" "%DST%"'), 'applyNow(true) relanca app')
  // app ja atualizado: pendencia some
  const updated = new upd.UpdateManager({
    dataDir: path.join(tmpRoot, 'um1'),
    currentVersion: '2.3.0',
    exePath: fakeExe,
    defaultRepo: 'dono/echo',
    emit: () => {},
  })
  assert.notStrictEqual(updated.getState().phase, 'ready')
  ok('UpdateManager: restaura pendente / relanca / limpa apos atualizar')

  // ---- Rich Presence (rpcCore + named pipe IPC simulado) ----
  assert.strictEqual(
    rpc.resolveRpcPlaceholders('{{musica}} - /v{{versao}}', '2.3.0', {
      isPlaying: true,
      paused: false,
      trackName: 'Numb',
    }),
    'Numb - /v2.3.0',
  )
  const pipeName = '\\\\?\\pipe\\echo-test-rpc-' + process.pid + '-' + Date.now()
  const receivedFrames = []
  const pipeServer = net.createServer((sock) => {
    const parser = new rpc.IpcFrameParser()
    sock.on('data', (chunk) => {
      for (const frame of parser.push(chunk)) {
        receivedFrames.push(frame)
        if (frame.op === 0) {
          sock.write(
            rpc.encodeIpcFrame(1, {
              cmd: 'DISPATCH',
              evt: 'READY',
              data: { user: { id: '999888777', username: 'EchoUser', avatar: 'abc123' } },
            }),
          )
        }
      }
    })
  })
  await new Promise((r) => pipeServer.listen(pipeName, r))
  const rpcEvents = []
  const rm = new rpc.RpcManager({
    dataDir: path.join(tmpRoot, 'rpc0'),
    currentVersion: '2.3.0',
    emit: (st) => rpcEvents.push(st),
    pipePaths: [pipeName],
    fetchAppInfo: async () => ({ name: 'EchoRPC', icon: 'https://cdn.example/icon.png' }),
    fetchArtwork: async (track) => (track === 'In The End' ? 'https://is1-ssl.mzstatic.com/cover600x600bb.jpg' : ''),
  })
  await rm.updateConfig({
    enabled: true,
    mode: 'music',
    useTrackArtwork: true,
    detalhes: 'Menu v{{versao}}',
    estado: 'Parado',
    botoes: [
      { label: 'Site', url: 'https://github.com/test' },
      { label: 'Ruim', url: 'javascript:alert(1)' },
    ],
  })
  rm.updateContext({
    isPlaying: true,
    paused: false,
    trackName: 'In The End',
    artistName: 'Linkin Park',
    albumName: 'Hybrid Theory',
    currentLyric: 'I tried so hard',
    progressMs: 12000,
    durationMs: 216000,
    currentPage: '/letras',
  })
  await new Promise((r) => setTimeout(r, 150))
  const stRpc = rm.getStatus()
  assert.ok(stRpc.connected && stRpc.ipcUser && stRpc.ipcUser.username === 'EchoUser')
  assert.strictEqual(stRpc.currentArtworkUrl, 'https://is1-ssl.mzstatic.com/cover600x600bb.jpg')
  const setFrames = receivedFrames.filter((f) => f.op === 1 && f.data && f.data.cmd === 'SET_ACTIVITY')
  assert.ok(setFrames.length >= 2)
  const lastAct = setFrames[setFrames.length - 1].data.args.activity
  assert.strictEqual(lastAct.details, 'In The End — Linkin Park')
  assert.strictEqual(lastAct.state, 'I tried so hard')
  assert.strictEqual(lastAct.assets.large_image, 'https://is1-ssl.mzstatic.com/cover600x600bb.jpg')
  assert.strictEqual(lastAct.assets.large_text, 'Hybrid Theory')
  assert.strictEqual(lastAct.buttons.length, 1, 'filtra URL invalida e mantem botao valido')
  assert.ok(lastAct.timestamps && lastAct.timestamps.end > lastAct.timestamps.start)
  await rm.destroy()
  await new Promise((r) => pipeServer.close(r))

  // testa fetchTrackArtwork HTTP mock iTunes + fallback Deezer
  const artServer = http.createServer((req, res) => {
    res.writeHead(200, { 'Content-Type': 'application/json' })
    if (req.url.startsWith('/itunes/')) {
      res.end(JSON.stringify({ results: [{ artworkUrl100: 'http://cdn.test/100x100bb.jpg' }] }))
    } else if (req.url.startsWith('/deezer/')) {
      res.end(JSON.stringify({ data: [{ album: { cover_big: 'https://dz.test/500x500.jpg' } }] }))
    } else {
      res.end('{}')
    }
  })
  await new Promise((r) => artServer.listen(0, '127.0.0.1', r))
  const artBase = 'http://127.0.0.1:' + artServer.address().port
  const itunesUrl = await rpc.fetchTrackArtwork('Numb (Official Video)', 'Linkin Park', { itunesBase: artBase + '/itunes' })
  assert.strictEqual(itunesUrl, 'https://cdn.test/600x600bb.jpg')
  const deezerUrl = await rpc.fetchTrackArtwork('Fallback Song', 'Artist Y', {
    itunesBase: artBase + '/empty',
    deezerBase: artBase + '/deezer',
  })
  assert.strictEqual(deezerUrl, 'https://dz.test/500x500.jpg')
  artServer.close()
  ok('RpcManager + Capa de Audio (iTunes/Deezer + fallback + album art no SET_ACTIVITY)')

  // ---- perfCore (Sala de Chamada por Codigo + Anti-Lag WebRTC) ----
  const codes = new Set()
  for (let i = 0; i < 20; i++) {
    const code = perf.generateCallRoomCode()
    assert.match(code, /^echo-[a-z2-9]{6}$/)
    assert.ok(!/[01oil]/.test(code.slice(5)), 'codigo nao deve conter caracteres ambiguos')
    codes.add(code)
  }
  assert.ok(codes.size >= 18)
  assert.strictEqual(perf.normalizeRoomCodeInput('  #ECHO-7K4M  '), 'echo-7k4m')
  assert.strictEqual(perf.formatRoomDisplayCode('#echo-7k4m'), 'ECHO-7K4M')

  const gm = perf.computeStreamEncodeProfile('game', '1080p', 60)
  assert.strictEqual(gm.maxWidth, 1280)
  assert.strictEqual(gm.maxHeight, 720)
  assert.strictEqual(gm.maxFramerate, 30)
  assert.strictEqual(gm.maxBitrateBps, 1_500_000)
  assert.strictEqual(gm.degradationPreference, 'maintain-framerate')

  const bal = perf.computeStreamEncodeProfile('balanced', '1080p', 60)
  assert.strictEqual(bal.maxFramerate, 45)
  assert.strictEqual(bal.maxBitrateBps, 2_800_000)

  const qm = perf.computeStreamEncodeProfile('quality', 'native', 60)
  assert.strictEqual(qm.maxWidth, undefined)
  assert.strictEqual(qm.maxFramerate, 60)
  assert.strictEqual(qm.maxBitrateBps, 5_000_000)

  // PTT + Mic Gain + Call Timer
  assert.ok(Array.isArray(perf.PTT_KEY_OPTIONS) && perf.PTT_KEY_OPTIONS.length >= 6)
  assert.strictEqual(perf.getPttVirtualKey('KeyV'), 0x56)
  assert.strictEqual(perf.getPttVirtualKey('Mouse4'), 0x05)
  assert.strictEqual(perf.getPttVirtualKey('Invalida'), 0x56)
  assert.strictEqual(perf.clampMicGain(-1), 0)
  assert.strictEqual(perf.clampMicGain(5), 2)
  assert.strictEqual(perf.clampMicGain(Number.NaN), 1)
  assert.strictEqual(perf.clampMicGain(1.356), 1.36)
  assert.strictEqual(perf.formatCallDuration(0), '00:00')
  assert.strictEqual(perf.formatCallDuration(65), '01:05')
  assert.strictEqual(perf.formatCallDuration(3665), '01:01:05')
  ok('PerfCore (Sala de Chamada, Anti-Lag, PTT, Ganho Mic e Cronometro)')

  // ---- rpcCore Auto-Game-RPC ----
  const gameAct = rpc.buildActivityPayload({
    config: {
      enabled: true,
      mode: 'music',
      applicationId: rpc.DEFAULT_APP_ID,
      nome: 'EchoStatus',
      detalhes: 'fallback',
      estado: 'fallback',
      imagemUrl: rpc.DEFAULT_IMAGE,
      imagemTexto: 'EchoStatus',
      smallImagemUrl: '',
      smallImagemTexto: '',
      showAvatarSmallImage: false,
      showElapsed: true,
      showMusicProgress: true,
      useTrackArtwork: false,
      botoes: [],
    },
    version: '2.6.0',
    startedAtMs: 1700000000000,
    ctx: {
      isPlaying: true,
      paused: false,
      trackName: 'Song A',
      artistName: 'Artist B',
      useGameRpc: true,
      activeGame: {
        detected: true,
        displayName: 'VALORANT',
        rpcDetails: 'Jogando VALORANT',
        rpcState: 'Na partida · Modo Jogo',
      },
    },
  })
  assert.strictEqual(gameAct.activity.details, 'Jogando VALORANT')
  assert.strictEqual(gameAct.activity.state, 'Na partida · Modo Jogo')
  ok('RpcCore Auto-Game-RPC (sobrescreve musica quando jogo detectado)')

  // ---- Auto-Update ZIP (EchoStatusDesktop.zip) ----
  const zipRel = upd.pickReleaseFromGithubJson(
    {
      tag_name: 'v2.6.0',
      body: 'Desktop ZIP',
      assets: [
        { name: 'EchoStatus.exe', browser_download_url: 'https://github.com/o/r/releases/download/v2.6.0/EchoStatus.exe', size: 10 },
        { name: 'EchoStatusDesktop.zip', browser_download_url: 'https://github.com/o/r/releases/download/v2.6.0/EchoStatusDesktop.zip', size: 20, digest: 'sha256:' + 'c'.repeat(64) },
      ],
    },
    ['EchoStatusDesktop.zip', 'EchoStatus.exe'],
  )
  assert.ok(zipRel && zipRel.assetKind === 'zip' && zipRel.assetName === 'EchoStatusDesktop.zip')

  const pkZipBytes = Buffer.concat([Buffer.from([0x50, 0x4b, 0x03, 0x04]), crypto.randomBytes(65536)])
  const pkZipSha = crypto.createHash('sha256').update(pkZipBytes).digest('hex')
  const tmpPkFile = path.join(tmpRoot, 'test-magic.zip')
  fs.writeFileSync(tmpPkFile, pkZipBytes)
  assert.ok(upd.looksLikeZipArchive(tmpPkFile))
  assert.ok(!upd.looksLikeZipArchive(fakeExe))

  const zipBatchText = upd.buildApplyZipBatch({
    zipSrc: path.join(tmpRoot, 'pkg.zip'),
    installDir: path.join(tmpRoot, 'DesktopDir'),
    relaunchExe: path.join(tmpRoot, 'DesktopDir', 'EchoStatus.exe'),
    relaunch: true,
  })
  assert.ok(zipBatchText.includes('Expand-Archive') && zipBatchText.includes('-Force') && zipBatchText.includes('DesktopDir'))

  const zipServer = http.createServer((req, res) => {
    const zb = 'http://127.0.0.1:' + zipServer.address().port
    if (req.url === '/repos/dono/echo/releases/latest') {
      res.writeHead(200, { 'Content-Type': 'application/json' })
      res.end(
        JSON.stringify({
          tag_name: 'v2.6.0',
          body: 'Atualizacao Desktop ZIP',
          assets: [
            {
              name: 'EchoStatusDesktop.zip',
              browser_download_url: zb + '/EchoStatusDesktop.zip',
              size: pkZipBytes.length,
              digest: 'sha256:' + pkZipSha,
            },
          ],
        }),
      )
    } else if (req.url === '/EchoStatusDesktop.zip') {
      res.writeHead(200, { 'Content-Length': pkZipBytes.length })
      res.end(pkZipBytes)
    } else {
      res.writeHead(404)
      res.end()
    }
  })
  await new Promise((r) => zipServer.listen(0, '127.0.0.1', r))
  const zipBase = 'http://127.0.0.1:' + zipServer.address().port
  const zipSpawned = []
  const deskInstallDir = path.join(tmpRoot, 'instDesktop')
  fs.mkdirSync(deskInstallDir, { recursive: true })
  const deskExe = path.join(deskInstallDir, 'EchoStatus.exe')
  fs.writeFileSync(deskExe, 'MZ-desktop')
  const umZip = new upd.UpdateManager({
    dataDir: path.join(tmpRoot, 'umZip'),
    currentVersion: '2.5.0',
    exePath: deskExe,
    installDir: deskInstallDir,
    preferZip: true,
    defaultRepo: 'dono/echo',
    emit: () => {},
    apiBase: zipBase,
    net: { allowLocalHttp: true },
    spawnApply: (b) => zipSpawned.push(b),
    relaunchAfterApply: false,
  })
  const zipState = await umZip.checkNow()
  assert.strictEqual(zipState.phase, 'ready', zipState.error)
  assert.strictEqual(zipState.latestVersion, '2.6.0')
  assert.ok(umZip.applyNow(true) && zipSpawned.length === 1)
  const appliedZipCmd = fs.readFileSync(zipSpawned[0], 'utf8')
  assert.ok(appliedZipCmd.includes('Expand-Archive') && appliedZipCmd.includes(deskInstallDir))
  assert.ok(appliedZipCmd.includes('.echo_version'), 'ZIP update batch deve registrar .echo_version')
  zipServer.close()
  ok('UpdateCore ZIP (EchoStatusDesktop.zip + PK check + Expand-Archive batch)')

  // ---- Auto-Update Fallback EXE em Desktop Descompactado (--force-extract) + Feed URL customizada ----
  const feedExeBytes = Buffer.concat([Buffer.from('MZ'), crypto.randomBytes(65536)])
  const feedExeSha = crypto.createHash('sha256').update(feedExeBytes).digest('hex')
  const feedServer = http.createServer((req, res) => {
    const fb = 'http://127.0.0.1:' + feedServer.address().port
    if (req.url && req.url.startsWith('/v1/update/latest')) {
      res.writeHead(200, { 'Content-Type': 'application/json' })
      res.end(
        JSON.stringify({
          tag_name: 'v2.9.5',
          body: 'Launcher update',
          assets: [
            {
              name: 'EchoStatus.exe',
              browser_download_url: fb + '/v1/update/download/EchoStatus.exe',
              size: feedExeBytes.length,
              digest: 'sha256:' + feedExeSha,
            },
          ],
        }),
      )
    } else if (req.url === '/v1/update/download/EchoStatus.exe') {
      res.writeHead(200, { 'Content-Length': feedExeBytes.length })
      res.end(feedExeBytes)
    } else {
      res.writeHead(404)
      res.end()
    }
  })
  await new Promise((r) => feedServer.listen(0, '127.0.0.1', r))
  const feedBase = 'http://127.0.0.1:' + feedServer.address().port
  const feedSpawned = []
  const loaderPath = path.join(tmpRoot, 'Downloads', 'EchoStatus.exe')
  const umFeed = new upd.UpdateManager({
    dataDir: path.join(tmpRoot, 'umFeed'),
    currentVersion: '2.8.0',
    exePath: deskExe,
    installDir: deskInstallDir,
    loaderExePath: loaderPath,
    preferZip: true,
    defaultRepo: '',
    getFeedUrl: async () => feedBase + '/v1/update/latest',
    emit: () => {},
    spawnApply: (b) => feedSpawned.push(b),
    relaunchAfterApply: false,
  })
  const feedSt = await umFeed.checkNow()
  assert.strictEqual(feedSt.phase, 'ready', feedSt.error)
  assert.strictEqual(feedSt.latestVersion, '2.9.5')
  assert.ok(umFeed.applyNow(true) && feedSpawned.length === 1)
  const appliedLauncherBat = fs.readFileSync(feedSpawned[0], 'utf8')
  assert.ok(
    appliedLauncherBat.includes('--force-extract'),
    'Atualizar com Launcher EXE no app descompactado deve usar --force-extract em vez de sobrescrever Electron EXE',
  )
  assert.ok(appliedLauncherBat.includes(loaderPath), 'Deve atualizar tambem o loader original se conhecido')
  feedServer.close()
  ok('UpdateCore AuthServer Feed + Launcher EXE --force-extract')

  // ---- MusicOverlayCore (HUD Card + Floating Words / CS2 Legitimo) ----
  assert.strictEqual(mov.DEFAULT_MUSIC_OVERLAY_CONFIG.clickThrough, false, 'Media Player deve iniciar destravado')
  assert.strictEqual(mov.DEFAULT_MUSIC_OVERLAY_CONFIG.autoOpenOnGame, false, 'Auto-abrir ao detectar jogo deve ser opcional (OFF)')

  const cfgClamp = mov.sanitizeMusicOverlayConfig({
    hudScale: 500,
    lyricsSizePct: 12,
    lyricsTopPct: 99,
    worldMode: 'invalido',
    fontMode: 'script',
    autoOpenOnGame: false,
  })
  assert.strictEqual(cfgClamp.hudScale, 160)
  assert.strictEqual(cfgClamp.lyricsSizePct, 60)
  assert.strictEqual(cfgClamp.lyricsTopPct, 45)
  assert.strictEqual(cfgClamp.worldMode, 'floating')
  assert.strictEqual(cfgClamp.fontMode, 'script')
  assert.strictEqual(cfgClamp.autoOpenOnGame, false)

  assert.strictEqual(mov.formatMediaAppLabel('SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify'), 'Spotify')
  assert.strictEqual(mov.formatMediaAppLabel('chrome.exe'), 'Chrome')
  assert.strictEqual(mov.formatTrackClock(105400), '01:45')
  assert.strictEqual(mov.interpolatePlaybackMs(10000, 180000, true, 1000, 1500), 10500)
  assert.strictEqual(mov.interpolatePlaybackMs(10000, 10200, true, 1000, 1500), 10200)
  assert.strictEqual(mov.interpolatePlaybackMs(10000, 180000, false, 1000, 2500), 10000)

  const sampleLines = [
    { timeMs: 1000, text: 'Tell me you love me' },
    { timeMs: 4500, text: 'Come back to haunt me' },
    { timeMs: 9000, text: 'Let me be myself' },
  ]
  const lBefore = mov.findActiveLyricState(sampleLines, 500)
  assert.strictEqual(lBefore.index, -1)
  assert.strictEqual(lBefore.nextIndex, 0)
  const lMid = mov.findActiveLyricState(sampleLines, 5200)
  assert.strictEqual(lMid.index, 1)
  assert.strictEqual(lMid.endMs, 9000)

  const chunks = mov.buildLyricWordChunks('Tell me you love me tonight')
  assert.ok(Array.isArray(chunks) && chunks.length >= 2 && chunks.join(' ') === 'Tell me you love me tonight')
  assert.deepStrictEqual(mov.splitLyricWords('♪  Come   back  to haunt me  '), ['Come', 'back', 'to', 'haunt', 'me'])
  assert.strictEqual(mov.computeWordChunkIndex(chunks.length, 1000, 4500, 1100), 0)
  assert.strictEqual(mov.computeWordChunkIndex(chunks.length, 1000, 4500, 4490), chunks.length - 1)
  assert.deepStrictEqual(mov.parseHexRgb('#FF5500'), [255, 85, 0])
  assert.deepStrictEqual(mov.parseHexRgb('bad'), [16, 185, 129])
  assert.ok(mov.resolveFontStyle('antique').fontFamily.includes('Palatino'))
  assert.strictEqual(mov.resolveFontStyle('italic').fontStyle, 'italic')
  ok('MusicOverlayCore (config, app label, clock/interpolacao, word chunks e fontes)')

  // ---- RpcCore Resolvedor de Imagens Externas (Pinterest / pin.it / Imgur / HTML og:image) ----
  const imgPageServer = http.createServer((req, res) => {
    const base = 'http://127.0.0.1:' + imgPageServer.address().port
    if (req.url === '/pin.it/abc') {
      res.writeHead(302, { Location: '/pin/998877' })
      res.end()
    } else if (req.url === '/pin/998877') {
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' })
      res.end(
        '<!doctype html><html><head>' +
          '<meta content="https://i.pinimg.com/736x/ab/cd/ef/demo_pin.jpg?v=1&amp;fmt=webp" property="og:image">' +
          '</head><body>Pin</body></html>',
      )
    } else if (req.url === '/pin/json-only') {
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' })
      res.end('<script>window.__DATA__="https://i.pinimg.com/originals/11/22/33/art_orig.png";</script>')
    } else if (req.url === '/direct-img') {
      res.writeHead(200, { 'Content-Type': 'image/png' })
      res.end(Buffer.from([137, 80, 78, 71]))
    } else if (req.url === '/blog/post') {
      // Atributos em ordem invertida + sem og:image: deve cair no <img> principal (ignorando logo)
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' })
      res.end(
        '<html><body>' +
          '<img class="site-logo" src="/static/logo.png" width="80" height="40">' +
          '<img alt="Arte principal" class="post-hero" width="1200" height="800" data-src="/uploads/arte_full.jpg" src="/lazy.gif">' +
          '</body></html>',
      )
    } else if (req.url === '/jsonld') {
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' })
      res.end(
        '<html><head><script type="application/ld+json">{"@type":"ImageObject","contentUrl":"https://cdn.example.org/img/ld_photo.webp"}</script></head></html>',
      )
    } else if (req.url === '/meta-reversed') {
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' })
      res.end('<html><head><meta content="https://cdn.example.org/og_rev.png" name="twitter:image"></head></html>')
    } else if (req.url === '/oembed-page') {
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' })
      res.end('<html><head><link rel="alternate" type="application/json+oembed" href="' + base + '/oembed.json"></head></html>')
    } else if (req.url === '/oembed.json') {
      res.writeHead(200, { 'Content-Type': 'application/json' })
      res.end(JSON.stringify({ type: 'photo', url: 'https://cdn.example.org/oembed_full.jpg' }))
    } else if (req.url === '/blocked') {
      res.writeHead(403, { 'Content-Type': 'text/html' })
      res.end('forbidden')
    } else {
      res.writeHead(404)
      res.end()
    }
  })
  await new Promise((r) => imgPageServer.listen(0, '127.0.0.1', r))
  const imgBase = 'http://127.0.0.1:' + imgPageServer.address().port
  assert.strictEqual(
    await rpc.resolveRpcImageUrl(imgBase + '/pin.it/abc', { allowLocalHttp: true }),
    'https://i.pinimg.com/736x/ab/cd/ef/demo_pin.jpg?v=1&fmt=webp',
  )
  assert.strictEqual(
    await rpc.resolveRpcImageUrl(imgBase + '/pin/json-only', { allowLocalHttp: true }),
    'https://i.pinimg.com/originals/11/22/33/art_orig.png',
  )
  assert.strictEqual(
    await rpc.resolveRpcImageUrl(imgBase + '/direct-img', { allowLocalHttp: true }),
    imgBase + '/direct-img',
  )
  assert.strictEqual(await rpc.resolveRpcImageUrl('custom_discord_asset'), 'custom_discord_asset')
  ok('RpcCore Image Resolver (Pinterest, pin.it redirect, og:image e CDN direta)')

  // ---- Resolvedor universal: qualquer site (img principal, JSON-LD, meta invertida, oEmbed, wrappers) ----
  assert.strictEqual(
    await rpc.resolveRpcImageUrl(imgBase + '/blog/post', { allowLocalHttp: true }),
    imgBase + '/uploads/arte_full.jpg',
  )
  assert.strictEqual(
    await rpc.resolveRpcImageUrl(imgBase + '/jsonld', { allowLocalHttp: true }),
    'https://cdn.example.org/img/ld_photo.webp',
  )
  assert.strictEqual(
    await rpc.resolveRpcImageUrl(imgBase + '/meta-reversed', { allowLocalHttp: true }),
    'https://cdn.example.org/og_rev.png',
  )
  assert.strictEqual(
    await rpc.resolveRpcImageUrl(imgBase + '/oembed-page', { allowLocalHttp: true }),
    'https://cdn.example.org/oembed_full.jpg',
  )
  const blocked = await rpc.resolveRpcImageUrlDetailed(imgBase + '/blocked', { allowLocalHttp: true })
  assert.strictEqual(blocked.isDirectImage, false)
  assert.ok(blocked.reason && blocked.reason.includes('bloqueou'))
  assert.strictEqual(
    rpc.unwrapImageWrapperUrl(
      'https://www.google.com/imgres?imgurl=https%3A%2F%2Fexample.org%2Fa%2Fbig.jpg&imgrefurl=https%3A%2F%2Fexample.org',
    ),
    'https://example.org/a/big.jpg',
  )
  assert.strictEqual(
    rpc.unwrapImageWrapperUrl('https://github.com/user/repo/blob/main/assets/cover.png'),
    'https://raw.githubusercontent.com/user/repo/main/assets/cover.png',
  )
  assert.strictEqual(
    rpc.unwrapImageWrapperUrl('https://drive.google.com/file/d/1AbC_dEf/view?usp=sharing'),
    'https://drive.google.com/uc?export=view&id=1AbC_dEf',
  )
  assert.strictEqual(
    rpc.unwrapImageWrapperUrl('https://www.dropbox.com/s/abc123/foto.jpg?dl=0'),
    'https://www.dropbox.com/s/abc123/foto.jpg?raw=1',
  )
  assert.strictEqual(
    rpc.isDirectImageCdnUrl('https://echostatus-auth.onrender.com/v1/rpc/images/abcdef0123456789abcdef01.png'),
    true,
  )
  imgPageServer.close()
  ok('RpcCore Resolvedor Universal (qualquer site, JSON-LD, oEmbed, Google/GitHub/Drive/Dropbox, upload do PC)')

  server.close()
  console.log('\nCORE_TESTS_PASSED (' + passed + ' grupos)')
}

main()
  .catch((e) => {
    console.error('[FAIL]', e && e.stack ? e.stack : e)
    process.exitCode = 1
  })
  .finally(() => {
    try {
      fs.rmSync(tmpRoot, { recursive: true, force: true })
    } catch {
      // ignore
    }
  })

const fs = require('fs')
const path = require('path')

/**
 * Remove arquivos .pak de idiomas nao utilizados no Electron/Chromium,
 * mantendo apenas pt-BR e en-US para reduzir o tamanho do EchoStatus.exe
 * e acelerar a descompactacao na abertura.
 */
exports.default = async function afterPack(context) {
  const localesDir = path.join(context.appOutDir, 'locales')
  if (!fs.existsSync(localesDir)) return

  const keep = new Set(['pt-BR.pak', 'en-US.pak'])
  for (const file of fs.readdirSync(localesDir)) {
    if (file.endsWith('.pak') && !keep.has(file)) {
      fs.unlinkSync(path.join(localesDir, file))
    }
  }
}

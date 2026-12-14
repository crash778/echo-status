function normalizeKeyPrefix(prefix) {
  const clean = String(prefix || 'echostatus:auth').trim().replace(/:+$/, '')
  return clean || 'echostatus:auth'
}

export function createUpstashPersistence({
  url = process.env.UPSTASH_REDIS_REST_URL,
  token = process.env.UPSTASH_REDIS_REST_TOKEN,
  keyPrefix = process.env.ECHO_UPSTASH_PREFIX || 'echostatus:auth',
  fetchImpl = globalThis.fetch,
} = {}) {
  const cleanUrl = String(url || '').trim().replace(/\/+$/, '')
  const cleanToken = String(token || '').trim()
  if (!cleanUrl || !cleanToken) return null
  if (typeof fetchImpl !== 'function') {
    throw new Error('fetch indisponivel para conectar ao Upstash Redis.')
  }

  const prefix = normalizeKeyPrefix(keyPrefix)
  const dbKey = `${prefix}:db`
  const mailKey = `${prefix}:mail`
  const rpcImagePrefix = `${prefix}:rpcimg:`
  const RPC_IMAGE_TTL_SEC = 60 * 60 * 24 * 180

  async function execCommand(args, retries = 2) {
    let lastErr = null
    for (let attempt = 0; attempt <= retries; attempt++) {
      try {
        const res = await fetchImpl(cleanUrl, {
          method: 'POST',
          headers: {
            Authorization: `Bearer ${cleanToken}`,
            'Content-Type': 'application/json',
          },
          body: JSON.stringify(args),
        })
        const text = await res.text()
        let parsed = null
        try {
          parsed = text ? JSON.parse(text) : null
        } catch {
          parsed = null
        }
        if (!res.ok) {
          throw new Error((parsed && parsed.error) || `Upstash HTTP ${res.status}`)
        }
        if (parsed && typeof parsed.error === 'string' && parsed.error) {
          throw new Error(parsed.error)
        }
        return parsed ? parsed.result : null
      } catch (err) {
        lastErr = err
        if (attempt < retries) {
          await new Promise((r) => setTimeout(r, 150 * (attempt + 1)))
        }
      }
    }
    throw lastErr || new Error('Falha ao comunicar com Upstash Redis.')
  }

  return {
    dbKey,
    mailKey,
    async loadDb() {
      const raw = await execCommand(['GET', dbKey])
      if (raw == null || raw === '') return null
      if (typeof raw === 'object') return raw
      return JSON.parse(String(raw))
    },
    async saveDb(data) {
      await execCommand(['SET', dbKey, JSON.stringify(data)])
    },
    async loadMailConfig() {
      const raw = await execCommand(['GET', mailKey])
      if (raw == null || raw === '') return null
      if (typeof raw === 'object') return raw
      return JSON.parse(String(raw))
    },
    async saveMailConfig(cfg) {
      await execCommand(['SET', mailKey, JSON.stringify(cfg)])
    },
    async saveRpcImage(id, payload) {
      const cleanId = String(id || '').trim().toLowerCase()
      if (!cleanId) return
      await execCommand(['SET', `${rpcImagePrefix}${cleanId}`, JSON.stringify(payload), 'EX', String(RPC_IMAGE_TTL_SEC)])
    },
    async loadRpcImage(id) {
      const cleanId = String(id || '').trim().toLowerCase()
      if (!cleanId) return null
      const raw = await execCommand(['GET', `${rpcImagePrefix}${cleanId}`])
      if (raw == null || raw === '') return null
      if (typeof raw === 'object') return raw
      return JSON.parse(String(raw))
    },
  }
}

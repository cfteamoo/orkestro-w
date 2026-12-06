// Test fixtures written the way Orkestro Classic (the Electron app, cfteamoo/orkestro) writes its
// files: src/main/vault/crypto.ts, format.ts, store.ts and src/main/share.ts. The C# tests read
// them to prove that both apps understand each other's files.
//
// Every name, address, user and password here is made up.
//
//   cd tools/fixtures && npm install && node generate.mjs
//
// Salts and nonces are random, so the output changes on every run; the tests don't depend on it.

import { randomBytes, createCipheriv } from 'node:crypto'
import { writeFileSync, mkdirSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { hashRaw, Algorithm } from '@node-rs/argon2'

const out = join(dirname(fileURLToPath(import.meta.url)), '..', '..', 'tests', 'Orkestro.Core.Tests', 'Fixtures')
mkdirSync(out, { recursive: true })

const KDF = { memoryCost: 19456, timeCost: 2, parallelism: 1 }

function encrypt(text, key) {
  const iv = randomBytes(12)
  const c = createCipheriv('aes-256-gcm', key, iv)
  const ct = Buffer.concat([c.update(text, 'utf8'), c.final()])
  return { ct: ct.toString('base64'), iv: iv.toString('base64'), tag: c.getAuthTag().toString('base64') }
}

async function derive(password, kdf) {
  const raw = await hashRaw(Buffer.from(password, 'utf8'), {
    algorithm: Algorithm.Argon2id,
    memoryCost: kdf.memoryCost,
    timeCost: kdf.timeCost,
    parallelism: kdf.parallelism,
    salt: Buffer.from(kdf.salt, 'base64'),
    outputLen: 32
  })
  return Buffer.from(raw)
}

const write = (name, text) => writeFileSync(join(out, name), text)
const json = (o) => JSON.stringify(o, null, 2)

// ---- Argon2id vectors ----
const vectors = []
for (const [password, saltByte] of [['password', 1], ['пароль', 7], ['x', 255]]) {
  const kdf = { ...KDF, salt: Buffer.alloc(16, saltByte).toString('base64') }
  vectors.push({ password, ...kdf, key: (await derive(password, kdf)).toString('base64') })
}
write('argon2-vectors.json', json(vectors))

// ---- A file without a master password, with its key ----
const key = randomBytes(32)
write('classic-key.txt', key.toString('base64'))
const nodes = [
  { id: 'f-acme', kind: 'folder', name: 'Acme Labs', parentId: null, order: 0, gfx: 'auto' },
  { id: 'f-north', kind: 'folder', name: 'Склад Север', parentId: 'f-acme', order: 0, vpn: 'Example VPN', collapsed: true },
  {
    id: 'c-office', kind: 'rdp', name: 'Office PC', parentId: 'f-acme', order: 1,
    host: 'pc-07.example.test', port: 3389, username: 'admin', domain: 'EXAMPLE',
    password: encrypt('Rdp-Secret-1', key), highDpi: 'on', zoom: 125, nla: 'off', console: true,
    perf: { font: 'on' }, foreign: { rdm: { Name: 'Office PC' } }
  },
  {
    id: 'c-web', kind: 'ssh', name: 'web-01', parentId: 'f-north', order: 0,
    host: 'web-01.example.test', port: 2222, username: 'deploy', password: encrypt('Ssh-Secret-2', key),
    termTheme: 'light'
  },
  {
    id: 'c-files', kind: 'ftp', name: 'Files', parentId: null, order: 1,
    host: 'files.example.test', port: 21, username: 'upload', password: null, encryption: 'explicit'
  }
]
const trust = [{ kind: 'ssh', host: 'web-01.example.test', port: 2222, fingerprint: 'SHA256:AAAAexampleFingerprint', keyType: 'ssh-ed25519', savedAt: '2026-01-02T03:04:05.000Z' }]
write(
  'classic.orkestro',
  json({
    app: 'orkestro',
    schema: 2,
    kdf: null,
    sentinel: encrypt('orkestro-vault-ok', key),
    nodes,
    settings: { language: 'ru', sort: 'manual', backupKeep: 5, sidebarWidth: 300, futureSetting: { nested: true } },
    trust: encrypt(JSON.stringify(trust), key),
    futureTop: 42
  })
)

// ---- A file with a master password ----
const mkdf = { ...KDF, salt: randomBytes(16).toString('base64') }
const mkey = await derive('Master-Pass-3', mkdf)
write(
  'classic-master.orkestro',
  json({
    app: 'orkestro',
    schema: 2,
    kdf: mkdf,
    sentinel: encrypt('orkestro-vault-ok', mkey),
    nodes: [
      { id: 'c-db', kind: 'ssh', name: 'db-01', parentId: null, order: 0, host: 'db-01.example.test', port: 22, username: 'root', password: encrypt('Inner-4', mkey) }
    ],
    settings: { masterPassword: true },
    trust: null
  })
)

// ---- An .orkestro-share file ----
const entries = [
  { kind: 'folder', path: [], name: 'Acme Labs', extra: { gfx: 'auto' } },
  { kind: 'folder', path: ['Acme Labs'], name: 'Склад Север', extra: { vpn: 'Example VPN' } },
  {
    kind: 'rdp', path: ['Acme Labs'], name: 'Office PC', host: 'pc-07.example.test', port: 3389,
    username: 'admin', domain: 'EXAMPLE', password: 'Rdp-Secret-1', extra: { highDpi: 'on', console: true }
  },
  {
    kind: 'ssh', path: ['Acme Labs', 'Склад Север'], name: 'web-01', host: 'web-01.example.test', port: 2222,
    username: 'deploy', password: 'Ssh-Secret-2', extra: { termTheme: 'light' }
  }
]
const skdf = { ...KDF, salt: randomBytes(16).toString('base64') }
const skey = await derive('Share-Pass-5', skdf)
write('classic.orkestro-share', json({ app: 'orkestro-share', version: 1, kdf: skdf, data: encrypt(JSON.stringify({ entries }), skey) }))

console.log('Fixtures written to', out)

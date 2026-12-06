import { useEffect, useState } from 'react'
import type {
  ConnectionNode,
  TermTheme,
  GfxMode,
  PerfKey,
  ModKey,
  ModTarget,
  VpnMode,
  RdpResolution,
  RdpSound,
  FtpEncryption,
  RdpInputMode,
  TrustEntry
} from '@shared/model'
import { PERF_KEYS, MOD_KEYS, RDP_ZOOMS, FTP_ENCRYPTIONS, ftpPort } from '@shared/model'
import type { VpnService } from '@shared/vpn'
import { resolveGfx } from '@shared/rdp'
import { useStore } from '../store'
import { Modal, Card, Row, SegTabs, InheritedSelect, Select, RowLayoutProvider, Toggle } from './ui'
import { NodeIcon, EyeIcon, EyeOffIcon, CopyIcon } from '../icons'
import { useIconColor } from '../theme'
import {
  gfxOptions,
  perfLabel,
  MOD_LABEL,
  modOptions,
  resolutionOptions,
  depthOptions,
  soundOptions,
  inputOptions
} from './SettingsDialog'
import { useT } from '../i18n'
import { IS_WIN } from '../platform'

type TabId = 'general' | 'login' | 'display' | 'keyboard' | 'vpn'

/** Connection properties. Same height on every tab. */
export function ConnectionDialog({ node }: { node: ConnectionNode }) {
  const { updateNode, commitDraft, cancelDraft, openEditor } = useStore.getState()
  const isDraft = useStore((s) => s.draftId === node.id)
  const nodes = useStore((s) => s.nodes)
  const settings = useStore((s) => s.settings)
  const iconColor = useIconColor()
  const L = useT()
  const onOff = [
    { value: 'on' as const, label: L.common.on },
    { value: 'off' as const, label: L.common.off }
  ]
  const modLabel = (m: ModTarget) => modOptions(L).find((o) => o.value === m)?.label ?? m
  const [tab, setTab] = useState<TabId>('general')
  const [draft, setDraft] = useState<ConnectionNode>(node)
  const [newPassword, setNewPassword] = useState('')
  /** The password field was edited or revealed: its content is what gets saved (empty = no password). */
  const [pwTouched, setPwTouched] = useState(false)
  const [pwVisible, setPwVisible] = useState(false)
  const [saving, setSaving] = useState(false)
  // The list read last time is shown at once; a fresh one replaces it when it comes.
  const vpns = useStore((s) => s.vpnServices)
  useEffect(() => {
    useStore.getState().refreshVpns()
  }, [])

  const set = (k: string, v: unknown) => setDraft((d) => ({ ...d, [k]: v }) as ConnectionNode)

  const close = () => (isDraft ? cancelDraft() : openEditor(null))

  async function save() {
    setSaving(true)
    let password = draft.password
    if (pwTouched) password = newPassword ? await window.orkestro.vault.encrypt(newPassword) : null
    const name = draft.name.trim() || draft.host.trim() || draft.kind.toUpperCase()
    updateNode({ ...draft, name, password } as ConnectionNode)
    if (isDraft) commitDraft()
    else openEditor(null)
  }

  const portDefault = draft.kind === 'rdp' ? 3389 : draft.kind === 'ftp' ? ftpPort(draft.encryption) : 22

  const copy = (text: string, what: string) => {
    if (!text) return useStore.getState().showToast(L.toast.empty(what))
    void window.orkestro.app.copyText(text).then(() => useStore.getState().showToast(L.toast.copiedWhat(what)))
  }

  const currentPassword = async (): Promise<string> => {
    if (pwTouched) return newPassword
    if (!draft.password) return ''
    return (await window.orkestro.vault.reveal(draft.password)) ?? ''
  }

  const toggleReveal = async () => {
    if (!pwVisible && !pwTouched && draft.password) {
      setNewPassword(await currentPassword())
      setPwTouched(true)
    }
    setPwVisible((v) => !v)
  }

  // Inherited values for "Default (…)".
  const inheritedGfx = draft.parentId ? resolveGfx(nodes, draft.parentId, settings).value : settings.rdpGfx
  const folderVpn = (() => {
    let pid = draft.parentId
    while (pid) {
      const f = nodes.find((n) => n.id === pid)
      if (!f) break
      if (f.kind === 'folder' && f.vpn) return f.vpn
      pid = f.parentId
    }
    return null
  })()

  const tabs: { value: TabId; label: string }[] = [
    { value: 'general', label: L.conn.tabs.general },
    { value: 'login', label: L.conn.tabs.login },
    ...(draft.kind === 'rdp'
      ? ([
          { value: 'display', label: L.conn.tabs.display },
          { value: 'keyboard', label: L.conn.tabs.keyboard }
        ] as const)
      : []),
    { value: 'vpn', label: L.conn.tabs.vpn }
  ]

  return (
    <Modal
      width={600}
      height={540}
      onClose={close}
      onEnter={() => {
        if (!saving && draft.host.trim()) void save()
      }}
    >
      <div className="flex items-center gap-3 px-5 pb-3 pt-4">
        <NodeIcon kind={draft.kind} size={28} color={iconColor(draft.kind)} />
        <div className="min-w-0 flex-1">
          <div className="truncate text-[15px] font-semibold">
            {isDraft ? (draft.kind === 'rdp' ? L.conn.newRdp : draft.kind === 'ftp' ? L.conn.newFtp : L.conn.newSsh) : draft.name}
          </div>
          <div className="text-[11px]" style={{ color: 'var(--text-2)' }}>
            {draft.kind === 'rdp'
              ? 'Remote Desktop'
              : draft.kind === 'ftp'
                ? draft.encryption === 'sftp'
                  ? 'SFTP'
                  : draft.encryption === 'none'
                    ? 'FTP'
                    : 'FTPS'
                : 'SSH'}
          </div>
        </div>
      </div>
      <div className="flex justify-center px-5 pb-3">
        <SegTabs<TabId> value={tab} onChange={setTab} tabs={tabs} />
      </div>

      <RowLayoutProvider layout={{ control: 310 }}>
        <div className="min-h-0 flex-1 overflow-y-auto px-5 pt-1">
          {tab === 'general' && (
            <Card>
              <Row label={L.conn.name}>
                <input
                  autoFocus
                  className="mac-field w-full"
                  value={draft.name}
                  placeholder={L.conn.namePlaceholder}
                  onChange={(e) => set('name', e.target.value)}
                />
              </Row>
              <Row
                label={L.conn.address}
                hint={L.conn.addressHint}
                actions={
                  <IconButton title={L.conn.copyAddress} onClick={() => copy(draft.host, L.conn.addressWhat)}>
                    <CopyIcon size={14} />
                  </IconButton>
                }
              >
                <input
                  className="mac-field w-full"
                  value={draft.host}
                  placeholder="server.local"
                  onChange={(e) => set('host', e.target.value.trim())}
                />
              </Row>
              <Row label={L.conn.port} end>
                <input
                  className="mac-field w-[90px]"
                  inputMode="numeric"
                  value={draft.port}
                  onChange={(e) => {
                    const v = Number.parseInt(e.target.value.replace(/\D/g, ''), 10)
                    set('port', Number.isFinite(v) ? Math.min(v, 65535) : portDefault)
                  }}
                />
              </Row>
              {draft.kind === 'ftp' && (
                <>
                  <Row label={L.conn.encryption} hint={draft.encryption === 'none' ? L.conn.plainWarn : undefined}>
                    <Select<FtpEncryption>
                      value={draft.encryption}
                      onChange={(v) => {
                        // Follow the standard port when it was the standard one for the old protocol.
                        setDraft((d) =>
                          d.kind === 'ftp'
                            ? { ...d, encryption: v, port: d.port === ftpPort(d.encryption) ? ftpPort(v) : d.port }
                            : d
                        )
                      }}
                      options={FTP_ENCRYPTIONS.map((e) => ({ value: e, label: L.conn.encryptions[e] }))}
                    />
                  </Row>
                  <Row label={L.conn.startDir}>
                    <input
                      className="mac-field w-full"
                      value={draft.startDir ?? ''}
                      placeholder={L.conn.startDirPlaceholder}
                      onChange={(e) => set('startDir', e.target.value.trim() || undefined)}
                    />
                  </Row>
                </>
              )}
              {draft.kind === 'ssh' && (
                <Row label={L.conn.termTheme}>
                  <InheritedSelect<TermTheme>
                    value={draft.termTheme ?? 'default'}
                    inheritedLabel={L.settings.termThemes[settings.terminalTheme]}
                    onChange={(v) => set('termTheme', v)}
                    options={[
                      { value: 'app', label: L.settings.termThemes.app },
                      { value: 'dark', label: L.settings.termThemes.dark },
                      { value: 'light', label: L.settings.termThemes.light }
                    ]}
                  />
                </Row>
              )}
            </Card>
          )}

          {tab === 'login' && (
            <Card hint={L.conn.loginHint}>
              <Row
                label={L.conn.user}
                hint={draft.kind === 'ftp' && draft.encryption !== 'sftp' && !draft.username ? L.conn.anonymousHint : undefined}
                actions={
                  <IconButton title={L.conn.copyUser} onClick={() => copy(draft.username, L.conn.userWhat)}>
                    <CopyIcon size={14} />
                  </IconButton>
                }
              >
                <input
                  className="mac-field w-full"
                  value={draft.username}
                  placeholder={
                    draft.kind === 'rdp'
                      ? L.conn.userPlaceholderRdp
                      : draft.kind === 'ftp'
                        ? draft.encryption === 'sftp'
                          ? 'root'
                          : 'anonymous'
                        : 'root'
                  }
                  onChange={(e) => set('username', e.target.value)}
                />
              </Row>
              {draft.kind === 'rdp' && (
                <Row label={L.conn.domain} hint={L.conn.domainHint}>
                  <input className="mac-field w-full" value={draft.domain} onChange={(e) => set('domain', e.target.value)} />
                </Row>
              )}
              <Row
                actionsCount={2}
                label={L.conn.password}
                hint={
                  pwTouched
                    ? newPassword
                      ? undefined
                      : L.conn.pwWillDelete
                    : draft.password
                      ? L.conn.pwSaved
                      : L.conn.pwNotSaved
                }
                actions={
                  <>
                    <IconButton title={pwVisible ? L.conn.hidePw : L.conn.showPw} onClick={() => void toggleReveal()}>
                      {pwVisible ? <EyeOffIcon size={14} /> : <EyeIcon size={14} />}
                    </IconButton>
                    <IconButton title={L.conn.copyPw} onClick={() => void currentPassword().then((p) => copy(p, L.conn.pwWhat))}>
                      <CopyIcon size={14} />
                    </IconButton>
                  </>
                }
              >
                <input
                  type={pwVisible ? 'text' : 'password'}
                  className="mac-field w-full"
                  value={newPassword}
                  placeholder={!pwTouched && draft.password ? '••••••••' : ''}
                  onChange={(e) => {
                    setNewPassword(e.target.value)
                    setPwTouched(true)
                  }}
                />
              </Row>
            </Card>
          )}
          {tab === 'login' && draft.kind === 'rdp' && (
            <Card title={L.settings.sections.security}>
              <Row label={L.settings.certCheck} hint={L.settings.certCheckHint}>
                <InheritedSelect<'on' | 'off'>
                  value={draft.certCheck ?? 'default'}
                  inheritedLabel={settings.rdpCertCheck ? L.common.on : L.common.off}
                  onChange={(v) => set('certCheck', v === 'default' ? undefined : v)}
                  options={onOff}
                />
              </Row>
              <RememberedRow kind="tls" host={draft.host} port={draft.port || 3389} />
              <Row label={L.settings.nla} hint={L.settings.nlaHint}>
                <InheritedSelect<'on' | 'off'>
                  value={draft.nla ?? 'default'}
                  inheritedLabel={settings.rdpNla ? L.common.on : L.common.off}
                  onChange={(v) => set('nla', v === 'default' ? undefined : v)}
                  options={onOff}
                />
              </Row>
              <Row label={L.conn.console} hint={L.conn.consoleHint} end>
                <Toggle value={!!draft.console} onChange={(v) => set('console', v || undefined)} />
              </Row>
            </Card>
          )}

          {tab === 'login' && (draft.kind === 'ssh' || (draft.kind === 'ftp' && draft.encryption === 'sftp')) && (
            <Card title={L.settings.sections.security}>
              <Row label={L.settings.hostKeyCheck} hint={L.settings.hostKeyCheckHint}>
                <InheritedSelect<'on' | 'off'>
                  value={draft.hostKeyCheck ?? 'default'}
                  inheritedLabel={settings.sshHostKeyCheck ? L.common.on : L.common.off}
                  onChange={(v) => set('hostKeyCheck', v === 'default' ? undefined : v)}
                  options={onOff}
                />
              </Row>
              <RememberedRow kind="ssh" host={draft.host} port={draft.port || 22} />
            </Card>
          )}
          {tab === 'login' && draft.kind === 'ftp' && (draft.encryption === 'explicit' || draft.encryption === 'implicit') && (
            <Card title={L.settings.sections.security}>
              <Row label={L.settings.certCheck} hint={L.settings.ftpsCertCheckHint}>
                <InheritedSelect<'on' | 'off'>
                  value={draft.certCheck ?? 'default'}
                  inheritedLabel={settings.ftpsCertCheck ? L.common.on : L.common.off}
                  onChange={(v) => set('certCheck', v === 'default' ? undefined : v)}
                  options={onOff}
                />
              </Row>
              <RememberedRow kind="tls" host={draft.host} port={draft.port || ftpPort(draft.encryption)} />
            </Card>
          )}

          {tab === 'display' && draft.kind === 'rdp' && (
            <>
              <Card title={L.settings.graphics}>
                <Row label={L.settings.graphicsMode}>
                  <InheritedSelect<GfxMode>
                    value={draft.gfx ?? 'default'}
                    inheritedLabel={L.settings.gfx[inheritedGfx]}
                    onChange={(v) => set('gfx', v)}
                    options={gfxOptions(L)}
                  />
                </Row>
              </Card>
              <Card title={L.settings.display}>
                <Row label={L.settings.resolution}>
                  <InheritedSelect<RdpResolution>
                    value={draft.resolution ?? 'default'}
                    inheritedLabel={resolutionOptions(L).find((o) => o.value === settings.rdpResolution)?.label ?? ''}
                    onChange={(v) => set('resolution', v === 'default' ? undefined : v)}
                    options={resolutionOptions(L)}
                  />
                </Row>
                <Row label={L.settings.zoom}>
                  <InheritedSelect<string>
                    value={draft.zoom ? String(draft.zoom) : 'default'}
                    inheritedLabel={`${settings.rdpZoom}%`}
                    onChange={(v) => set('zoom', v === 'default' ? undefined : Number(v))}
                    options={RDP_ZOOMS.map((z) => ({ value: String(z), label: `${z}%` }))}
                  />
                </Row>
                <Row label={L.settings.colorDepth}>
                  <InheritedSelect<string>
                    value={draft.colorDepth ? String(draft.colorDepth) : 'default'}
                    inheritedLabel={L.settings.depth(settings.rdpColorDepth)}
                    onChange={(v) => set('colorDepth', v === 'default' ? undefined : Number(v))}
                    options={depthOptions(L)}
                  />
                </Row>
              </Card>
              <Card title={IS_WIN ? 'High DPI' : 'Retina'}>
                <Row label={IS_WIN ? 'High DPI' : 'High DPI (Retina)'}>
                  <InheritedSelect<'on' | 'off'>
                    value={draft.highDpi ?? 'default'}
                    inheritedLabel={settings.rdpHighDpi ? L.common.on : L.common.off}
                    onChange={(v) => set('highDpi', v === 'default' ? undefined : v)}
                    options={onOff}
                  />
                </Row>
              </Card>
              <Card title={L.settings.clipSound}>
                <Row label={L.settings.clipboard}>
                  <InheritedSelect<'on' | 'off'>
                    value={draft.clipboard ?? 'default'}
                    inheritedLabel={settings.rdpClipboard ? L.common.on : L.common.off}
                    onChange={(v) => set('clipboard', v === 'default' ? undefined : v)}
                    options={onOff}
                  />
                </Row>
                <Row label={L.settings.sound}>
                  <InheritedSelect<RdpSound>
                    value={draft.sound ?? 'default'}
                    inheritedLabel={L.settings.sounds[settings.rdpSound]}
                    onChange={(v) => set('sound', v === 'default' ? undefined : v)}
                    options={soundOptions(L)}
                  />
                </Row>
              </Card>
              <Card title={L.settings.performance}>
                {PERF_KEYS.map((k: PerfKey) => (
                  <Row key={k} label={perfLabel(L, k)}>
                    <InheritedSelect<'on' | 'off'>
                      value={draft.perf?.[k] ?? 'default'}
                      inheritedLabel={settings.rdpPerf[k] ? L.common.on : L.common.off}
                      onChange={(v) => {
                        const perf = { ...(draft.perf ?? {}) }
                        if (v === 'default') delete perf[k]
                        else perf[k] = v
                        set('perf', perf)
                      }}
                      options={onOff}
                    />
                  </Row>
                ))}
              </Card>
            </>
          )}

          {tab === 'keyboard' && draft.kind === 'rdp' && (
            <Card title={L.settings.rdpInput} hint={L.settings.rdpInputHint}>
              <Row label={L.settings.rdpInput}>
                <InheritedSelect<RdpInputMode>
                  value={draft.input ?? 'default'}
                  inheritedLabel={L.settings.rdpInputs[settings.rdpInput]}
                  onChange={(v) => set('input', v === 'default' ? undefined : v)}
                  options={inputOptions(L)}
                />
              </Row>
            </Card>
          )}
          {tab === 'keyboard' && draft.kind === 'rdp' && !IS_WIN && (
            <Card hint={L.conn.keyboardHint}>
              {MOD_KEYS.map((k: ModKey) => (
                <Row key={k} label={MOD_LABEL[k]}>
                  <InheritedSelect<ModTarget>
                    value={draft.mods?.[k] ?? 'default'}
                    inheritedLabel={modLabel(settings.rdpMods[k])}
                    onChange={(v) => {
                      const mods = { ...(draft.mods ?? {}) }
                      if (v === 'default') delete mods[k]
                      else mods[k] = v
                      set('mods', mods)
                    }}
                    options={modOptions(L)}
                  />
                </Row>
              ))}
            </Card>
          )}

          {tab === 'vpn' && (
            <Card hint={L.conn.vpnHint}>
              <Row label="VPN">
                <Select<VpnMode>
                  value={draft.vpnMode ?? 'folder'}
                  onChange={(v) => set('vpnMode', v)}
                  options={[
                    { value: 'folder', label: L.conn.vpnFolder(folderVpn) },
                    { value: 'none', label: L.conn.vpnNone },
                    { value: 'custom', label: L.conn.vpnCustom }
                  ]}
                />
              </Row>
              {draft.vpnMode === 'custom' && (
                <Row label={L.conn.vpnService} hint={vpns && vpns.length === 0 ? L.conn.noVpns : undefined}>
                  <VpnSelect services={vpns} value={draft.vpn ?? ''} onChange={(v) => set('vpn', v || undefined)} />
                </Row>
              )}
            </Card>
          )}
        </div>
      </RowLayoutProvider>

      <div className="flex justify-end gap-2 px-5 py-4">
        <button className="mac-button" onClick={close}>
          {L.common.cancel}
        </button>
        <button className="mac-button primary" disabled={saving || !draft.host.trim()} onClick={save}>
          {L.common.save}
        </button>
      </div>
    </Modal>
  )
}

export function VpnSelect({
  services,
  value,
  onChange,
  emptyLabel
}: {
  services: VpnService[] | null
  value: string
  onChange: (v: string) => void
  emptyLabel?: string
}) {
  const L = useT()
  const names = services?.map((s) => s.name) ?? []
  // Until the list comes (the first time only), the saved VPN is shown as it is.
  const loading = services === null
  const missing = value && !names.includes(value)
  return (
    <select value={value} onChange={(e) => onChange(e.target.value)} className="mac-field w-full">
      <option value="">{loading && !value ? L.common.loading : (emptyLabel ?? L.conn.choose)}</option>
      {missing && <option value={value}>{loading ? value : L.conn.notFound(value)}</option>}
      {names.map((n) => (
        <option key={n} value={n}>
          {n}
        </option>
      ))}
    </select>
  )
}

/** "Remembered 30.11.2026 · Forget" for a server whose certificate or key was accepted for good. */
function RememberedRow({ kind, host, port }: { kind: TrustEntry['kind']; host: string; port: number }) {
  const L = useT()
  const lang = useStore((s) => s.settings.language)
  const [entry, setEntry] = useState<TrustEntry | null>(null)
  useEffect(() => {
    let live = true
    if (!host) return setEntry(null)
    void window.orkestro.trust.get(kind, host, port).then((e) => live && setEntry(e))
    return () => {
      live = false
    }
  }, [kind, host, port])
  if (!entry) return null
  const date = new Date(entry.savedAt).toLocaleDateString(lang === 'ru' ? 'ru-RU' : 'en-GB')
  return (
    <Row label={L.conn.remembered(date)} hint={entry.fingerprint} end>
      <button
        className="mac-button"
        onClick={() => void window.orkestro.trust.forget(kind, host, port).then(() => setEntry(null))}
      >
        {L.conn.forget}
      </button>
    </Row>
  )
}

function IconButton({ title, onClick, children }: { title: string; onClick: () => void; children: React.ReactNode }) {
  return (
    <button
      type="button"
      title={title}
      onClick={onClick}
      className="flex h-[22px] w-[24px] items-center justify-center rounded-[4px] hover:bg-[var(--hover)]"
      style={{ color: 'var(--text-2)' }}
    >
      {children}
    </button>
  )
}

import { useEffect, useState } from 'react'
import type { FolderNode, GfxMode } from '@shared/model'
import { resolveGfx } from '@shared/rdp'
import { useStore } from '../store'
import { Modal, Card, Row, InheritedSelect, RowLayoutProvider } from './ui'
import { FolderIcon } from '../icons'
import { useIconColor } from '../theme'
import { gfxOptions } from './SettingsDialog'
import { useT } from '../i18n'
import { VpnSelect } from './ConnectionDialog'

/** Folder properties: graphics mode for RDP connections below it, and the folder's VPN. */
export function FolderDialog({ node }: { node: FolderNode }) {
  const nodes = useStore((s) => s.nodes)
  const settings = useStore((s) => s.settings)
  const iconColor = useIconColor()
  const L = useT()
  const [draft, setDraft] = useState<FolderNode>(node)
  // The list read last time is shown at once; a fresh one replaces it when it comes.
  const vpns = useStore((s) => s.vpnServices)
  useEffect(() => {
    useStore.getState().refreshVpns()
  }, [])

  const close = () => useStore.getState().openEditor(null)
  const save = () => {
    useStore.getState().updateNode({ ...draft, name: draft.name.trim() || node.name })
    close()
  }

  const inheritedGfx = draft.parentId ? resolveGfx(nodes, draft.parentId, settings).value : settings.rdpGfx
  const gfxLabel = L.settings.gfx[inheritedGfx]

  return (
    <Modal width={560} height={420} onClose={close} onEnter={save}>
      <div className="flex items-center gap-3 px-5 pb-3 pt-4">
        <FolderIcon size={28} color={iconColor('folder')} />
        <div className="truncate text-[15px] font-semibold">{draft.name}</div>
      </div>
      <RowLayoutProvider layout={{ control: 310 }}>
        <div className="min-h-0 flex-1 overflow-y-auto px-5 pt-1">
          <Card>
            <Row label={L.conn.name}>
              <input
                autoFocus
                className="mac-field w-full"
                value={draft.name}
                onChange={(e) => setDraft({ ...draft, name: e.target.value })}
              />
            </Row>
          </Card>
          <Card title="VPN" hint={L.folder.vpnHint}>
            <Row label={L.conn.vpnService} hint={vpns && vpns.length === 0 ? L.conn.noVpns : undefined}>
              <VpnSelect
                services={vpns}
                value={draft.vpn ?? ''}
                emptyLabel={L.conn.vpnNone}
                onChange={(v) => setDraft({ ...draft, vpn: v || undefined })}
              />
            </Row>
          </Card>
          <Card title="RDP" hint={L.folder.rdpHint}>
            <Row label={L.settings.graphicsMode}>
              <InheritedSelect<GfxMode>
                value={draft.gfx ?? 'default'}
                inheritedLabel={gfxLabel}
                onChange={(gfx) => setDraft({ ...draft, gfx })}
                options={gfxOptions(L)}
              />
            </Row>
          </Card>
        </div>
      </RowLayoutProvider>
      <div className="flex justify-end gap-2 px-5 py-4">
        <button className="mac-button" onClick={close}>
          {L.common.cancel}
        </button>
        <button className="mac-button primary" onClick={save}>
          {L.common.save}
        </button>
      </div>
    </Modal>
  )
}

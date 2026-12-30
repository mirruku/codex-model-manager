import { useState, type ReactNode } from 'react'
import { ChevronDownIcon } from './icons.tsx'

export interface SettingsTreeNode {
  id: string
  label: string
  children?: SettingsTreeNode[]
}

function parentIds(nodes: readonly SettingsTreeNode[]): string[] {
  const result: string[] = []
  for (const node of nodes) {
    if (!node.children || node.children.length === 0) continue
    result.push(node.id)
    result.push(...parentIds(node.children))
  }
  return result
}

export function findSettingsPath(
  nodes: readonly SettingsTreeNode[],
  id: string,
  trail: SettingsTreeNode[] = [],
): SettingsTreeNode[] | null {
  for (const node of nodes) {
    const next = [...trail, node]
    if (node.id === id) return next
    if (node.children && node.children.length > 0) {
      const found = findSettingsPath(node.children, id, next)
      if (found) return found
    }
  }
  return null
}

export function SettingsTree({
  nodes,
  selectedId,
  onSelect,
}: {
  nodes: readonly SettingsTreeNode[]
  selectedId: string
  onSelect: (id: string) => void
}): ReactNode {
  const [expanded, setExpanded] = useState<Set<string>>(() => new Set(parentIds(nodes)))

  const toggle = (id: string): void => {
    setExpanded(current => {
      const next = new Set(current)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
  }

  const renderNodes = (items: readonly SettingsTreeNode[], level: number): ReactNode =>
    items.map(node => {
      const hasChildren = Boolean(node.children && node.children.length > 0)
      if (!hasChildren) {
        const selected = node.id === selectedId
        return (
          <div
            key={node.id}
            className="settings-tree-item"
            role="treeitem"
            aria-level={level}
            aria-selected={selected}
          >
            <button
              type="button"
              className={`settings-tree-row is-leaf${selected ? ' is-selected' : ''}`}
              onClick={() => onSelect(node.id)}
            >
              <span className="settings-tree-dot" aria-hidden="true" />
              <span className="settings-tree-label">{node.label}</span>
            </button>
          </div>
        )
      }
      const open = expanded.has(node.id)
      return (
        <div
          key={node.id}
          className="settings-tree-item is-group"
          role="treeitem"
          aria-level={level}
          aria-expanded={open}
        >
          <button
            type="button"
            className="settings-tree-row is-parent"
            onClick={() => toggle(node.id)}
          >
            <ChevronDownIcon
              size={14}
              className={`settings-tree-chevron${open ? '' : ' is-collapsed'}`}
            />
            <span className="settings-tree-label">{node.label}</span>
          </button>
          {open ? (
            <div className="settings-tree-children" role="group">
              {renderNodes(node.children ?? [], level + 1)}
            </div>
          ) : null}
        </div>
      )
    })

  return (
    <div className="settings-tree" role="tree" aria-label="设置分类">
      {renderNodes(nodes, 1)}
    </div>
  )
}
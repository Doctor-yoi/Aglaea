import type { TreeSelectOption } from 'naive-ui'
import type { OrgNode } from 'aglaea-web-sdk'

/**
 * 把组织节点列表转换为树选择的选项。`isDisabled` 返回 true 的节点不可选，但仍显示以保持层级。
 */
export function orgTreeOptions(nodes: readonly OrgNode[], isDisabled: (node: OrgNode) => boolean):
  TreeSelectOption[] {
  const byParent = new Map<string | null, TreeSelectOption[]>()
  for (const node of nodes) {
    const option: TreeSelectOption = {
      key: node.id,
      label: node.name,
      disabled: !node.accessible || isDisabled(node),
    }
    byParent.set(node.parentId, [...(byParent.get(node.parentId) ?? []), option])
  }

  const attach = (option: TreeSelectOption): TreeSelectOption => {
    const children = byParent.get(option.key as string)
    return children ? { ...option, children: children.map(attach) } : option
  }

  return (byParent.get(null) ?? []).map(attach)
}

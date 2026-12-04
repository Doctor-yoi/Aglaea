import type { OrgNodeDto } from '@/api/components'
import { ListOrgNodes } from '@/api/services/Organization'

export interface OrgTreeNode extends OrgNodeDto {
  children: OrgTreeNode[]
}

export const orgKindLabels: Record<string, string> = {
  root: '根节点',
  school: '学校',
  grade: '年级',
  class: '班级',
  group: '分组',
}

export function getOrgKindLabel(kind: string) {
  return orgKindLabels[kind] ?? kind
}

function compareNodes(a: OrgNodeDto, b: OrgNodeDto) {
  return Number(a.sortOrder) - Number(b.sortOrder) || a.name.localeCompare(b.name, 'zh-CN')
}

/**
 * 当前用户可见的组织树。
 */
export const useOrgStore = defineStore('org', () => {
  const nodes = ref<OrgNodeDto[]>([])
  const loaded = ref(false)
  let loading: Promise<void> | null = null

  const byId = computed(() => new Map(nodes.value.map((n) => [n.id, n])))

  const tree = computed<OrgTreeNode[]>(() => {
    const map = new Map<string, OrgTreeNode>()
    nodes.value.forEach((n) => map.set(n.id, { ...n, children: [] }))
    const roots: OrgTreeNode[] = []
    for (const node of [...map.values()].sort(compareNodes)) {
      const parent = node.parentId ? map.get(node.parentId) : undefined
      if (parent) {
        parent.children.push(node)
      } else {
        roots.push(node)
      }
    }

    return roots
  })

  const rootId = computed(() => nodes.value.find((n) => n.parentId == null)?.id ?? null)

  function load(force = false): Promise<void> {
    if (loaded.value && !force) {
      return Promise.resolve()
    }

    loading ??= (async () => {
      try {
        nodes.value = await ListOrgNodes()
        loaded.value = true
      } finally {
        loading = null
      }
    })()
    return loading
  }

  function reset() {
    nodes.value = []
    loaded.value = false
  }

  /**
   * 从根节点到指定节点（含）的路径。
   */
  function pathOf(id: string | null | undefined): OrgNodeDto[] {
    const result: OrgNodeDto[] = []
    let node = id ? byId.value.get(id) : undefined
    while (node) {
      result.unshift(node)
      node = node.parentId ? byId.value.get(node.parentId) : undefined
    }

    return result
  }

  /**
   * 节点的完整名称，如“实验中学 / 高一 / 1 班”。
   */
  function displayPath(id: string | null | undefined, separator = ' / ') {
    const path = pathOf(id)
    return path.length ? path.map((n) => n.name).join(separator) : '未知节点'
  }

  /**
   * 判断 `id` 是否为 `ancestorId` 本身或其后代。
   */
  function isWithin(id: string, ancestorId: string) {
    return pathOf(id).some((n) => n.id === ancestorId)
  }

  return { nodes, loaded, byId, tree, rootId, load, reset, pathOf, displayPath, isWithin }
})

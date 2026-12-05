export interface DiffLine {
  kind: 'same' | 'add' | 'remove' | 'skip'
  text: string
  /**
   * 旧、新内容中的行号（从 1 开始）。
   */
  oldNo?: number
  newNo?: number
}

/**
 * 逐行对比（最长公共子序列），只保留变化处前后 `context` 行，其余折叠为 skip。
 * 行数过多时返回 null。
 */
export function diffLines(oldText: string, newText: string, context = 3, maxCells = 25_000_000): DiffLine[] | null {
  const a = oldText.split('\n')
  const b = newText.split('\n')

  // 去掉相同的首尾，缩小计算量。
  let start = 0
  while (start < a.length && start < b.length && a[start] === b[start]) start++
  let endA = a.length
  let endB = b.length
  while (endA > start && endB > start && a[endA - 1] === b[endB - 1]) {
    endA--
    endB--
  }

  const n = endA - start
  const m = endB - start
  if (n * m > maxCells) {
    return null
  }

  // lcs[i][j]：a[start+i..endA) 与 b[start+j..endB) 的最长公共子序列长度。
  const width = m + 1
  const lcs = new Uint32Array((n + 1) * width)
  for (let i = n - 1; i >= 0; i--) {
    for (let j = m - 1; j >= 0; j--) {
      lcs[i * width + j] = a[start + i] === b[start + j]
        ? lcs[(i + 1) * width + j + 1]! + 1
        : Math.max(lcs[(i + 1) * width + j]!, lcs[i * width + j + 1]!)
    }
  }

  const all: DiffLine[] = []
  for (let k = 0; k < start; k++) all.push({ kind: 'same', text: a[k]!, oldNo: k + 1, newNo: k + 1 })
  let i = 0
  let j = 0
  while (i < n || j < m) {
    if (i < n && j < m && a[start + i] === b[start + j]) {
      all.push({ kind: 'same', text: a[start + i]!, oldNo: start + i + 1, newNo: start + j + 1 })
      i++
      j++
    } else if (j < m && (i >= n || lcs[i * width + j + 1]! >= lcs[(i + 1) * width + j]!)) {
      all.push({ kind: 'add', text: b[start + j]!, newNo: start + j + 1 })
      j++
    } else {
      all.push({ kind: 'remove', text: a[start + i]!, oldNo: start + i + 1 })
      i++
    }
  }

  for (let k = 0; k < a.length - endA; k++) {
    all.push({ kind: 'same', text: a[endA + k]!, oldNo: endA + k + 1, newNo: endB + k + 1 })
  }

  // 折叠远离变化处的相同行。
  const keep: boolean[] = Array.from({ length: all.length }, () => false)
  all.forEach((line, idx) => {
    if (line.kind !== 'same') {
      for (let k = Math.max(0, idx - context); k <= Math.min(all.length - 1, idx + context); k++) keep[k] = true
    }
  })

  const result: DiffLine[] = []
  let skipped = 0
  all.forEach((line, idx) => {
    if (keep[idx]) {
      if (skipped) result.push({ kind: 'skip', text: `… ${skipped} 行相同 …` })
      skipped = 0
      result.push(line)
    } else {
      skipped++
    }
  })
  if (skipped) result.push({ kind: 'skip', text: `… ${skipped} 行相同 …` })
  return result
}

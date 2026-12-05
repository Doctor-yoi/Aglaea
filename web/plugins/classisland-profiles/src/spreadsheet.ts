/**
 * 表格解析与课表、科目的识别。SheetJS 只在导入页面按需加载。
 */
export type Table = string[][]

export interface Workbook {
  sheetNames: string[]
  sheets: Record<string, Table>
}

/**
 * 解码文本表格。先按 UTF-8（可带 BOM）严格解码，失败时按 GB18030 解码（国内 Excel 另存的 CSV 通常是 GBK）。
 */
export function decodeText(bytes: ArrayBuffer): string {
  try {
    return new TextDecoder('utf-8', { fatal: true }).decode(bytes)
  } catch {
    return new TextDecoder('gb18030').decode(bytes)
  }
}

const textExtensions = /\.(csv|tsv|txt)$/i

export async function readWorkbook(file: File): Promise<Workbook> {
  const XLSX = await import('xlsx')
  const bytes = await file.arrayBuffer()
  const book = textExtensions.test(file.name) || file.type.startsWith('text/')
    ? XLSX.read(decodeText(bytes), { type: 'string', dense: true, raw: true })
    : XLSX.read(bytes, { type: 'array', dense: true })
  const sheets: Record<string, Table> = {}
  for (const name of book.SheetNames) {
    const rows = XLSX.utils.sheet_to_json<unknown[]>(book.Sheets[name]!, { header: 1, raw: false, defval: '' })
    sheets[name] = rows.map((r) => r.map((c) => String(c ?? '').trim()))
  }

  return { sheetNames: book.SheetNames, sheets }
}

const weekDayPatterns: [RegExp, number][] = [
  [/^(周|星期|礼拜)?[一1]$|^mon(day)?$/i, 1],
  [/^(周|星期|礼拜)?[二2]$|^tue(s(day)?)?$/i, 2],
  [/^(周|星期|礼拜)?[三3]$|^wed(nesday)?$/i, 3],
  [/^(周|星期|礼拜)?[四4]$|^thu(rs(day)?)?$/i, 4],
  [/^(周|星期|礼拜)?[五5]$|^fri(day)?$/i, 5],
  [/^(周|星期|礼拜)?[六6]$|^sat(urday)?$/i, 6],
  [/^(周|星期|礼拜)?[日天7]$|^sun(day)?$/i, 0],
]

/**
 * 识别星期表头，如“周一”“星期二”“Mon”。
 */
export function parseWeekDay(text: string): number | null {
  const t = text.replace(/\s/g, '')
  // 只有数字时不当作星期，避免把节次列误认。
  if (/^\d$/.test(t)) {
    return null
  }

  return weekDayPatterns.find(([re]) => re.test(t))?.[1] ?? null
}

export interface TimetableLayout {
  headerRow: number
  /**
   * 星期 → 列号。
   */
  columns: Map<number, number>
  /**
   * 课程所在的行号，按节次排列。
   */
  rows: number[]
}

/**
 * 识别“行为节次、列为星期”的课表：找到含两个以上星期名称的表头行，其后至少有一格不为空的行依次作为各节课。
 */
export function detectTimetable(table: Table): TimetableLayout | null {
  for (let r = 0; r < Math.min(table.length, 20); r++) {
    const columns = new Map<number, number>()
    table[r]!.forEach((cell, c) => {
      const day = parseWeekDay(cell)
      if (day !== null && !columns.has(day)) {
        columns.set(day, c)
      }
    })
    if (columns.size >= 2) {
      const cols = [...columns.values()]
      const rows = table
        .map((_, i) => i)
        .filter((i) => i > r && cols.some((c) => table[i]![c]))
      return { headerRow: r, columns, rows }
    }
  }

  return null
}

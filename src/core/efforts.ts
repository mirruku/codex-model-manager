import { EFFORT_SEQUENCE } from './types.ts'

function effortRank(effort: string): number {
  const index = EFFORT_SEQUENCE.indexOf(effort as (typeof EFFORT_SEQUENCE)[number])
  return index >= 0 ? index : EFFORT_SEQUENCE.length
}

export function sortEfforts(efforts: readonly string[]): string[] {
  const unique = [...new Set(efforts.map(value => value.trim()).filter(Boolean))]
  return unique.sort((left, right) => effortRank(left) - effortRank(right) || left.localeCompare(right))
}

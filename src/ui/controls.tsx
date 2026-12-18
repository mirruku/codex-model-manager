import type { ReactNode } from 'react'
import { ChevronDownIcon } from './icons.tsx'

export function Switch({
  checked,
  onChange,
  disabled = false,
  labelId,
  ariaLabel,
}: {
  checked: boolean
  onChange: (checked: boolean) => void
  disabled?: boolean
  labelId?: string
  ariaLabel?: string
}): ReactNode {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      aria-labelledby={labelId}
      aria-label={ariaLabel}
      className="switch"
      disabled={disabled}
      onClick={() => onChange(!checked)}
    >
      <span className="switch-thumb" />
    </button>
  )
}

export interface SelectOption {
  value: string
  label: string
  disabled?: boolean
}

export function Select({
  id,
  value,
  options,
  onChange,
  disabled = false,
  ariaLabel,
}: {
  id?: string
  value: string
  options: readonly SelectOption[]
  onChange: (value: string) => void
  disabled?: boolean
  ariaLabel?: string
}): ReactNode {
  return (
    <span className={`select-wrap${disabled ? ' is-disabled' : ''}`}>
      <select
        id={id}
        className="select"
        value={value}
        disabled={disabled}
        aria-label={ariaLabel}
        onChange={event => onChange(event.target.value)}
      >
        {options.map(option => (
          <option key={option.value} value={option.value} disabled={option.disabled}>
            {option.label}
          </option>
        ))}
      </select>
      <ChevronDownIcon size={16} className="select-chevron" />
    </span>
  )
}

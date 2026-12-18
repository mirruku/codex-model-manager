import type { ReactNode, SVGProps } from 'react'

type IconProps = SVGProps<SVGSVGElement> & { size?: number }

function Icon({ size = 18, children, ...props }: IconProps & { children: ReactNode }): ReactNode {
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth={1.7}
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      focusable="false"
      {...props}
    >
      {children}
    </svg>
  )
}

export function PlusIcon(props: IconProps): ReactNode {
  return <Icon {...props}><path d="M12 5v14M5 12h14" /></Icon>
}

export function RefreshIcon(props: IconProps): ReactNode {
  return (
    <Icon {...props}>
      <path d="M20 11a8 8 0 0 0-14.8-3.2" />
      <path d="M4 5v4h4" />
      <path d="M4 13a8 8 0 0 0 14.8 3.2" />
      <path d="M20 19v-4h-4" />
    </Icon>
  )
}

export function FileIcon(props: IconProps): ReactNode {
  return (
    <Icon {...props}>
      <path d="M7 3h7l4 4v14H7z" />
      <path d="M14 3v5h4" />
      <path d="M10 13h5M10 17h5" />
    </Icon>
  )
}

export function TrashIcon(props: IconProps): ReactNode {
  return (
    <Icon {...props}>
      <path d="M4 7h16M9.5 7V5h5v2M6.5 7l.8 12h9.4l.8-12" />
      <path d="M10 11v4.5M14 11v4.5" />
    </Icon>
  )
}

export function EyeIcon(props: IconProps): ReactNode {
  return (
    <Icon {...props}>
      <path d="M2.5 12S6 6.3 12 6.3 21.5 12 21.5 12 18 17.7 12 17.7 2.5 12 2.5 12Z" />
      <circle cx="12" cy="12" r="2.7" />
    </Icon>
  )
}

export function EyeOffIcon(props: IconProps): ReactNode {
  return (
    <Icon {...props}>
      <path d="M4 4l16 16" />
      <path d="M9.8 6.6A9.6 9.6 0 0 1 12 6.3c6 0 9.5 5.7 9.5 5.7a16.5 16.5 0 0 1-2.7 3.3M14.5 14.5A2.7 2.7 0 0 1 9.5 9.5M6.1 8.2C3.8 9.8 2.5 12 2.5 12S6 17.7 12 17.7c1.2 0 2.3-.2 3.3-.5" />
    </Icon>
  )
}

export function XIcon(props: IconProps): ReactNode {
  return <Icon {...props}><path d="M6 6l12 12M18 6 6 18" /></Icon>
}

export function UndoIcon(props: IconProps): ReactNode {
  return (
    <Icon {...props}>
      <path d="M8.5 8H4.7V4.2" />
      <path d="M4.8 8.1A8 8 0 1 1 4 14" />
    </Icon>
  )
}

export function ChevronDownIcon(props: IconProps): ReactNode {
  return <Icon {...props}><path d="m7 10 5 5 5-5" /></Icon>
}

export function SettingsIcon(props: IconProps): ReactNode {
  return (
    <Icon {...props}>
      <path d="M12.22 2h-.44a2 2 0 0 0-2 2v.18a2 2 0 0 1-1 1.73l-.43.25a2 2 0 0 1-2 0l-.15-.08a2 2 0 0 0-2.73.73l-.22.38a2 2 0 0 0 .73 2.73l.15.1a2 2 0 0 1 1 1.72v.51a2 2 0 0 1-1 1.74l-.15.09a2 2 0 0 0-.73 2.73l.22.38a2 2 0 0 0 2.73.73l.15-.08a2 2 0 0 1 2 0l.43.25a2 2 0 0 1 1 1.73V20a2 2 0 0 0 2 2h.44a2 2 0 0 0 2-2v-.18a2 2 0 0 1 1-1.73l.43-.25a2 2 0 0 1 2 0l.15.08a2 2 0 0 0 2.73-.73l.22-.39a2 2 0 0 0-.73-2.73l-.15-.08a2 2 0 0 1-1-1.74v-.5a2 2 0 0 1 1-1.74l.15-.09a2 2 0 0 0 .73-2.73l-.22-.38a2 2 0 0 0-2.73-.73l-.15.08a2 2 0 0 1-2 0l-.43-.25a2 2 0 0 1-1-1.73V4a2 2 0 0 0-2-2z" />
      <circle cx="12" cy="12" r="3" />
    </Icon>
  )
}

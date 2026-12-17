import type * as React from 'react';

const stroke = {
  fill: 'none',
  stroke: 'currentColor',
  strokeLinecap: 'round' as const,
  strokeLinejoin: 'round' as const,
  strokeWidth: 1.6,
};

const glyphs = {
  today: <><rect height="13" rx="2" width="14" x="3" y="4.5" /><path d="M3 8.5h14M7 2.5v3M13 2.5v3" /><circle cx="10" cy="13" r="1.4" /></>,
} satisfies Record<string, React.ReactNode>;

export type IconKind = keyof typeof glyphs;

export function Icon({ kind }: { kind: IconKind }) {
  return (
    <svg aria-hidden="true" height="20" viewBox="0 0 20 20" width="20" {...stroke}>
      {glyphs[kind]}
    </svg>
  );
}

export function SunIcon() {
  return (
    <svg aria-hidden="true" height="20" viewBox="0 0 20 20" width="20" {...stroke}>
      <circle cx="10" cy="10" r="3.2" />
      <path d="M10 2.5v1.8M10 15.7v1.8M2.5 10h1.8M15.7 10h1.8M4.7 4.7l1.3 1.3M14 14l1.3 1.3M4.7 15.3 6 14M14 6l1.3-1.3" />
    </svg>
  );
}

export function MoonIcon() {
  return (
    <svg aria-hidden="true" height="20" viewBox="0 0 20 20" width="20" {...stroke}>
      <path d="M16.5 11.6A6.8 6.8 0 0 1 8.4 3.5a6.8 6.8 0 1 0 8.1 8.1Z" />
    </svg>
  );
}

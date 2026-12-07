import { useState } from 'react'
import type { ReactNode } from 'react'
import type { ProductType } from '@/shared/api/types'
import { pickIllustration } from './illustrations'
import type { IllustrationKind } from './illustrations'

export interface ProductImageProps {
  name: string
  categoryName?: string | null
  productType?: ProductType | null
  /** A real photo, once products have one; the illustration is shown when it is empty or fails to load. */
  imageUrl?: string | null
  /** Use when the product name is already next to the image, so it is not announced twice. */
  decorative?: boolean
}

// Flat 100x100 drawings. Shapes use currentColor (set per kind in global.css); white is the accent.
const DRAWINGS: Record<IllustrationKind, ReactNode> = {
  pill: (
    <>
      <g transform="rotate(-35 50 46)">
        <rect x="16" y="32" width="68" height="28" rx="14" fill="currentColor" opacity="0.3" />
        <path d="M30 32h20v28H30a14 14 0 0 1 0-28z" fill="currentColor" />
      </g>
      <circle cx="72" cy="74" r="11" fill="currentColor" />
      <path d="M64 74h16" stroke="#fff" strokeWidth="3" strokeLinecap="round" />
    </>
  ),
  'first-aid': (
    <>
      <path d="M38 30v-7a4 4 0 0 1 4-4h16a4 4 0 0 1 4 4v7" fill="none" stroke="currentColor" strokeWidth="5" />
      <rect x="18" y="30" width="64" height="50" rx="9" fill="currentColor" />
      <rect x="44" y="40" width="12" height="30" rx="2" fill="#fff" />
      <rect x="35" y="49" width="30" height="12" rx="2" fill="#fff" />
    </>
  ),
  diagnostic: (
    <>
      <rect x="43" y="14" width="14" height="56" rx="7" fill="#fff" stroke="currentColor" strokeWidth="5" />
      <circle cx="50" cy="74" r="14" fill="currentColor" />
      <rect x="47" y="30" width="6" height="42" rx="3" fill="currentColor" />
      <path d="M64 26h8M64 38h8M64 50h8" stroke="currentColor" strokeWidth="3" strokeLinecap="round" />
    </>
  ),
  mobility: (
    <>
      <rect x="26" y="14" width="48" height="10" rx="5" fill="currentColor" />
      <path d="M36 24l10 60M64 24L54 84" stroke="currentColor" strokeWidth="6" strokeLinecap="round" />
      <path d="M40 54h20" stroke="currentColor" strokeWidth="8" strokeLinecap="round" />
      <circle cx="50" cy="86" r="5" fill="currentColor" opacity="0.5" />
    </>
  ),
  vitamin: (
    <>
      <rect x="35" y="20" width="30" height="15" rx="4" fill="currentColor" opacity="0.55" />
      <rect x="28" y="33" width="44" height="52" rx="10" fill="currentColor" />
      <rect x="35" y="47" width="30" height="27" rx="4" fill="#fff" />
      <path d="M43 68c0-10 7-15 15-15 0 10-5 15-15 15z" fill="currentColor" />
    </>
  ),
  medicine: (
    <>
      <rect x="34" y="20" width="32" height="15" rx="4" fill="currentColor" opacity="0.55" />
      <rect x="30" y="33" width="40" height="52" rx="8" fill="currentColor" />
      <rect x="36" y="47" width="28" height="27" rx="3" fill="#fff" />
      <rect x="47" y="51" width="6" height="19" rx="1.5" fill="currentColor" />
      <rect x="41" y="57.5" width="18" height="6" rx="1.5" fill="currentColor" />
    </>
  ),
  device: (
    <>
      <rect x="20" y="20" width="60" height="48" rx="7" fill="currentColor" />
      <rect x="27" y="27" width="46" height="34" rx="3" fill="#fff" />
      <path d="M32 45h9l4-9 6 17 4-8h9" fill="none" stroke="currentColor" strokeWidth="3" strokeLinecap="round" strokeLinejoin="round" />
      <rect x="42" y="68" width="16" height="7" fill="currentColor" opacity="0.6" />
      <rect x="31" y="75" width="38" height="6" rx="3" fill="currentColor" />
    </>
  ),
  generic: (
    <>
      <path d="M50 20l30 15v32L50 82 20 67V35z" fill="currentColor" opacity="0.35" />
      <path d="M50 20l30 15-30 15-30-15z" fill="currentColor" opacity="0.6" />
      <path d="M50 50v32" stroke="currentColor" strokeWidth="3" />
    </>
  ),
}

/**
 * A square product picture. Shows the photo when `imageUrl` is set (and loads), otherwise a generic flat illustration
 * chosen from the product's category, then its type.
 */
export function ProductImage({ name, categoryName, productType, imageUrl, decorative = false }: ProductImageProps) {
  const [failedUrl, setFailedUrl] = useState<string | null>(null)
  const photo = typeof imageUrl === 'string' && imageUrl.trim() !== '' && imageUrl !== failedUrl ? imageUrl : null

  if (photo) {
    return (
      <div className="product-image product-image--photo">
        <img src={photo} alt={decorative ? '' : name} loading="lazy" onError={() => setFailedUrl(photo)} />
      </div>
    )
  }

  const kind = pickIllustration(categoryName, productType)
  const a11y = decorative
    ? ({ 'aria-hidden': true } as const)
    : ({ role: 'img', 'aria-label': `${name} (illustration)` } as const)

  return (
    <div className={`product-image product-image--${kind}`} data-illustration={kind} {...a11y}>
      <svg viewBox="0 0 100 100" aria-hidden="true" focusable="false">
        {DRAWINGS[kind]}
      </svg>
    </div>
  )
}

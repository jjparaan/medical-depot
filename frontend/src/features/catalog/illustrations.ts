import type { ProductType } from '@/shared/api/types'

/** The generic pictures a product can show until it has a real photo. */
export type IllustrationKind =
  | 'pill'
  | 'first-aid'
  | 'diagnostic'
  | 'mobility'
  | 'vitamin'
  | 'medicine'
  | 'device'
  | 'generic'

// Matched case-insensitively against the category name, first match wins.
const CATEGORY_KEYWORDS: [RegExp, IllustrationKind][] = [
  [/first[\s-]*aid|bandage|wound|dressing/i, 'first-aid'],
  [/diagnostic|thermometer|stethoscope|monitor|glucose|blood pressure/i, 'diagnostic'],
  [/mobility|crutch|wheelchair|walker|walking|cane/i, 'mobility'],
  [/vitamin|supplement|mineral|herbal/i, 'vitamin'],
  [/pain|analges|fever|tablet|capsule/i, 'pill'],
]

/** Category keywords first, then a default per product type, then a neutral box. */
export function pickIllustration(categoryName?: string | null, productType?: ProductType | null): IllustrationKind {
  const category = categoryName ?? ''
  for (const [pattern, kind] of CATEGORY_KEYWORDS) {
    if (pattern.test(category)) return kind
  }
  if (productType === 'Pharmacy') return 'medicine'
  if (productType === 'MedicalEquipment') return 'device'
  return 'generic'
}

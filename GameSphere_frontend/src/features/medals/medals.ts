import { hasText, t, tn } from "@/i18n"

/** The tier is 0 without a medal, then 1 bronze, 2 silver and 3 gold. */
export type Medal = { id: string; value: number; tier: number; goals: number[] }

const TIERS = ["none", "bronze", "silver", "gold"]
export const TOP_TIER = 3

export const tierName = (tier: number) => t(`medals.tiers.${TIERS[tier]}`)

/** A medal without a name of its own is about a genre. */
const isGenre = (id: string) => !hasText(`medals.names.${id}`)
export const medalName = (id: string) => t(isGenre(id) ? `genres.${id}` : `medals.names.${id}`)
export const medalValue = ({ id, value }: Medal) => tn(`medals.values.${isGenre(id) ? "genre" : id}`, value)

export const groupMedals = (medals: Medal[]) => [
  { id: "library", medals: medals.filter(({ id }) => ["games", "hours"].includes(id)) },
  { id: "achievements", medals: medals.filter(({ id }) => ["achievements", "hard"].includes(id)) },
  { id: "genres", medals: medals.filter(({ id }) => isGenre(id)) },
]

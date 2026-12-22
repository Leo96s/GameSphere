import { GENRES } from "@/features/library/options"
import { formatNumber, hasText, t, tn } from "@/i18n"

/** The tier is 0 without a medal, then 1 bronze, 2 silver, 3 gold, 4 platinum and 5 diamond. */
export type Medal = { id: string; group: string; value: number; tier: number; goals: number[] }

export const TIERS = ["none", "bronze", "silver", "gold", "platinum", "diamond"]

export const tierName = (tier: number) => t(`medals.tiers.${TIERS[tier]}`)

/** A genre has a medal for the number of games, with the genre as id, and one for the hours. */
export const genreMedal = (id: string) => {
  const genre = id.replace(/Hours$/, "")
  return (GENRES as string[]).includes(genre) ? { genre, hours: genre !== id } : null
}

/* A medal that the site does not know yet still shows, with its id and its number. */
export const medalName = (id: string) => {
  const about = genreMedal(id)
  if (about) return about.hours ? t("medals.genreHours", { genre: t(`genres.${about.genre}`) }) : t(`genres.${about.genre}`)
  return hasText(`medals.names.${id}`) ? t(`medals.names.${id}`) : id
}

export const medalValue = ({ id, value }: Pick<Medal, "id" | "value">) => {
  const about = genreMedal(id)
  const key = `medals.values.${about ? (about.hours ? "genreHours" : "genre") : id}`
  return hasText(`${key}_other`) ? tn(key, value) : formatNumber(value)
}

const GROUPS = [
  "library", "hours", "dedication", "eras", "achievements", "saves", "genres",
  "styles", "settings", "modes", "perspectives", "series", "studios", "acclaimed",
]
const groupOf = ({ group }: Medal) => (GROUPS.includes(group) ? group : "other")

export const groupMedals = (medals: Medal[]) => [...GROUPS, "other"]
  .map((id) => ({ id, medals: medals.filter((medal) => groupOf(medal) === id) }))
  .filter((group) => group.medals.length)

/** Keeps the first medal of each group, in the order given. */
const firstOfEachGroup = (medals: Medal[]) => {
  const seen = new Set<string>()
  return medals.filter((medal) => !seen.has(groupOf(medal)) && seen.add(groupOf(medal)))
}

const ratio = ({ value, tier, goals }: Medal) => value / goals[tier]

/** The next tiers within reach, one for each group so that one kind of medal does not fill the list. */
export const closestMedals = (medals: Medal[], count = 3) => firstOfEachGroup(
  // Every account starts at level 1, so there is no progress in it yet.
  medals.filter(({ id, value, tier, goals }) => value > (id === "level" ? 1 : 0) && tier < goals.length).sort((one, other) => ratio(other) - ratio(one)),
).slice(0, count)

/** The highest medals, one for each group, so that the profile does not show always the same kind. */
export const bestMedals = (medals: Medal[], count = 4) => firstOfEachGroup(
  medals.filter(({ tier }) => tier > 0).sort((one, other) => other.tier - one.tier),
).slice(0, count)

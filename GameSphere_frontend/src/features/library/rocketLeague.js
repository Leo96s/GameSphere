export const TYPED = ["wins", "goals", "saves", "assists", "shots", "mvps"]

const isValid = (value) => value === "" || (/^\d{1,7}$/.test(value) && Number(value) <= 1_000_000)

/** What to send, where a blank is not typed, and the fields that cannot be used. */
export const readTotals = (values) => {
  const texts = TYPED.map((name) => [name, String(values[name]).trim()])
  return {
    invalid: texts.filter(([, value]) => !isValid(value)).map(([name]) => name),
    body: Object.fromEntries(texts.map(([name, value]) => [name, value === "" ? null : Number(value)])),
  }
}

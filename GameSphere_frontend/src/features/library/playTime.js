const MAX_MINUTES = 100_000 * 60; // The same limit as the API.

/** Total minutes from the two fields of a form, or null when they are not valid. Empty fields count as zero. */
export const toMinutes = (hours, minutes) => {
  const values = [Number(hours || 0), Number(minutes || 0)];
  const total = values[0] * 60 + values[1];
  return values.every((value) => Number.isInteger(value) && value >= 0) && values[1] < 60 && total <= MAX_MINUTES ? total : null;
};

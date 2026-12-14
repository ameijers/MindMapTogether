const relative = new Intl.RelativeTimeFormat('en', { numeric: 'auto' });
const clock = new Intl.DateTimeFormat('en', { hour: '2-digit', minute: '2-digit', hour12: false });
const dayAndClock = new Intl.DateTimeFormat('en', {
  day: 'numeric',
  month: 'short',
  hour: '2-digit',
  minute: '2-digit',
  hour12: false,
});

const day = new Intl.DateTimeFormat('en', {
  day: 'numeric',
  month: 'short',
  year: 'numeric',
  timeZone: 'UTC',
});

const steps = [
  { unit: 'minute', seconds: 60 },
  { unit: 'hour', seconds: 3_600 },
  { unit: 'day', seconds: 86_400 },
  { unit: 'month', seconds: 2_592_000 },
  { unit: 'year', seconds: 31_536_000 },
] as const;

/** For example "5 minutes ago" or "yesterday". */
export function timeAgo(timestamp: string, now = Date.now()): string {
  // A server clock that runs ahead should not give "in 3 seconds".
  const seconds = Math.max(0, (now - Date.parse(timestamp)) / 1_000);
  const step = steps.findLast((item) => seconds >= item.seconds);
  return step
    ? relative.format(-Math.floor(seconds / step.seconds), step.unit)
    : relative.format(0, 'second');
}

/** A date without a time, such as 2026-03-01. It is the same day everywhere. */
export function dateOf(date: string): string {
  return day.format(new Date(date));
}

/** The time for today, and the date as well for anything older. */
export function timeOf(timestamp: string, now = new Date()): string {
  const date = new Date(timestamp);
  return (date.toDateString() === now.toDateString() ? clock : dayAndClock).format(date);
}

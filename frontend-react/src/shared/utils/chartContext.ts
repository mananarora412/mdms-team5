function parseIsoDate(value?: string | null): Date | null {
  if (!value) return null;
  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(value.trim());
  if (!match) return null;
  const year = Number(match[1]);
  const month = Number(match[2]) - 1;
  const day = Number(match[3]);
  const date = new Date(Date.UTC(year, month, day));
  return Number.isNaN(date.getTime()) ? null : date;
}

export function formatChartDateRange(
  from?: string | null,
  to?: string | null,
  locale = "en",
): string | null {
  const start = parseIsoDate(from);
  const end = parseIsoDate(to);
  if (!start || !end) return null;

  const sameYear = start.getUTCFullYear() === end.getUTCFullYear();
  const sameMonth = sameYear && start.getUTCMonth() === end.getUTCMonth();
  const sameDay = sameMonth && start.getUTCDate() === end.getUTCDate();

  const fullFmt = new Intl.DateTimeFormat(locale, {
    day: "numeric",
    month: "short",
    year: "numeric",
    timeZone: "UTC",
  });

  if (sameDay) {
    return fullFmt.format(start);
  }

  if (sameMonth) {
    const monthYear = new Intl.DateTimeFormat(locale, {
      month: "short",
      year: "numeric",
      timeZone: "UTC",
    }).format(start);
    return `${start.getUTCDate()}–${end.getUTCDate()} ${monthYear}`;
  }

  if (sameYear) {
    const startNoYear = new Intl.DateTimeFormat(locale, {
      day: "numeric",
      month: "short",
      timeZone: "UTC",
    }).format(start);
    return `${startNoYear} – ${fullFmt.format(end)}`;
  }

  return `${fullFmt.format(start)} – ${fullFmt.format(end)}`;
}

export function formatGranularityLabel(granularity?: string | null): string {
  switch ((granularity ?? "").trim().toLowerCase()) {
    case "hourly":
      return "Hourly consumption";
    case "weekly":
      return "Weekly consumption";
    case "monthly":
      return "Monthly consumption";
    default:
      return "Daily consumption";
  }
}

export function formatComparisonLabel(
  previousFrom?: string | null,
  previousTo?: string | null,
  locale = "en",
): string | null {
  return formatChartDateRange(previousFrom, previousTo, locale);
}

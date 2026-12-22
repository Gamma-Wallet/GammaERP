// A document's history as events (the 2026-12-22 redesign): who created it, posted it, changed a field or a line, added or removed a line,
// worked out from the versions the server keeps. Shared by the History tab and the Activity panel.

import { DocumentChanges, HeaderVersion, LineVersion } from '../../core/documents';
import { t } from '../../core/i18n';
import { formatDate, formatNumber } from '../../ui/format';

/** A change of one value: its name, what it was and what it became. */
export interface Change {
  field: string;
  before: string;
  after: string;
}

export interface TimelineEvent {
  key: string;
  on: string;
  by: string | null;
  /** What happened, as a sentence. */
  text: string;
  changes: Change[];
}

const HEADER_FIELDS: { key: keyof HeaderVersion; label: () => string; date?: boolean }[] = [
  { key: 'postingDate', label: () => t('Posting date'), date: true },
  { key: 'documentDate', label: () => t('Document date'), date: true },
  { key: 'dueDate', label: () => t('Due date'), date: true },
  { key: 'externalNumber', label: () => t('Their number') },
  { key: 'fromName', label: () => t('From') },
  { key: 'toName', label: () => t('To') },
  { key: 'paymentMethodId', label: () => t('Payment method') },
];

const LINE_FIELDS: { key: keyof LineVersion; label: () => string; number?: boolean }[] = [
  { key: 'element', label: () => t('Item') },
  { key: 'quantity', label: () => t('Quantity'), number: true },
  { key: 'unit', label: () => t('Unit') },
  { key: 'price', label: () => t('Price'), number: true },
  { key: 'discount', label: () => t('Discount'), number: true },
];

/** The events of a document, newest first; methodName names a payment method by its id. */
export function timelineOf(changes: DocumentChanges, methodName: (id: string) => string = id => id): TimelineEvent[] {
  const events: TimelineEvent[] = [];
  const empty = '—';
  const show = (value: unknown, date = false, number = false, method = false): string =>
    value === null || value === undefined || value === '' ? empty
      : date ? formatDate(String(value)) : number ? formatNumber(Number(value)) : method ? methodName(String(value)) : String(value);

  // The header: oldest version first, each one compared with the one before it.
  const header = [...changes.header].reverse();
  header.forEach((version, i) => {
    if (i === 0) {
      events.push({ key: `h${i}`, on: version.on, by: version.by, text: version.posted ? t('created and posted it') : t('created the draft'), changes: [] });
      return;
    }
    const before = header[i - 1];
    const fieldChanges = HEADER_FIELDS
      .filter(f => (before[f.key] ?? null) !== (version[f.key] ?? null))
      .map(f => ({ field: f.label(), before: show(before[f.key], f.date, false, f.key === 'paymentMethodId'), after: show(version[f.key], f.date, false, f.key === 'paymentMethodId') }));
    if (!before.posted && version.posted) {
      events.push({ key: `h${i}p`, on: version.on, by: version.by, text: t('posted it'), changes: [] });
    }
    if (fieldChanges.length) {
      events.push({ key: `h${i}`, on: version.on, by: version.by, text: t('changed the header'), changes: fieldChanges });
    }
  });

  // The lines: each line's oldest version is when it was added; a version switched off is when it was removed.
  changes.lines.forEach(line => {
    const versions = [...line.versions].reverse();
    versions.forEach((version, i) => {
      const name = version.element ?? t('a line');
      if (i === 0) {
        const quantity = version.quantity !== null ? ` × ${formatNumber(version.quantity)}` : '';
        events.push({ key: `${line.id}-${i}`, on: version.on, by: version.by, text: t('added {0}', `${name}${quantity}`), changes: [] });
        if (!version.active) {
          events.push({ key: `${line.id}-${i}x`, on: version.on, by: version.by, text: t('removed {0}', name), changes: [] });
        }
        return;
      }
      const before = versions[i - 1];
      if (before.active && !version.active) {
        events.push({ key: `${line.id}-${i}`, on: version.on, by: version.by, text: t('removed {0}', before.element ?? t('a line')), changes: [] });
        return;
      }
      if (!before.active && version.active) {
        events.push({ key: `${line.id}-${i}`, on: version.on, by: version.by, text: t('put back {0}', name), changes: [] });
      }
      const fieldChanges = LINE_FIELDS
        .filter(f => (before[f.key] ?? null) !== (version[f.key] ?? null))
        .map(f => ({ field: f.label(), before: show(before[f.key], false, f.number), after: show(version[f.key], false, f.number) }));
      if (fieldChanges.length) {
        events.push({ key: `${line.id}-${i}c`, on: version.on, by: version.by, text: t('changed {0}', before.element ?? name), changes: fieldChanges });
      }
    });
  });

  return events.sort((a, b) => b.on.localeCompare(a.on) || b.key.localeCompare(a.key));
}
